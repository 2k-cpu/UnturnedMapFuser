using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnturnedMapFuser.Models;
using UnturnedMapFuser.Models.Configs;
using UnturnedMapFuser.Models.Enums;
using UnturnedMapFuser.Services;
using Xunit;

namespace UnturnedMapFuser.Tests
{
    public sealed partial class MergeTests : IDisposable
    {
        private readonly string root = Directory.CreateTempSubdirectory("unturnedmapfuser").FullName;
        private string OutputPath => Path.Combine(root, "Merged");
        private string BackupsPath => Path.Combine(root, "backups");

        // TestMap.Inside of the first and the second map in the merged map
        private static readonly (float, float, float) First = (100 - 1024, 5, 200 - 1024);
        private static readonly (float, float, float) Second = (100 + 1024, 5, 200 - 1024);

        public void Dispose() => Directory.Delete(root, true);

        private Config CreateConfig(params TestMap[] maps) => new()
        {
            Maps = maps.Select((x, i) => new CopyMapConfig() { Path = x.Path, StartCoordinate = new Coordinate() { X = i * 2, Y = 0 } }).ToList(),
            OutputMap = new OutputMapConfig() { Path = OutputPath }
        };

        private Config Merge(params TestMap[] maps)
        {
            Config config = CreateConfig(maps);
            Assert.Empty(ConfigResolver.Resolve(config));
            MapMerger.Merge(config, BackupsPath);
            return config;
        }

        private T Read<T>(string file, Func<BinaryReader, T> read)
        {
            using BinaryReader reader = new(File.OpenRead(Path.Combine(OutputPath, file)));
            T result = read(reader);
            Assert.Equal(reader.BaseStream.Length, reader.BaseStream.Position);
            return result;
        }

        private static (float, float, float) ReadPoint(BinaryReader r) => (r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

        private static Guid ReadGuid(BinaryReader r)
        {
            Assert.Equal(16, r.ReadUInt16());
            return new Guid(r.ReadBytes(16));
        }

        private static List<T> ReadMany<T>(int count, Func<T> read) => Enumerable.Range(0, count).Select(_ => read()).ToList();

        private static List<T> ReadRegions<T>(BinaryReader r, Func<T> read) => ReadMany(64 * 64, () => ReadMany(r.ReadUInt16(), read)).SelectMany(x => x).ToList();

        [Fact]
        public void FillsInSizesAndShifts()
        {
            Config config = Merge(new TestMap(root, "A"), new TestMap(root, "B"));

            Assert.Equal(EMapSize.Large, config.OutputMap.Size);
            Assert.All(config.Maps, x => Assert.Equal(EMapSize.Medium, x.Size));
            Assert.Equal((-1024, -1024), (config.Maps[0].ShiftX, config.Maps[0].ShiftY));
            Assert.Equal((1024, -1024), (config.Maps[1].ShiftX, config.Maps[1].ShiftY));
        }

        [Fact]
        public void CreatesNewMapThatCanBeEdited()
        {
            Merge(new TestMap(root, "A"), new TestMap(root, "B"));

            byte[] level = File.ReadAllBytes(Path.Combine(OutputPath, "Level.dat"));
            Assert.Equal(new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 3, 0 }, level);
            Assert.True(File.Exists(Path.Combine(OutputPath, ".unlocker")));
        }

        // Unturned replaces all terrain with a flat one unless one of these is there. See LevelGround.load
        private void AssertTerrainIsUsed(bool withConfig)
        {
            Assert.Equal("1", File.ReadAllText(Path.Combine(OutputPath, "Terrain/TerrainWasAutoConverted.txt")));
            if (withConfig)
            {
                Assert.False((bool)JObject.Parse(File.ReadAllText(Path.Combine(OutputPath, "Config.json")))["Use_Legacy_Ground"]);
            }
        }

        [Fact]
        public void UnturnedUsesTheMergedTerrain()
        {
            TestMap a = new(root, "A"), b = new(root, "B");
            Merge(a, b);
            AssertTerrainIsUsed(true);

            // Merging again repairs a map made by version 1.0.0
            File.Delete(Path.Combine(OutputPath, "Config.json"));
            File.Delete(Path.Combine(OutputPath, "Terrain/TerrainWasAutoConverted.txt"));
            Merge(a, b);
            AssertTerrainIsUsed(true);
        }

