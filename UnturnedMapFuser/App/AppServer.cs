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
        public class MergeRequest
        {
            public string Name { get; set; }
            public EMapSize Size { get; set; }
            public List<MergeRequestMap> Maps { get; set; }
        }

        public class MergeRequestMap
        {
            public string Path { get; set; }
            public int X { get; set; }
            public int Y { get; set; }
            public int Rotation { get; set; }
            public bool WithBorders { get; set; }
            public bool IgnoreAirdropNodes { get; set; }
            public bool IgnoreArenaNodes { get; set; }
        }

        private static readonly string[] ImageNames = { "Map.png", "Chart.png", "Preview.png", "Level.png", "Icon.png" };

        private readonly string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        private readonly MapLibrary library;
        private readonly MergeJob job;
        private readonly string configPath;
        private readonly WebApplication app;

        /// <summary>Address of the page, including the token</summary>
        public string Url => $"{app.Urls.First()}/?token={token}";

        public AppServer(MapLibrary library, MergeJob job, string configPath)
        {
            this.library = library;
            this.job = job;
            this.configPath = configPath;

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
                Layout = ReadLayout()
            };
        }

        // The last layout, or a config written by hand
        private object ReadLayout()
        {
            try
            {
                if (!File.Exists(configPath))
                {
                    return null;
                }

                Config config = JsonConvert.DeserializeObject<Config>(File.ReadAllText(configPath));
                return new
                {
                    Name = Path.GetFileName(Path.TrimEndingDirectorySeparator(config.OutputMap?.Path ?? "")),
                    config.OutputMap?.Size,
                    Maps = config.Maps.Where(x => x.Path != null && x.StartCoordinate != null).Select(x => new
                    {
                        Path = Path.TrimEndingDirectorySeparator(x.Path),
                        x.StartCoordinate.X,
                        x.StartCoordinate.Y,
                        x.Rotation,
                        x.WithBorders,
                        x.IgnoreAirdropNodes,
                        x.IgnoreArenaNodes
                    })
                };
            }
            catch (JsonException)
            {
                return null;
            }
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
            MergeRequest merge = await ReadJsonAsync<MergeRequest>(request);
            string name = merge.Name?.Trim();

            if (library.MapsDirectory == null)
            {
                return Error("Unturned was not found. Add the folder of the game first");
            }

            if (string.IsNullOrEmpty(name) || name.Trim('.').Length == 0 || name.EndsWith('.') || name.IndexOfAny("<>:\"/\\|?*".ToCharArray()) >= 0 || name.Any(char.IsControl))
            {
                return Error("Give the new map a name without special characters");
            }

            if (merge.Maps == null || merge.Maps.Count == 0)
            {
                return Error("Add at least one map to the grid");
            }

            if (merge.Maps.Any(x => library.Maps.All(y => y.Path != x.Path)))
            {
                return Error("One of the maps is no longer there. Reload the page");
            }

            string outputPath = Path.Combine(library.MapsDirectory, name);
            if (Directory.Exists(outputPath) && !MapLibrary.IsCreatedByTool(outputPath))
            {
                return Error($"There already is a map called {name}. Choose a different name, so it doesn't get replaced");
            }

            Config config = new()
            {
                Maps = merge.Maps.Select(x => new CopyMapConfig()
                {
                    Path = x.Path,
                    StartCoordinate = new Coordinate() { X = x.X, Y = x.Y },
                    Rotation = x.Rotation,
                    WithBorders = x.WithBorders,
                    IgnoreAirdropNodes = x.IgnoreAirdropNodes,
                    IgnoreArenaNodes = x.IgnoreArenaNodes
                }).ToList(),
                OutputMap = new OutputMapConfig() { Path = outputPath, Size = merge.Size }
            };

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
