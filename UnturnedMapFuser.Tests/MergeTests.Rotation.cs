using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnturnedMapFuser.Helpers;
using UnturnedMapFuser.Models.Contents;
using UnturnedMapFuser.Models.Contents.Navigations;
using UnturnedMapFuser.Services;
using UnturnedMapFuser.Unturned.Unity;
using Xunit;

namespace UnturnedMapFuser.Tests
{
    public sealed partial class MergeTests
    {
        // The turned map is the second one, so it is also moved by this
        private const int MovedX = 1024, MovedZ = -1024;

        /// <summary>Clockwise from above, with x to the right and z up. Written differently than in the tool on purpose</summary>
        private static (float X, float Z) Turn(float x, float z, int degrees)
        {
            double angle = -degrees * Math.PI / 180;
            return ((float)Math.Round(x * Math.Cos(angle) - z * Math.Sin(angle), 3), (float)Math.Round(x * Math.Sin(angle) + z * Math.Cos(angle), 3));
        }

        private static (float, float, float) TurnAndMove((float X, float Y, float Z) p, int degrees)
        {
            var (x, z) = Turn(p.X, p.Z, degrees);
            return (x + MovedX, p.Y, z + MovedZ);
        }

        private void MergeTurned(int degrees)
        {
            Config config = CreateConfig(new TestMap(root, "A", withTerrain: true), new TestMap(root, "B", withTerrain: true));
            config.Maps[1].Rotation = degrees;
            Assert.Empty(ConfigResolver.Resolve(config));
            MapMerger.Merge(config, BackupsPath);
        }

        [Fact]
        public void TurnsClockwise()
        {
            // What is in the north goes to the east
            Assert.Equal((10f, 0f), new MapRotation(90).RotatePoint(0f, 10f));
            Assert.Equal((10f, 0f), Turn(0, 10, 90));
            Assert.Equal(270, new MapRotation(-90).Degrees);
            Assert.Equal(0, new MapRotation(360).Degrees);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(90)]
        [InlineData(180)]
        [InlineData(270)]
        public void TurnsTerrain(int degrees)
        {
            MergeTurned(degrees);
            string hierarchy = File.ReadAllText(Path.Combine(OutputPath, "Level.hierarchy"));

            for (int tileX = -1; tileX < 1; tileX++)
            {
                for (int tileY = -1; tileY < 1; tileY++)
                {
                    int startX = tileX * 1024, startZ = tileY * 1024;
                    // Position in the merged map back to the position in the original one
                    (float X, float Z) Original(float x, float z) => Turn(startX + x, startZ + z, -degrees);
                    byte[] ReadTile(string file) => File.ReadAllBytes(Path.Combine(OutputPath, "Landscape", string.Format(file, tileX + 1, tileY - 1)));

                    byte[] heights = ReadTile("Heightmaps/Tile_{0}_{1}_Source.heightmap");
                    byte[] materials = ReadTile("Splatmaps/Tile_{0}_{1}_Source.splatmap");
                    byte[] holes = ReadTile("Holes/Tile_{0}_{1}.bin");
                    Assert.Equal((257 * 257 * 2, 256 * 256 * 8, 1 + 256 * 32), (heights.Length, materials.Length, holes.Length));
                    Assert.Equal(1, holes[0]);

                    int mistakes = 0;
                    for (int i = 0; i < 257; i++)
                    {
                        for (int j = 0; j < 257; j++)
                        {
                            var (x, z) = Original(j * 4, i * 4);
                            int index = (i * 257 + j) * 2;
                            mistakes += (ushort)(heights[index] << 8 | heights[index + 1]) == TestMap.GetHeight((int)x, (int)z) ? 0 : 1;

                            if (i == 256 || j == 256) { continue; }
                            (x, z) = Original(j * 4 + 2, i * 4 + 2);
                            mistakes += (holes[1 + i * 32 + j / 8] >> (j % 8) & 1) == (TestMap.IsSolid(x, z) ? 1 : 0) ? 0 : 1;
                            for (int layer = 0; layer < 8; layer++)
                            {
                                mistakes += materials[(i * 256 + j) * 8 + layer] == TestMap.GetMaterial(x, z, layer) ? 0 : 1;
                            }
                        }
                    }
                    Assert.Equal(0, mistakes);

                    // The list of materials has to go with its tile
                    var (centerX, centerZ) = Original(512, 512);
                    string materialName = $"B {Math.Floor(centerX / 1024)} {Math.Floor(centerZ / 1024)}";
                    Assert.Matches($"\"X\" \"{tileX + 1}\"\\s+\"Y\" \"{tileY - 1}\"\\s+}}\\s+\"Materials\"\\s+\\[\\s+{{\\s+\"GUID\" \"{materialName}\"", hierarchy);
                }
            }
        }