        [Fact]
        public void KeepsConfigOfMapCreatedInTheEditor()
        {
            Directory.CreateDirectory(OutputPath);
            File.Copy(Path.Combine(new TestMap(root, "Empty", size: 3).Path, "Level.dat"), Path.Combine(OutputPath, "Level.dat"));
            Merge(new TestMap(root, "A"));
            AssertTerrainIsUsed(false);
            Assert.False(File.Exists(Path.Combine(OutputPath, "Config.json")));

            File.WriteAllText(Path.Combine(OutputPath, "Config.json"), "{ }");
            Merge(new TestMap(root, "A"));
            AssertTerrainIsUsed(false);
            Assert.Equal("{ }", File.ReadAllText(Path.Combine(OutputPath, "Config.json")));
        }

        [Fact]
        public void CopiesLevelSettings()
        {
            TestMap a = new(root, "A"), b = new(root, "B");
            File.WriteAllText(Path.Combine(a.Path, "Config.json"), "{ /* comment */ \"use_legacy_water\": false, \"Use_Legacy_Ground\": true, \"Trains\": [ {} ], \"RequiredWorkshopFileIds\": [ 1, 2 ], }");
            File.WriteAllText(Path.Combine(b.Path, "Config.json"), "{ \"Gravity\": 5, \"RequiredWorkshopFileIds\": [ 2, 3 ] }");
            Merge(a, b);

            JObject config = JObject.Parse(File.ReadAllText(Path.Combine(OutputPath, "Config.json")));
            Assert.True(JToken.DeepEquals(JObject.Parse("{ \"Use_Legacy_Water\": false, \"Use_Legacy_Ground\": false, \"RequiredWorkshopFileIds\": [ 1, 2, 3 ] }"), config), config.ToString());
        }

        [Fact]
        public void RefusesMapsWithOnlyOldTerrain()
        {
            TestMap map = new(root, "A");
            File.WriteAllText(Path.Combine(map.Path, "Terrain/Heightmap.png"), "");
            Assert.Empty(ConfigResolver.Resolve(CreateConfig(map)));

            Directory.Delete(Path.Combine(map.Path, "Landscape"), true);
            Assert.Contains("old format", Assert.Single(ConfigResolver.Resolve(CreateConfig(map))));
        }

        [Fact]
        public void MergesObjectsWithOverrides()
        {
            Merge(new TestMap(root, "A"), new TestMap(root, "B"));

            var objects = Read("Level/Objects.dat", r =>
            {
                Assert.Equal(12, r.ReadByte());
                Assert.Equal(3u, r.ReadUInt32());
                return ReadRegions(r, () =>
                {
                    var point = ReadPoint(r);
                    ReadPoint(r);
                    ReadPoint(r);
                    r.ReadUInt16();
                    ReadGuid(r);
                    r.ReadByte();
                    return (point, Id: r.ReadUInt32(), Material: ReadGuid(r), Index: r.ReadInt32(), Culling: r.ReadBoolean());
                });
            });

            Assert.Equal(new[] { First, Second }, objects.Select(x => x.point));
            Assert.Equal(new uint[] { 1, 2 }, objects.Select(x => x.Id));
            Assert.All(objects, x => Assert.Equal((TestMap.MaterialGuid, 3, true), (x.Material, x.Index, x.Culling)));
        }

