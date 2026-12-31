using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Threading.Tasks;
using UnturnedMapFuser.Models;
using UnturnedMapFuser.Models.Configs;
using UnturnedMapFuser.Models.Enums;
using UnturnedMapFuser.Services;

namespace UnturnedMapFuser.App
{
    /// <summary>
    /// The visual app. It's a page served only to this computer. Every request needs the random token from the address,
    /// so other websites opened in the browser can't use it.
    /// </summary>
    public class AppServer : IAsyncDisposable
    {
        public class AlignRequest
        {
            public AppLayout Layout { get; set; }
            /// <summary>Index of the map to move</summary>
            public int Map { get; set; }
            /// <summary>Line up the sea instead of the ground</summary>
            public bool Water { get; set; }
        }

        public class SaveRequest
        {
            public string Name { get; set; }
            public AppLayout Layout { get; set; }
        }

        private static readonly string[] ImageNames = { "Map.png", "Chart.png", "Preview.png", "Level.png", "Icon.png" };

        private readonly string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        private readonly MapLibrary library;
        private readonly MergeJob job;
        private readonly string configPath;
        private readonly LayoutStore layouts;
        private readonly WebApplication app;

        /// <summary>Address of the page, including the token</summary>
        public string Url => $"{app.Urls.First()}/?token={token}";

        public AppServer(MapLibrary library, MergeJob job, string configPath)
        {
            this.library = library;
            this.job = job;
            this.configPath = configPath;
            layouts = new LayoutStore(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(configPath)), "layouts"));

            WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
            builder.Logging.ClearProviders();
            // Port 0 picks any free one
            builder.WebHost.ConfigureKestrel(x => x.Listen(IPAddress.Loopback, 0));
            app = builder.Build();