        [Theory]
        [InlineData(90)]
        [InlineData(180)]
        [InlineData(270)]
        public void TurnsEverythingOnTheMap(int degrees)
        {
            MergeTurned(degrees);
            var inside = TurnAndMove(TestMap.Inside, degrees);

            var objects = Read("Level/Objects.dat", r =>
            {
                r.ReadBytes(5);
                return ReadRegions(r, () => { var p = ReadPoint(r); var angles = ReadPoint(r); r.ReadBytes(12 + 2 + 18 + 1 + 4 + 18 + 4 + 1); return (p, angles); });
            });
            Assert.Equal(new[] { (First, (1f, 2f, 3f)), (inside, (1f, 2f + degrees, 3f)) }, objects.OrderBy(x => x.p.Item1 >= 0));

            var trees = Read("Terrain/Trees.dat", r =>
            {
                r.ReadByte();
                return ReadMany(r.ReadInt32(), () => { ReadGuid(r); var p = ReadPoint(r); var angles = ReadPoint(r); r.ReadBytes(13); return (p, angles); });
            });
            Assert.Contains((inside, (4f, (50f + degrees) % 360, 6f)), trees);

            var vehicles = Read("Spawns/Vehicles.dat", r =>
            {
                r.ReadByte();
                ReadMany(r.ReadByte(), () => { r.ReadBytes(3); r.ReadString(); r.ReadBytes(3); return 0; });
                return ReadMany(r.ReadUInt16(), () => { r.ReadByte(); return (ReadPoint(r), r.ReadByte() * 2); });
            });
            Assert.Equal(new[] { (First, 90), (inside, (90 + degrees) % 360) }, vehicles);

            var joints = Read("Environment/Paths.dat", r =>
            {
                r.ReadByte();
                return ReadMany(r.ReadUInt16(), () =>
                {
                    int count = r.ReadUInt16();
                    r.ReadBytes(2 + 18);
                    return ReadMany(count, () => { var joint = (ReadPoint(r), ReadPoint(r), ReadPoint(r)); r.ReadBytes(6); return joint; });
                });
            })[1];
            var (tangentX, tangentZ) = Turn(1, 0, degrees);
            Assert.Equal(inside, joints[0].Item1);
            Assert.Equal(TurnAndMove((150, 5, 200), degrees), joints[1].Item1);
            Assert.All(joints, x => Assert.Equal(((-tangentX, 0f, -tangentZ), (tangentX, 0f, tangentZ)), (x.Item2, x.Item3)));

            string hierarchy = File.ReadAllText(Path.Combine(OutputPath, "Level.hierarchy"));
            var node = Regex.Matches(hierarchy, "\"Position\"\\s+{\\s+\"X\" \"(.+)\"\\s+\"Y\" \"5\"\\s+\"Z\" \"(.+)\"\\s+}\\s+\"Rotation\"\\s+{\\s+\"X\" \"(.+)\"\\s+\"Y\" \"(.+)\"\\s+\"Z\" \"(.+)\"\\s+\"W\" \"(.+)\"").Last();
            float[] values = node.Groups.Values.Skip(1).Select(x => float.Parse(x.Value, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            Assert.Equal((inside.Item1, inside.Item3), (values[0], values[1]));
            Assert.Equal(new[] { 0, Math.Sin(degrees * Math.PI / 360), 0, Math.Cos(degrees * Math.PI / 360) }, values.Skip(2).Select(x => (double)x), (x, y) => Math.Abs(x - y) < 0.0001);

            Read("Foliage.blob", r =>
            {
                r.ReadInt32();
                var tile = ReadMany(r.ReadInt32(), () => { var t = (r.ReadInt32(), r.ReadInt32()); r.ReadInt64(); return t; })[1];
                Assert.Equal(((int)Math.Floor(inside.Item1 / 32), (int)Math.Floor(inside.Item3 / 32)), tile);
                r.ReadBytes(r.ReadInt32() * 16 + 4 + 4 + 4 + 65 + 12);
                var columns = ReadMany(4, () => { var c = ReadPoint(r); r.ReadSingle(); return c; });
                var (rightX, rightZ) = Turn(1, 0, degrees);
                var (forwardX, forwardZ) = Turn(0, 1, degrees);
                Assert.Equal(new[] { (rightX, 0f, rightZ), (0f, 1f, 0f), (forwardX, 0f, forwardZ), inside }, columns);
                r.ReadByte();
                return 0;
            });
        }

        [Theory]
        [InlineData(90)]
        [InlineData(180)]
        [InlineData(270)]
        public void TurnsNavigation(int degrees)
        {
            MergeTurned(degrees);
            var inside = TurnAndMove(TestMap.Inside, degrees);

            Assert.Equal(inside, Read("Environment/Bounds.dat", r => { r.ReadByte(); return ReadMany(r.ReadByte(), () => { var p = ReadPoint(r); ReadPoint(r); return p; }); })[1]);
            var flag = Read("Environment/Flags.dat", r => { r.ReadByte(); return ReadMany(r.ReadByte(), () => (ReadPoint(r), r.ReadSingle(), r.ReadSingle())); })[1];
            Assert.Equal((inside, degrees == 180 ? 0.1f : 0.2f, degrees == 180 ? 0.2f : 0.1f), flag);

            // 3 x 2 tiles of 12.8 m, which reach over bounds of 30 x 20 m
            const float tileSize = 12.8f;
            NavigationsDataContent content = new()
            {
                ForcedBoundsCenter = new Vector3(115, 1, 210), ForcedBoundsSize = new Vector3(30, 9, 20), TileXCount = 3, TileZCount = 2,
                NavmeshTiles = Enumerable.Range(0, 6).Select(i => new NavmeshTileData()
                {
                    Verts = new[] { new NavmeshTileVertData() { X = 100_000 + i % 3 * 12_800 + 1000, Y = i, Z = 200_000 + i / 3 * 12_800 + 3000 } }
                }).ToArray()
            };
            content.Rotate(new MapRotation(degrees));

            Assert.Equal(degrees == 180 ? (3, 2) : (2, 3), (content.TileXCount, content.TileZCount));
            Assert.Equal(9, content.ForcedBoundsSize.y);
            for (int i = 0; i < 6; i++)
            {
                NavmeshTileVertData vert = content.NavmeshTiles[i].Verts[0];
                var (x, z) = Turn(101 + vert.Y % 3 * tileSize, 203 + vert.Y / 3 * tileSize, degrees);
                Assert.Equal(((int)Math.Round(x * 1000), (int)Math.Round(z * 1000)), (vert.X, vert.Z));

                // Unturned expects the point in the tile with this index
                Assert.Equal(i % content.TileXCount, (int)Math.Floor((x - content.ForcedBoundsCenter.x + content.ForcedBoundsSize.x / 2) / tileSize));
                Assert.Equal(i / content.TileXCount, (int)Math.Floor((z - content.ForcedBoundsCenter.z + content.ForcedBoundsSize.z / 2) / tileSize));
            }
        }

        [Fact]
        public void TurnsLeftOutTilesWithTheMap()
        {
            Config config = CreateConfig(new TestMap(root, "A", withTerrain: true));
            config.Maps[0].Rotation = 90;
            // The bottom left tile goes to the top left
            config.Maps[0].BypassTiles = new[] { new Models.Coordinate() { X = 0, Y = 0 } };
            Assert.Empty(ConfigResolver.Resolve(config));
            Assert.Contains("1 | . A", ConfigResolver.DrawLayout(config, out _));

            MapMerger.Merge(config, BackupsPath);
            Assert.Equal(new[] { "Tile_-1_-1.bin", "Tile_0_-1.bin", "Tile_0_0.bin" }, Directory.GetFiles(Path.Combine(OutputPath, "Landscape/Holes")).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        }

        [Fact]
        public void RefusesWhatCanNotBeTurned()
        {
            Config config = CreateConfig(new TestMap(root, "A", withTerrain: true));
            config.Maps[0].Rotation = 45;
            Assert.Contains("Rotation", Assert.Single(ConfigResolver.Resolve(config)));

            config.Maps[0].Rotation = 90;
            Assert.Empty(ConfigResolver.Resolve(config));
            File.WriteAllText(Path.Combine(config.Maps[0].Path, "Landscape/Heightmaps/Tile_0_0_Source.heightmap"), "short");
            Assert.Throws<InvalidDataException>(() => MapMerger.Merge(config, BackupsPath));
            Assert.False(Directory.Exists(OutputPath));
        }
    }
}