        [Theory]
        [InlineData(8, 8, 8)]
        [InlineData(7, 7, 7)]
        [InlineData(6, 6, 6)]
        [InlineData(6, 7, 7)]
        [InlineData(8, 6, 8)]
        public void MergesTreesOfDifferentVersions(byte firstVersion, byte secondVersion, byte outputVersion)
        {
            Merge(new TestMap(root, "A", treesVersion: firstVersion), new TestMap(root, "B", treesVersion: secondVersion));

            var trees = Read("Terrain/Trees.dat", r =>
            {
                Assert.Equal(outputVersion, r.ReadByte());
                if (outputVersion < 7)
                {
                    return ReadRegions(r, () => { r.ReadUInt16(); ReadGuid(r); var point = ReadPoint(r); r.ReadBoolean(); return (point, Scale: 0f); });
                }

                return ReadMany(r.ReadInt32(), () =>
                {
                    Assert.Equal(TestMap.TreeGuid, ReadGuid(r));
                    var point = ReadPoint(r);
                    float scale = 0;
                    if (outputVersion >= 8) { ReadPoint(r); scale = ReadPoint(r).Item1; }
                    r.ReadBoolean();
                    return (point, Scale: scale);
                });
            });

            Assert.Equal(new[] { First, Second }, trees.Select(x => x.point));
            if (outputVersion == 8)
            {
                Assert.Equal(1.5f, trees[0].Scale);
                Assert.Equal(secondVersion == 8 ? 1.5f : 1.1f, trees[1].Scale);
            }
        }

        [Fact]
        public void MergesRoadsWithAssets()
        {
            Merge(new TestMap(root, "A"), new TestMap(root, "B"));

            Read("Environment/Paths.dat", r =>
            {
                Assert.Equal(6, r.ReadByte());
                return ReadMany(r.ReadUInt16(), () =>
                {
                    int joints = r.ReadUInt16();
                    r.ReadByte();
                    r.ReadBoolean();
                    Assert.Equal(TestMap.RoadGuid, ReadGuid(r));
                    return ReadMany(joints, () => r.ReadBytes(9 * 4 + 1 + 4 + 1));
                });
            });
        }

        [Theory]
        [InlineData(9, 9, 0)]
        [InlineData(8, 8, 1)]
        [InlineData(7, 7, 2)]
        public void KeepsOnlyNodesThatUnturnedWillConvert(byte version, byte outputVersion, byte count)
        {
            Merge(new TestMap(root, "A", nodesVersion: version));

            byte[] nodes = File.ReadAllBytes(Path.Combine(OutputPath, "Environment/Nodes.dat"));
            Assert.Equal(new[] { outputVersion, count }, nodes.Take(2));
        }

        [Fact]
        public void KeepsFlagsBoundsAndNavmeshesTogether()
        {
            Merge(new TestMap(root, "A"), new TestMap(root, "B"));

            var flags = Read("Environment/Flags.dat", r => { r.ReadByte(); return ReadMany(r.ReadByte(), () => { var p = ReadPoint(r); r.ReadInt64(); return p; }); });
            var bounds = Read("Environment/Bounds.dat", r => { r.ReadByte(); return ReadMany(r.ReadByte(), () => { var p = ReadPoint(r); ReadPoint(r); return p; }); });
            var names = Read("Environment/Flags_Data.dat", r => { r.ReadByte(); return ReadMany(r.ReadByte(), () => { string s = r.ReadString(); r.ReadBytes(7); return s; }); });

            Assert.Equal(new[] { First, Second }, flags);
            Assert.Equal(flags, bounds);
            Assert.Equal(new[] { "d1", "d1" }, names);

            for (int i = 0; i < 2; i++)
            {
                var (center, x, z) = Read($"Environment/Navigation_{i}.dat", r =>
                {
                    r.ReadByte();
                    var center = ReadPoint(r);
                    r.ReadBytes(12 + 2 + 2 + 3 * 2 + 2);
                    int x = r.ReadInt32();
                    Assert.Equal(5_000, r.ReadInt32());
                    return (center, x, r.ReadInt32());
                });
                Assert.Equal(flags[i], center);
                Assert.Equal(((int)(flags[i].Item1 * 1000), (int)(flags[i].Item3 * 1000)), (x, z));
            }
            Assert.False(File.Exists(Path.Combine(OutputPath, "Environment/Navigation_2.dat")));
        }

