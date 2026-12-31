using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Serilog;
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using UnturnedMapFuser.App;
using Xunit;

namespace UnturnedMapFuser.Tests
{
    public sealed class AppTests : IAsyncLifetime
    {
        private readonly string root = Directory.CreateTempSubdirectory("unturnedmapfuser").FullName;
        private readonly HttpClient client = new();
        private string MapsPath => Path.Combine(root, "Unturned", "Maps");
        private AppServer server;
        private TestMap a, b;

        public async Task InitializeAsync()
        {
            a = new TestMap(MapsPath, "A");
            b = new TestMap(MapsPath, "B", withTerrain: true);

            MergeJob job = new();
            Log.Logger = new LoggerConfiguration().WriteTo.Sink(job).CreateLogger();
            server = new AppServer(new MapLibrary(Path.Combine(root, "Unturned")), job, Path.Combine(root, "config.json"));
            await server.StartAsync();
        }

        public async Task DisposeAsync()
        {
            client.Dispose();
            await server.DisposeAsync();
            Directory.Delete(root, true);
        }

        private string GetUrl(string path) => server.Url.Replace("/?", path + "?");

        private async Task<(HttpStatusCode Status, JObject Body)> SendAsync(string path, object body = null)
        {
            using HttpResponseMessage response = body == null
                ? await client.GetAsync(GetUrl(path))
                : await client.PostAsync(GetUrl(path), new StringContent(JsonConvert.SerializeObject(body)));
            return (response.StatusCode, JObject.Parse(await response.Content.ReadAsStringAsync()));
        }

        private object CreateRequest(string name) => new
        {
            name,
            size = "Large",
            maps = new[] { new { path = a.Path, x = 0, y = 0, rotation = 0 }, new { path = b.Path, x = 2, y = 2, rotation = 90 } }
        };

        private async Task<JObject> WaitForMergeAsync()
        {
            for (int i = 0; i < 200; i++)
            {
                JObject status = (await SendAsync("/api/merge")).Body;
                if ((string)status["state"] != "running")
                {
                    return status;
                }
                await Task.Delay(50);
            }
            throw new TimeoutException();
        }

        [Fact]
        public async Task MergesAndRemembersTheLayout()
        {
            Assert.Equal(2, (await SendAsync("/api/state")).Body["maps"].Values<JObject>().Count());

            // Merging into the same name again is fine, because the map was created by the app
            for (int i = 0; i < 2; i++)
            {
                Assert.Equal(HttpStatusCode.OK, (await SendAsync("/api/merge", CreateRequest("Merged"))).Status);
                JObject status = await WaitForMergeAsync();
                Assert.True((string)status["state"] == "done", status.ToString());
                Assert.NotEmpty(status["log"]);
            }

            // The marker was called MapFuse.txt in the first build
            File.Move(Path.Combine(MapsPath, "Merged", "UnturnedMapFuser.txt"), Path.Combine(MapsPath, "Merged", "MapFuse.txt"));
            Assert.Equal(HttpStatusCode.OK, (await SendAsync("/api/merge", CreateRequest("Merged"))).Status);
            Assert.Equal("done", (string)(await WaitForMergeAsync())["state"]);

            Assert.True(File.Exists(Path.Combine(MapsPath, "Merged", "Level.hierarchy")));
            JToken layout = (await SendAsync("/api/state")).Body["layout"];
            Assert.Equal("Merged", (string)layout["name"]);
            Assert.Equal(2, (int)layout["maps"][1]["x"]);
            Assert.Equal(90, (int)layout["maps"][1]["rotation"]);
        }

        [Theory]
        [InlineData("B")]
        [InlineData("")]
        [InlineData("..")]
        [InlineData("../Other")]
        [InlineData("C:\\Other")]
        public async Task RefusesNamesThatWouldReplaceSomethingElse(string name)
        {
            var (status, body) = await SendAsync("/api/merge", CreateRequest(name));
            Assert.Equal(HttpStatusCode.BadRequest, status);
            Assert.NotEmpty((string)body["error"]);
        }

        [Fact]
        public async Task RefusesRequestsWithoutToken()
        {
            string address = server.Url.Split("/?")[0];
            foreach (string path in new[] { "/", "/api/state", "/api/state?token=wrong" })
            {
                Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(address + path)).StatusCode);
            }
        }

        [Fact]
        public async Task ServesImagesOnlyOfKnownMaps()
        {
            foreach (string directory in new[] { a.Path, root }) { File.WriteAllText(Path.Combine(directory, "Map.png"), "image"); }

            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(GetUrl("/api/image") + "&path=" + Uri.EscapeDataString(a.Path))).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(GetUrl("/api/image") + "&path=" + Uri.EscapeDataString(root))).StatusCode);
        }

        [Fact]
        public async Task AddsMapsFromAnotherFolder()
        {
            TestMap workshopMap = new(Path.Combine(root, "Workshop", "123456"), "C");

            Assert.Equal(1, (int)(await SendAsync("/api/folders", new { path = $"\"{Path.Combine(root, "Workshop")}\"" })).Body["count"]);
            Assert.Contains(workshopMap.Path.Replace("\\", "\\\\"), (await SendAsync("/api/state")).Body.ToString());
            Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync("/api/folders", new { path = Path.Combine(root, "missing") })).Status);
        }

        [Fact]
        public void ReadsSteamLibraries()
        {
            const string content = "\"libraryfolders\"\n{\n\t\"0\"\n\t{\n\t\t\"path\"\t\t\"C:\\\\Program Files (x86)\\\\Steam\"\n\t}\n\t\"1\"\n\t{\n\t\t\"path\"\t\t\"D:\\\\Games\"\n\t}\n}";
            Assert.Equal(new[] { @"C:\Program Files (x86)\Steam", @"D:\Games" }, MapLibrary.ParseLibraryFolders(content));
        }
    }
}
