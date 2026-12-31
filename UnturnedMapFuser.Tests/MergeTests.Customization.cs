using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnturnedMapFuser.Models;
using UnturnedMapFuser.Models.Enums;
using UnturnedMapFuser.Services;
using UnturnedMapFuser.Unturned;
using Xunit;

namespace UnturnedMapFuser.Tests
{
    public sealed partial class MergeTests
    {
        private const float Unit = 2048f / 65535;

        private void MergeConfig(Config config)
        {
            Assert.Empty(ConfigResolver.Resolve(config));
            MapMerger.Merge(config, BackupsPath);
        }

        /// <summary>Terrain made from a function of the position in meters</summary>
        private static void SetHeights(TestMap map, Func<int, int, float> getHeight)
        {
            for (int x = -1; x < 1; x++)
            {
                for (int y = -1; y < 1; y++)
                {
                    byte[] bytes = new byte[257 * 257 * 2];
                    for (int i = 0; i < 257 * 257; i++)
                    {
                        int height = (int)Math.Round((getHeight(x * 1024 + i % 257 * 4, y * 1024 + i / 257 * 4) + 1024) / Unit);
                        (bytes[i * 2], bytes[i * 2 + 1]) = ((byte)(height >> 8), (byte)height);
                    }
                    File.WriteAllBytes(Path.Combine(map.Path, $"Landscape/Heightmaps/Tile_{x}_{y}_Source.heightmap"), bytes);
                }
            }
        }

        /// <summary>Height at a position in the merged map that is a multiple of 4 m. The tile is the one it's read from</summary>
        private float ReadHeight(int tileX, int tileY, int x, int z)
        {
            byte[] bytes = File.ReadAllBytes(Path.Combine(OutputPath, $"Landscape/Heightmaps/Tile_{tileX}_{tileY}_Source.heightmap"));
            int index = ((z - tileY * 1024) / 4 * 257 + (x - tileX * 1024) / 4) * 2;
            return (bytes[index] << 8 | bytes[index + 1]) * Unit - 1024;
        }

        private List<(float X, float Y, float Z)> ReadObjects() => Read("Level/Objects.dat", r =>
        {
            r.ReadBytes(5);
            return ReadRegions(r, () => { var p = ReadPoint(r); r.ReadBytes(24 + 2 + 18 + 1 + 4 + 18 + 4 + 1); return p; });
        });

        private List<(float X, float Y, float Z)> ReadLoot() => Read("Spawns/Jars.dat", r => { r.ReadByte(); return ReadRegions(r, () => { r.ReadByte(); return ReadPoint(r); }); });

        private static void WriteLighting(TestMap map, float sea, float snow = 0, byte version = 12)
        {
            using BinaryWriter w = new(File.Create(Path.Combine(map.Path, "Environment/Lighting.dat")));
            w.Write(version);
            for (int i = 0; i < 4; i++) { w.Write(0.25f); }
            w.Write((byte)3);
            w.Write(sea);
            w.Write(snow);
            w.Write(map.Name);
        }

        private (float Sea, float Snow, string Name) ReadLighting() => Read("Environment/Lighting.dat", r => { r.ReadBytes(18); return (r.ReadSingle(), r.ReadSingle(), r.ReadString()); });