        [Fact]
        public void MergesFoliage()
        {
            TestMap a = new(root, "A"), b = new(root, "B");
            Merge(a, b);

            Read("Foliage.blob", r =>
            {
                Assert.Equal(2, r.ReadInt32());
                var tiles = ReadMany(r.ReadInt32(), () => (r.ReadInt32(), r.ReadInt32(), Offset: r.ReadInt64()));
                Assert.Equal(new[] { (3 - 32, 6 - 32), (3 + 32, 6 - 32) }, tiles.Select(x => (x.Item1, x.Item2)));
                var assets = ReadMany(r.ReadInt32(), () => new Guid(r.ReadBytes(16)));
                Assert.Equal(new[] { a.FoliageGuid, b.FoliageGuid }, assets);

                long start = r.BaseStream.Position;
                for (int i = 0; i < tiles.Count; i++)
                {
                    Assert.Equal(start + tiles[i].Offset, r.BaseStream.Position);
                    Assert.Equal((1, i, 1), (r.ReadInt32(), r.ReadInt32(), r.ReadInt32()));
                    r.ReadBytes(12 * 4);
                    Assert.Equal(i == 0 ? First : Second, ReadPoint(r));
                    Assert.Equal(1f, r.ReadSingle());
                    Assert.True(r.ReadBoolean());
                }
                return 0;
            });

            string hierarchy = File.ReadAllText(Path.Combine(OutputPath, "Level.hierarchy"));
            Assert.Single(Regex.Matches(hierarchy, "Foliage.FoliageSystem"));
            Assert.Contains("\"-29\"", hierarchy);
        }

        [Fact]
        public void MergesHierarchy()
        {
            Merge(new TestMap(root, "A"), new TestMap(root, "B"));
            string hierarchy = File.ReadAllText(Path.Combine(OutputPath, "Level.hierarchy"));

            Assert.Single(Regex.Matches(hierarchy, "Landscapes.Landscape,"));
            Assert.Equal(2, Regex.Matches(hierarchy, "AirdropDevkitNode").Count);
            Assert.DoesNotContain("KillVolume", hierarchy);
            Assert.Contains("\"B \\\"]}\\\" town\"", hierarchy);
            Assert.Contains("\"X\" \"1124\"", hierarchy);

            var ids = Regex.Matches(hierarchy, "\"Instance_ID\" \"(\\d+)\"").Select(x => x.Groups[1].Value).ToList();
            Assert.Equal(ids.Count, ids.Distinct().Count());

            // Materials have to stay with the terrain they belong to
            var tiles = Regex.Matches(hierarchy, "\"X\" \"(-?\\d+)\"\\s+\"Y\" \"(-?\\d+)\"\\s+}\\s+\"Materials\"\\s+\\[\\s+{\\s+\"GUID\" \"([^\"]+)\"");
            Assert.Equal(8, tiles.Count);
            Assert.All(tiles, x => Assert.Equal(x.Groups[3].Value,
                File.ReadAllText(Path.Combine(OutputPath, $"Landscape/Heightmaps/Tile_{x.Groups[1]}_{x.Groups[2]}_Source.heightmap"))));
        }

        [Fact]
        public void WritesOnlySpawnsThatAreCounted()
        {
            Merge(new TestMap(root, "A"), new TestMap(root, "B"));

            var spawns = Read("Spawns/Vehicles.dat", r =>
            {
                r.ReadByte();
                ReadMany(r.ReadByte(), () => { r.ReadBytes(3); string name = r.ReadString(); r.ReadBytes(3); return name; });
                return ReadMany(r.ReadUInt16(), () => { byte type = r.ReadByte(); var p = ReadPoint(r); r.ReadByte(); return (type, p); });
            });
            Assert.Equal(new[] { ((byte)0, First), ((byte)1, Second) }, spawns);
        }

        [Fact]
        public void KeepsZombieTablesUniqueAndTheirLoot()
        {
            Merge(new TestMap(root, "A"), new TestMap(root, "B"));

            var tables = Read("Spawns/Zombies.dat", r =>
            {
                Assert.Equal((10, 7), (r.ReadByte(), r.ReadInt32()));
                return ReadMany(r.ReadByte(), () =>
                {
                    int id = r.ReadInt32();
                    r.ReadBytes(3);
                    r.ReadString();
                    r.ReadBytes(1 + 2 + 1);
                    byte loot = r.ReadByte();
                    r.ReadBytes(2 + 4 + 4);
                    r.ReadString();
                    r.ReadByte();
                    return (id, loot);
                });
            });
            Assert.Equal(new[] { (5, (byte)0), (6, (byte)1) }, tables);
        }