            app.Use(CheckTokenAsync);
            app.MapGet("/", GetPage);
            app.MapGet("/api/state", () => Json(GetState()));
            app.MapGet("/api/image", GetImage);
            app.MapGet("/api/merge", () => Json(job.GetStatus()));
            app.MapPost("/api/folders", AddFolderAsync);
            app.MapPost("/api/merge", StartMergeAsync);
            app.MapPost("/api/align", AlignAsync);
            app.MapPost("/api/layouts/save", SaveLayoutAsync);
            app.MapPost("/api/layouts/open", OpenLayoutAsync);
            app.MapPost("/api/layouts/delete", DeleteLayoutAsync);
        }

        public Task StartAsync() => app.StartAsync();
        public Task WaitForShutdownAsync() => app.WaitForShutdownAsync();
        public ValueTask DisposeAsync() => app.DisposeAsync();

        private async Task CheckTokenAsync(HttpContext context, RequestDelegate next)
        {
            if (context.Request.Query["token"] != token)
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.ContentType = "text/plain";
                await context.Response.WriteAsync("Open UnturnedMapFuser again to get a new link.");
                return;
            }

            context.Response.Headers["Referrer-Policy"] = "no-referrer";
            context.Response.Headers["X-Frame-Options"] = "DENY";
            await next(context);
        }

        private static IResult GetPage()
        {
            using Stream stream = typeof(AppServer).Assembly.GetManifestResourceStream("UnturnedMapFuser.App.index.html");
            using StreamReader reader = new(stream);
            return Results.Content(reader.ReadToEnd(), "text/html; charset=utf-8");
        }

        private object GetState()
        {
            library.Refresh();
            return new
            {
                library.MapsDirectory,
                Maps = library.Maps.Select(x => new { x.Name, x.Path, x.Size, x.IsWorkshop, HasImage = FindImage(x.Path) != null }),
                // The last layout, or a config written by hand
                Layout = LayoutStore.ReadConfig(configPath),
                Layouts = layouts.GetNames()
            };
        }

        private IResult GetImage(string path)
        {
            // Only images of the maps that were found, not any file on the computer
            string image = library.Maps.Any(x => x.Path == path) ? FindImage(path) : null;
            return image == null ? Results.NotFound() : Results.File(image, "image/png");
        }

        private static string FindImage(string mapPath)
        {
            return ImageNames.Select(x => Path.Combine(mapPath, x)).FirstOrDefault(File.Exists);
        }

        private async Task<IResult> AddFolderAsync(HttpRequest request)
        {
            try
            {
                string path = (await ReadJsonAsync<Dictionary<string, string>>(request)).GetValueOrDefault("path");
                if (string.IsNullOrWhiteSpace(path))
                {
                    return Error("Paste the path of a folder first");
                }

                int count = library.AddDirectory(path);
                return Json(new { Count = count });
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                return Error(e.Message);
            }
        }

        private async Task<IResult> StartMergeAsync(HttpRequest request)
        {
            AppLayout layout = await ReadJsonAsync<AppLayout>(request);
            layout.Name = layout.Name?.Trim();
            string name = layout.Name;

            if (library.MapsDirectory == null)
            {
                return Error("Unturned was not found. Add the folder of the game first");
            }

            if (!LayoutStore.IsValidName(name))
            {
                return Error("Give the new map a name without special characters");
            }

            if (layout.Maps == null || layout.Maps.Count == 0)
            {
                return Error("Add at least one map to the grid");
            }

            if (layout.Maps.Any(x => library.Maps.All(y => y.Path != x.Path)))
            {
                return Error("One of the maps is no longer there. Reload the page");
            }

            string outputPath = Path.Combine(library.MapsDirectory, name);
            if (Directory.Exists(outputPath) && !MapLibrary.IsCreatedByTool(outputPath))
            {
                return Error($"There already is a map called {name}. Choose a different name, so it doesn't get replaced");
            }

            Config config = layout.ToConfig(library.MapsDirectory);

            // Before resolving, so the file has only what was chosen
            string configJson = config.ToJson();

            List<string> errors = ConfigResolver.Resolve(config);
            if (errors.Count > 0)
            {
                return Error(string.Join(". ", errors));
            }

            if (!job.TryStart(config))
            {
                return Error("Another merge is still running");
            }

            File.WriteAllText(configPath, configJson);
            return Json(new { config.OutputMap.Path });
        }

        private async Task<IResult> AlignAsync(HttpRequest request)
        {
            AlignRequest align = await ReadJsonAsync<AlignRequest>(request);
            if (align.Map < 0 || align.Map >= align.Layout.Maps.Count || align.Layout.Maps.Any(x => library.Maps.All(y => y.Path != x.Path)))
            {
                return Error("One of the maps is no longer there. Reload the page");
            }

            // Nothing is written, so the name doesn't matter
            align.Layout.Name = "Merged";
            Config config = align.Layout.ToConfig(null);
            List<string> errors = ConfigResolver.Resolve(config);
            if (errors.Count > 0)
            {
                return Error(string.Join(". ", errors));
            }

            CopyMapConfig map = config.Maps[align.Map];
            try
            {
                float? height = align.Water ? HeightMatcher.MatchWater(config, map) : HeightMatcher.MatchGround(config, map);
                return height != null ? Json(new { Height = height }) : Error(align.Water
                    ? "This needs a sea on this map and on another one"
                    : "Put the map next to another one first, so their edges touch");
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                return Error(e.Message);
            }
        }

        private async Task<IResult> SaveLayoutAsync(HttpRequest request)
        {
            SaveRequest save = await ReadJsonAsync<SaveRequest>(request);
            return ChangeLayouts(save.Name?.Trim(), name =>
            {
                save.Layout.Name ??= "";
                layouts.Save(name, save.Layout.ToConfig(library.MapsDirectory));
            });
        }

        private async Task<IResult> OpenLayoutAsync(HttpRequest request)
        {
            string name = (await ReadJsonAsync<Dictionary<string, string>>(request)).GetValueOrDefault("name");
            AppLayout layout = LayoutStore.IsValidName(name) ? layouts.Read(name) : null;
            return layout == null ? Error("This layout can't be read") : Json(layout);
        }

        private async Task<IResult> DeleteLayoutAsync(HttpRequest request)
        {
            return ChangeLayouts((await ReadJsonAsync<Dictionary<string, string>>(request)).GetValueOrDefault("name"), layouts.Delete);
        }

        private IResult ChangeLayouts(string name, Action<string> change)
        {
            if (!LayoutStore.IsValidName(name))
            {
                return Error("Give the layout a name without special characters");
            }

            try
            {
                change(name);
                return Json(new { Layouts = layouts.GetNames() });
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return Error(e.Message);
            }
        }

        private static async Task<T> ReadJsonAsync<T>(HttpRequest request)
        {
            using StreamReader reader = new(request.Body);
            return JsonConvert.DeserializeObject<T>(await reader.ReadToEndAsync());
        }

        private static IResult Error(string message) => Json(new { Error = message }, StatusCodes.Status400BadRequest);

        private static IResult Json(object value, int statusCode = StatusCodes.Status200OK)
        {
            JsonSerializerSettings settings = new() { ContractResolver = new Newtonsoft.Json.Serialization.CamelCasePropertyNamesContractResolver() };
            settings.Converters.Add(new StringEnumConverter());
            return Results.Content(JsonConvert.SerializeObject(value, settings), "application/json", null, statusCode);
        }
    }
}