        [Fact]
        public void CopiesOnlyWhatIsChosen()
        {
            Config config = CreateConfig(new TestMap(root, "A"), new TestMap(root, "B"));
            config.Maps[0].LeaveOut = Enum.GetValues<EMapContent>().Where(x => x != EMapContent.Terrain).ToArray();
            config.Maps[1].LeaveOut = new[] { EMapContent.Terrain, EMapContent.Locations };
            MergeConfig(config);

            Assert.Equal(new[] { Second }, ReadObjects());
            Assert.Equal(1, Read("Terrain/Trees.dat", r => { r.ReadByte(); int count = r.ReadInt32(); r.ReadBytes(count * 55); return count; }));
            foreach (string file in new[] { "Spawns/Items.dat", "Spawns/Vehicles.dat", "Environment/Flags.dat", "Environment/Bounds.dat", "Environment/Flags_Data.dat" })
            {
                Assert.Equal(1, File.ReadAllBytes(Path.Combine(OutputPath, file))[1]);
            }
            Assert.Equal(1, File.ReadAllBytes(Path.Combine(OutputPath, "Environment/Paths.dat"))[1]);
            Assert.Equal(1, File.ReadAllBytes(Path.Combine(OutputPath, "Spawns/Zombies.dat"))[5]);
            Assert.True(File.Exists(Path.Combine(OutputPath, "Environment/Navigation_0.dat")));
            Assert.False(File.Exists(Path.Combine(OutputPath, "Environment/Navigation_1.dat")));
            // Grass needs its terrain
            Assert.Equal(0, BitConverter.ToInt32(File.Exists(Path.Combine(OutputPath, "Foliage.blob")) ? File.ReadAllBytes(Path.Combine(OutputPath, "Foliage.blob")) : new byte[8], 4));

            string hierarchy = File.ReadAllText(Path.Combine(OutputPath, "Level.hierarchy"));
            Assert.Single(Regex.Matches(hierarchy, "AirdropDevkitNode"));
            Assert.DoesNotContain("LocationDevkitNode", hierarchy);
            Assert.Equal(4, Regex.Matches(hierarchy, "\"GUID\" \"A ").Count);
            Assert.DoesNotContain("\"GUID\" \"B ", hierarchy);
            Assert.All(Directory.GetFiles(Path.Combine(OutputPath, "Landscape/Heightmaps")), x => Assert.StartsWith("A ", File.ReadAllText(x)));
        }

        [Fact]
        public void KeepsItemTablesForZombiesWithoutLoot()
        {
            Config config = CreateConfig(new TestMap(root, "A"), new TestMap(root, "B"));
            foreach (var map in config.Maps) { map.LeaveOut = new[] { EMapContent.Loot }; }
            MergeConfig(config);
            Assert.Equal(2, File.ReadAllBytes(Path.Combine(OutputPath, "Spawns/Items.dat"))[1]);
            Assert.Empty(ReadLoot());
        }

        [Fact]
        public void MapWithoutTerrainDoesNotOverlap()
        {
            Config config = CreateConfig(new TestMap(root, "A"), new TestMap(root, "B"));
            config.Maps[1].StartCoordinate.X = 0;
            config.Maps[1].LeaveOut = new[] { EMapContent.Terrain };
            Assert.Empty(ConfigResolver.Resolve(config));
            Assert.Contains("0 | A A", ConfigResolver.DrawLayout(config, out var overlaps));
            Assert.Empty(overlaps);
        }

        [Fact]
        public void RaisesEverythingOnTheMap()
        {
            TestMap a = new(root, "A"), b = new(root, "B");
            SetHeights(a, (x, z) => 10);
            SetHeights(b, (x, z) => x / 64f);
            Config config = CreateConfig(a, b);
            config.Maps[1].Height = 12.5f;
            MergeConfig(config);

            var raised = (Second.Item1, Second.Item2 + 12.5f, Second.Item3);
            Assert.Equal(new[] { First, raised }, ReadObjects());
            Assert.Equal(10, ReadHeight(-1, -1, -500, -500), 0.02);
            Assert.Equal(200 / 64f + 12.5f, ReadHeight(1, -1, 1024 + 200, -500), 0.04);

            Assert.Equal(raised, Read("Environment/Flags.dat", r => { r.ReadByte(); return ReadMany(r.ReadByte(), () => { var p = ReadPoint(r); r.ReadInt64(); return p; }); })[1]);
            Assert.Equal((raised, 17_500), Read("Environment/Navigation_1.dat", r =>
            {
                r.ReadByte();
                var center = ReadPoint(r);
                r.ReadBytes(12 + 2 + 2 + 6 + 2 + 4);
                int y = r.ReadInt32();
                r.ReadInt32();
                return (center, y);
            }));
            byte[] foliage = File.ReadAllBytes(Path.Combine(OutputPath, "Foliage.blob"));
            Assert.Equal(17.5f, BitConverter.ToSingle(foliage, foliage.Length - 1 - 12));
            string hierarchy = File.ReadAllText(Path.Combine(OutputPath, "Level.hierarchy"));
            Assert.Equal(2, Regex.Matches(hierarchy, "\"X\" \"1124\"\\s+\"Y\" \"17.5\"").Count);
            Assert.Equal(2, Regex.Matches(hierarchy, "\"X\" \"-924\"\\s+\"Y\" \"5\"").Count);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(90)]
        public void SmoothsTheEdgeBetweenMaps(int rotation)
        {
            TestMap a = new(root, "A"), b = new(root, "B");
            SetHeights(a, (x, z) => 40);
            SetHeights(b, (x, z) => 0);
            Config config = CreateConfig(a, b);
            config.Maps[0].Rotation = rotation;
            config.OutputMap.BlendDistance = 128;
            MergeConfig(config);

            foreach (int z in new[] { -1800, -1024, -500, -4 })
            {
                int row = (int)Math.Floor(z / 1024.0);
                // Both maps are 1024 m from the center, so they meet at x = 0
                float[] left = Enumerable.Range(0, 64).Select(i => ReadHeight(-1, row, -i * 4, z)).ToArray();
                float[] right = Enumerable.Range(0, 64).Select(i => ReadHeight(0, row, i * 4, z)).ToArray();
                Assert.Equal(20, left[0], 0.04);
                Assert.Equal(left[0], right[0]);
                Assert.All(left.Zip(left.Skip(1)), x => Assert.InRange(x.Second - x.First, 0, 2.5));
                Assert.All(right.Zip(right.Skip(1)), x => Assert.InRange(x.First - x.Second, 0, 2.5));
                Assert.All(left.Skip(32), x => Assert.Equal(40, x, 0.04));
                Assert.All(right.Skip(32), x => Assert.Equal(0, x, 0.04));
            }

            // Tiles of the same map still fit together
            for (int x = -1024; x <= 0; x += 4) { Assert.Equal(ReadHeight(-1, -2, x, -1024), ReadHeight(-1, -1, x, -1024)); }
        }