        [Fact]
        public void DoesNotChangeSourceMaps()
        {
            TestMap map = new(root, "A");
            File.Delete(Path.Combine(map.Path, "Spawns/Vehicles.dat"));
            Dictionary<string, string> GetFiles() => Directory.GetFiles(map.Path, "*", SearchOption.AllDirectories).ToDictionary(x => x, x => Convert.ToBase64String(File.ReadAllBytes(x)));

            var before = GetFiles();
            Merge(map);
            Assert.Equal(before, GetFiles());
        }

        [Fact]
        public void BacksUpReplacedFilesAndKeepsTheRest()
        {
            TestMap map = new(root, "A");
            Merge(map);
            string trees = Path.Combine(OutputPath, "Terrain/Trees.dat");
            string lighting = Path.Combine(OutputPath, "Environment/Lighting.dat");
            string navigation = Path.Combine(OutputPath, "Environment/Navigation_9.dat");
            foreach (string file in new[] { trees, lighting, navigation }) { File.WriteAllText(file, "mine"); }

            Merge(map);

            string backup = Assert.Single(Directory.GetDirectories(BackupsPath));
            Assert.Equal("mine", File.ReadAllText(Path.Combine(backup, "Terrain/Trees.dat")));
            Assert.Equal("mine", File.ReadAllText(Path.Combine(backup, "Environment/Navigation_9.dat")));
            Assert.Equal("mine", File.ReadAllText(lighting));
            Assert.NotEqual("mine", File.ReadAllText(trees));
            Assert.False(File.Exists(navigation));
        }

        [Fact]
        public void DoesNotTouchOutputWhenMapIsFromNewerUnturned()
        {
            Merge(new TestMap(root, "A"));
            byte[] before = File.ReadAllBytes(Path.Combine(OutputPath, "Terrain/Trees.dat"));

            Config config = CreateConfig(new TestMap(root, "A"), new TestMap(root, "B", treesVersion: 9));
            Assert.Empty(ConfigResolver.Resolve(config));
            Assert.Throws<NotSupportedException>(() => MapMerger.Merge(config, BackupsPath));

            Assert.Equal(before, File.ReadAllBytes(Path.Combine(OutputPath, "Terrain/Trees.dat")));
        }

        [Fact]
        public void OverlappingMapsUseTerrainAndFoliageOfTheLastOne()
        {
            TestMap a = new(root, "A"), b = new(root, "B");
            Config config = CreateConfig(a, b);
            config.Maps[1].StartCoordinate.X = 0;
            Assert.Empty(ConfigResolver.Resolve(config));
            ConfigResolver.DrawLayout(config, out var overlaps);
            MapMerger.Merge(config, BackupsPath);

            Assert.Equal(new[] { ("A", "B") }, overlaps);
            byte[] foliage = File.ReadAllBytes(Path.Combine(OutputPath, "Foliage.blob"));
            Assert.Equal(1, BitConverter.ToInt32(foliage, 4));
            Assert.Equal(b.FoliageGuid, new Guid(foliage.AsSpan(8 + 16 + 4, 16)));
        }

        [Fact]
        public void ReportsConfigMistakes()
        {
            TestMap map = new(root, "A");

            Config config = CreateConfig(map);
            config.OutputMap.Path = map.Path;
            Assert.Contains("different directory", Assert.Single(ConfigResolver.Resolve(config)));

            config = CreateConfig(map);
            config.Maps[0].Path += "missing";
            Assert.Contains("does not exist", Assert.Single(ConfigResolver.Resolve(config)));

            config = CreateConfig(map);
            config.Maps[0].StartCoordinate = null;
            Assert.Contains("StartCoordinate", Assert.Single(ConfigResolver.Resolve(config)));

            Assert.Single(ConfigResolver.Resolve(new Config()));
        }
    }
}