        [Fact]
        public void SmoothingDoesNotOpenGapsBetweenManyMaps()
        {
            TestMap[] maps = "ABCD".Select(x => new TestMap(root, x.ToString())).ToArray();
            Random random = new(1);
            foreach (TestMap map in maps)
            {
                float level = random.Next(-50, 50);
                SetHeights(map, (x, z) => level + 20 * MathF.Sin(x / 70f + level) * MathF.Cos(z / 45f));
            }
            Config config = CreateConfig(maps);
            config.Maps[2].StartCoordinate = new Coordinate() { X = 0, Y = 2 };
            config.Maps[3].StartCoordinate = new Coordinate() { X = 2, Y = 2 };
            config.OutputMap.BlendDistance = 256;
            MergeConfig(config);

            Dictionary<(int, int), float> heights = new();
            for (int tileX = -2; tileX < 2; tileX++)
            {
                for (int tileY = -2; tileY < 2; tileY++)
                {
                    byte[] bytes = File.ReadAllBytes(Path.Combine(OutputPath, $"Landscape/Heightmaps/Tile_{tileX}_{tileY}_Source.heightmap"));
                    for (int i = 0; i < 257 * 257; i++)
                    {
                        (int, int) position = (tileX * 256 + i % 257, tileY * 256 + i / 257);
                        float height = (bytes[i * 2] << 8 | bytes[i * 2 + 1]) * Unit;
                        Assert.Equal(height, heights.GetValueOrDefault(position, height));
                        heights[position] = height;
                    }
                }
            }

            // No cliffs are left. The terrain itself has steps of more than 1 m and the maps are up to 100 m apart
            float steepest = heights.Max(x => Math.Max(Math.Abs(x.Value - heights.GetValueOrDefault((x.Key.Item1 + 1, x.Key.Item2), x.Value)),
                Math.Abs(x.Value - heights.GetValueOrDefault((x.Key.Item1, x.Key.Item2 + 1), x.Value))));
            Assert.InRange(steepest, 0, 6);
        }

        [Fact]
        public void ObjectsFollowTheSmoothedGround()
        {
            TestMap a = new(root, "A"), b = new(root, "B");
            SetHeights(a, (x, z) => 0);
            SetHeights(b, (x, z) => 30);
            Config config = CreateConfig(a, b);
            // Only the right half of B is left, and it starts where A ends. Its point is 100 m from there
            config.Maps[1].BypassTiles = new[] { new Coordinate() { X = 0, Y = 0 }, new Coordinate() { X = 0, Y = 1 } };
            config.Maps[1].StartCoordinate.X = 1;
            config.OutputMap.BlendDistance = 256;
            MergeConfig(config);

            Assert.Equal(EMapSize.Large, config.OutputMap.Size);
            var moved = ReadObjects().OrderBy(x => x.X).Last();
            Assert.Equal((100f, -824f), (moved.X, moved.Z));
            float ground = ReadHeight(0, -1, 100, -824);
            Assert.InRange(ground, 16, 29);
            Assert.Equal(ground - 30, moved.Y - 5, 0.04);

            byte[] foliage = File.ReadAllBytes(Path.Combine(OutputPath, "Foliage.blob"));
            Assert.Equal(moved.Y, BitConverter.ToSingle(foliage, foliage.Length - 1 - 12), 0.001);
        }

        [Fact]
        public void CutsRoadsWhereTheMapIsCropped()
        {
            TestMap map = new(root, "A");
            void WriteRoad(bool isLoop, params (float X, float Z)[] joints)
            {
                using BinaryWriter w = new(File.Create(Path.Combine(map.Path, "Environment/Paths.dat")));
                w.Write((byte)6); w.Write((ushort)1); w.Write((ushort)joints.Length); w.Write((byte)0); w.Write(isLoop);
                w.Write((ushort)16); w.Write(TestMap.RoadGuid.ToByteArray());
                foreach (var (x, z) in joints) { w.Write(x); w.Write(5f); w.Write(z); w.Write(new byte[24]); w.Write((byte)1); w.Write(0f); w.Write(false); }
            }
            List<(bool Loop, string Joints)> MergeRoads()
            {
                Config config = CreateConfig(map);
                config.Maps[0].BypassTiles = new[] { new Coordinate() { X = 0, Y = 0 } };
                config.OutputMap.Size = EMapSize.Medium;
                MergeConfig(config);
                return Read("Environment/Paths.dat", r => { r.ReadByte(); return ReadMany(r.ReadUInt16(), () =>
                {
                    int count = r.ReadUInt16(); r.ReadByte(); bool loop = r.ReadBoolean(); ReadGuid(r);
                    return (loop, string.Join(" ", ReadMany(count, () => { var p = ReadPoint(r); r.ReadBytes(24 + 6); return p.Item1; })));
                }); });
            }

            WriteRoad(false, (-20, 10), (-10, 10), (-11, -10), (-12, -10), (10, -10), (20, -10), (-13, -10), (30, 10));
            Assert.Equal(new[] { (false, "-20 -10"), (false, "10 20") }, MergeRoads());
            WriteRoad(true, (10, 10), (20, -10), (-10, -10), (-20, 10), (-30, 10));
            Assert.Equal(new[] { (false, "-20 -30 10 20") }, MergeRoads());
            WriteRoad(true, (10, 10), (20, -10), (-20, 10));
            Assert.Equal(new[] { (true, "10 20 -20") }, MergeRoads());
        }

        [Fact]
        public void TakesLightingAndWeatherFromTheChosenMap()
        {
            TestMap a = new(root, "A"), b = new(root, "B");
            SetHeights(b, (x, z) => 0);
            WriteLighting(a, 0.1f);
            WriteLighting(b, 0.5f, 0.75f);
            File.WriteAllText(Path.Combine(a.Path, "Environment/Ambience.unity3d"), "A");
            File.WriteAllText(Path.Combine(a.Path, "Config.json"), "{ \"Gravity\": 1, \"Weather_Override\": \"RAIN\" }");
            File.WriteAllText(Path.Combine(b.Path, "Config.json"), "{ \"Weather_Override\": \"SNOW\" }");
            Merge(a, b);
            Assert.Equal((0.1f, 0f, "A"), ReadLighting());

            string configPath = Path.Combine(OutputPath, "Config.json");
            JObject level = JObject.Parse(File.ReadAllText(configPath));
            level["Trains"] = new JArray(1);
            File.WriteAllText(configPath, level.ToString());

            foreach (string choice in new[] { "b", b.Path })
            {
                Config config = CreateConfig(a, b);
                config.OutputMap.LightingFrom = choice;
                config.Maps[1].Height = 32;
                MergeConfig(config);
                // One of 256 m for each 1 in the file
                Assert.Equal((0.625f, 0.875f, "B"), ReadLighting());
                Assert.False(File.Exists(Path.Combine(OutputPath, "Environment/Ambience.unity3d")));
                Assert.True(JToken.DeepEquals(JObject.Parse("{ \"Weather_Override\": \"SNOW\", \"Use_Legacy_Ground\": false, \"Trains\": [ 1 ] }"), JObject.Parse(File.ReadAllText(configPath))));
            }
            Assert.Contains(Directory.GetDirectories(BackupsPath), x => File.Exists(Path.Combine(x, "Environment/Ambience.unity3d")) && File.Exists(Path.Combine(x, "Config.json")));

            Config wrong = CreateConfig(a, b);
            wrong.OutputMap.LightingFrom = "C";
            Assert.Contains("LightingFrom", Assert.Single(ConfigResolver.Resolve(wrong)));
        }

        [Fact]
        public void MatchesGroundAndWaterOfTheMapNextToIt()
        {
            TestMap a = new(root, "A"), b = new(root, "B");
            SetHeights(a, (x, z) => 40 + z / 100f);
            // One mountain on the edge doesn't matter
            SetHeights(b, (x, z) => z / 100f + (z > 900 ? 300 : 0));
            WriteLighting(a, 0.25f);
            WriteLighting(b, 1f);
            File.WriteAllText(Path.Combine(b.Path, "Config.json"), "{ \"Use_Legacy_Water\": false }");
            File.WriteAllText(Path.Combine(b.Path, "Level.hierarchy"), "\"Items\" [ { \"Type\" \"SDG.Framework.Water.WaterVolume, X\" \"Item\" { \"Position\" { \"X\" \"0\" \"Y\" \"-50\" \"Z\" \"0\" } \"Scale\" { \"X\" \"1\" \"Y\" \"120\" \"Z\" \"1\" } \"Is_Sea_Level\" \"true\" } } ]");

            Config config = CreateConfig(a, b);
            config.Maps[0].Height = 3;
            config.Maps[1].Height = 7;
            Assert.Empty(ConfigResolver.Resolve(config));
            Assert.Equal(43f, HeightMatcher.MatchGround(config, config.Maps[1]).Value, 0.11);
            Assert.Equal(-33f, HeightMatcher.MatchGround(config, config.Maps[0]).Value, 0.11);
            // The sea is at 64 + 3 m on A and at 10 m on B
            Assert.Equal(57f, HeightMatcher.MatchWater(config, config.Maps[1]));

            config.Maps[1].StartCoordinate = new Coordinate() { X = 2, Y = 2 };
            Assert.Null(HeightMatcher.MatchGround(config, config.Maps[1]));
            WriteLighting(a, 1f);
            Assert.Null(HeightMatcher.MatchWater(config, config.Maps[1]));
        }

        [Fact]
        public void CroppedMapFitsWhereItsTilesFit()
        {
            Config config = CreateConfig(new TestMap(root, "A"));
            config.Maps[0].StartCoordinate = new Coordinate() { X = -1, Y = 1 };
            config.Maps[0].BypassTiles = new[] { new Coordinate() { X = 0, Y = 0 }, new Coordinate() { X = 0, Y = 1 }, new Coordinate() { X = 1, Y = 1 } };
            Assert.Empty(ConfigResolver.Resolve(config));
            Assert.Equal(EMapSize.Medium, config.OutputMap.Size);
            Assert.Contains("1 | A .", ConfigResolver.DrawLayout(config, out _));

            config.Maps[0].BypassTiles = config.Maps[0].BypassTiles.Append(new Coordinate() { X = 1, Y = 0 }).ToArray();
            Assert.Contains("All tiles", Assert.Single(ConfigResolver.Resolve(config)));
        }

        [Fact]
        public void ReadsNewSettingsFromTheConfig()
        {
            Config config = JsonConvert.DeserializeObject<Config>("{ \"Maps\": [ { \"Path\": \"A\", \"Height\": -2.5, \"LeaveOut\": [ \"Loot\", \"playerSpawns\" ], \"IgnoreAirdropNodes\": true } ], \"OutputMap\": { \"BlendDistance\": 64 } }");
            Assert.Equal(new[] { EMapContent.Loot, EMapContent.PlayerSpawns, EMapContent.Airdrops }, Enum.GetValues<EMapContent>().Where(x => !config.Maps[0].Copies(x)));
            Assert.Contains("\"Loot\"", config.ToJson());

            TestMap map = new(root, "A");
            foreach (Action<Config> change in new Action<Config>[] { x => x.Maps[0].Height = 501, x => x.Maps[0].Height = float.NaN, x => x.OutputMap.BlendDistance = -1 })
            {
                config = CreateConfig(map);
                change(config);
                Assert.Contains("has to be between", Assert.Single(ConfigResolver.Resolve(config)));
            }
        }
    }
}
