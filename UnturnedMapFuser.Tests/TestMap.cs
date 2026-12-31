using System;
using System.IO;
using System.Linq;
using System.Text;

namespace UnturnedMapFuser.Tests
{
    /// <summary>
    /// Writes small maps byte by byte in the format of the save methods in Unturned 3.26.3.17,
    /// without using the code of the tool, so a mistake in it can't hide itself.
    /// Everything is at the Inside point and, where it makes sense, also at the Outside point beyond the map border.
    /// </summary>
    internal class TestMap
    {
        public static readonly (float X, float Y, float Z) Inside = (100, 5, 200);
        public static readonly (float X, float Y, float Z) Outside = (1500, 5, 0);
        public static readonly Guid TreeGuid = new("00000000-0000-0000-0000-000000000005");
        public static readonly Guid RoadGuid = new("00000000-0000-0000-0000-000000000006");
        public static readonly Guid MaterialGuid = new("00000000-0000-0000-0000-000000000007");

        public string Name { get; }
        public string Path { get; }
        /// <summary>Different in every map, but starts with the same byte</summary>
        public Guid FoliageGuid { get; }

        public TestMap(string root, string name, byte treesVersion = 8, byte nodesVersion = 9, byte size = 2, bool withTerrain = false)
        {
            Name = name;
            Path = System.IO.Path.Combine(root, name);
            FoliageGuid = new Guid(name[0], 0, 0, new byte[8]);

            Write("Level.dat", w => { w.Write((byte)2); w.Write(1UL); w.Write(size); w.Write((byte)0); });
            Write("Level/Objects.dat", w =>
            {
                w.Write((byte)12);
                w.Write(50u);
                WriteRegions(w, new[] { Inside, Outside }, (w, p) =>
                {
                    WritePoint(w, p);
                    WritePoint(w, (1, 2, 3));
                    WritePoint(w, (1, 1, 2));
                    w.Write((ushort)7);
                    WriteGuid(w, TreeGuid);
                    w.Write((byte)1);
                    w.Write(9u);
                    WriteGuid(w, MaterialGuid);
                    w.Write(3);
                    w.Write(true);
                });
            });
            Write("Terrain/Trees.dat", w => WriteTrees(w, treesVersion));
            Write("Environment/Paths.dat", w =>
            {
                w.Write((byte)6);
                w.Write((ushort)1);
                w.Write((ushort)2);
                w.Write((byte)0);
                w.Write(false);
                WriteGuid(w, RoadGuid);
                for (int i = 0; i < 2; i++)
                {
                    WritePoint(w, (Inside.X + i * 50, Inside.Y, Inside.Z));
                    WritePoint(w, (-1, 0, 0));
                    WritePoint(w, (1, 0, 0));
                    w.Write((byte)1);
                    w.Write(0.5f);
                    w.Write(true);
                }
            });
            Write("Environment/Nodes.dat", w =>
            {
                w.Write(nodesVersion);
                w.Write((byte)2);
                WritePoint(w, Inside);
                w.Write((byte)0);
                w.Write("Town");
                WritePoint(w, Inside);
                w.Write((byte)1);
                w.Write(0.2f);
                w.Write(false);
                w.Write(true);
                w.Write(true);
            });

            // The first flag is outside, so indexes of flags have to change
            Write("Environment/Flags.dat", w =>
            {
                w.Write((byte)4);
                w.Write((byte)2);
                foreach (var point in new[] { Outside, Inside }) { WritePoint(w, point); w.Write(0.1f); w.Write(0.2f); }
            });
            Write("Environment/Bounds.dat", w =>
            {
                w.Write((byte)1);
                w.Write((byte)2);
                foreach (var point in new[] { Outside, Inside }) { WritePoint(w, point); WritePoint(w, (128, 128, 128)); }
            });
            Write("Environment/Flags_Data.dat", w =>
            {
                w.Write((byte)5);
                w.Write((byte)2);
                for (byte i = 0; i < 2; i++) { w.Write("d" + i); w.Write((byte)(10 + i)); w.Write(true); w.Write(false); w.Write(-1); }
            });
            for (int i = 0; i < 2; i++)
            {
                Write($"Environment/Navigation_{i}.dat", w =>
                {
                    w.Write((byte)1);
                    WritePoint(w, i == 0 ? Outside : Inside);
                    WritePoint(w, (64, 64, 64));
                    w.Write((byte)1);
                    w.Write((byte)1);
                    w.Write((ushort)3);
                    for (ushort k = 0; k < 3; k++) { w.Write(k); }
                    w.Write((ushort)1);
                    w.Write(100_000);
                    w.Write(5_000);
                    w.Write(200_000);
                });
            }

            Write("Spawns/Items.dat", w => { w.Write((byte)4); w.Write((byte)1); WriteTable(w); });
            Write("Spawns/Vehicles.dat", w =>
            {
                w.Write((byte)4);
                w.Write((byte)1);
                WriteTable(w);
                w.Write((ushort)2);
                foreach (var point in new[] { Inside, Outside }) { w.Write((byte)0); WritePoint(w, point); w.Write((byte)45); }
            });
            Write("Spawns/Zombies.dat", w =>
            {
                w.Write((byte)10);
                w.Write(6);
                w.Write((byte)1);
                w.Write(5);
                w.Write(new byte[] { 1, 2, 3 });
                w.Write("Zombie");
                w.Write(false);
                w.Write((ushort)100);
                w.Write((byte)15);
                w.Write((byte)0);
                w.Write((ushort)0);
                w.Write(3u);
                w.Write(10f);
                w.Write("");
                w.Write((byte)0);
            });

            Write("Foliage.blob", WriteFoliage);
            for (int x = -2; x < 2; x++)
            {
                for (int y = -2; y < 2; y++)
                {
                    Write($"Landscape/Heightmaps/Tile_{x}_{y}_Source.heightmap", w => w.Write(Encoding.UTF8.GetBytes($"{name} {x} {y}")));
                }
            }

            if (withTerrain) { WriteTerrain(); }

            Directory.CreateDirectory(Path);
            File.WriteAllText(System.IO.Path.Combine(Path, "Level.hierarchy"), CreateHierarchy());
        }

        /// <summary>Terrain where every point is different. Positions are in the world, in meters</summary>
        public static ushort GetHeight(int x, int z) => (ushort)(x / 4 * 7919 + z / 4 * 104729);
        public static byte GetMaterial(float x, float z, int layer) => (byte)((int)x * 31 + (int)z * 7 + layer * 13);
        public static bool IsSolid(float x, float z) => ((int)x * 5 + (int)z * 11) / 2 % 3 != 0;

        // Loops are the same as in LandscapeTile of Unturned: first index is z, second is x
        private void WriteTerrain()
        {
            for (int tileX = -1; tileX < 1; tileX++)
            {
                for (int tileY = -1; tileY < 1; tileY++)
                {
                    int startX = tileX * 1024, startZ = tileY * 1024;
                    Write($"Landscape/Heightmaps/Tile_{tileX}_{tileY}_Source.heightmap", w =>
                    {
                        for (int i = 0; i < 257; i++)
                        {
                            for (int j = 0; j < 257; j++)
                            {
                                ushort height = GetHeight(startX + j * 4, startZ + i * 4);
                                w.Write((byte)(height >> 8));
                                w.Write((byte)height);
                            }
                        }
                    });
                    Write($"Landscape/Splatmaps/Tile_{tileX}_{tileY}_Source.splatmap", w =>
                    {
                        for (int i = 0; i < 256 * 256 * 8; i++) { w.Write(GetMaterial(startX + i / 8 % 256 * 4 + 2, startZ + i / 8 / 256 * 4 + 2, i % 8)); }
                    });
                    Write($"Landscape/Holes/Tile_{tileX}_{tileY}.bin", w =>
                    {
                        w.Write((byte)1);
                        for (int i = 0; i < 256; i++)
                        {
                            for (int j = 0; j < 256; j += 8)
                            {
                                int bits = 0;
                                for (int k = 0; k < 8; k++) { bits |= IsSolid(startX + (j + k) * 4 + 2, startZ + i * 4 + 2) ? 1 << k : 0; }
                                w.Write((byte)bits);
                            }
                        }
                    });
                }
            }
        }

        private string CreateHierarchy()
        {
            const string assembly = ", Assembly-CSharp, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null";
            string tiles = string.Concat(Enumerable.Range(-2, 4).SelectMany(x => Enumerable.Range(-2, 4).Select(y =>
                $"{{ \"Coord\" {{ \"X\" \"{x}\" \"Y\" \"{y}\" }} \"Materials\" [ {{ \"GUID\" \"{Name} {x} {y}\" }} ] }}\n")));

            string Item(string type, (float X, float Y, float Z) p, string extra = "") =>
                $"{{ \"Type\" \"{type}{assembly}\" \"Instance_ID\" \"7\" \"Item\" {{ \"Position\" {{ \"X\" \"{p.X}\" \"Y\" \"{p.Y}\" \"Z\" \"{p.Z}\" }} \"Rotation\" {{ \"X\" \"0\" \"Y\" \"0\" \"Z\" \"0\" \"W\" \"1\" }} {extra} }} }}\n";

            return "\"Available_Instance_ID\" \"9\"\n\"Items\"\n[\n"
                + $"{{ \"Type\" \"SDG.Framework.Landscapes.Landscape{assembly}\" \"Instance_ID\" \"1\" \"Item\" {{ \"Tiles\" [ {tiles} ] }} }}\n"
                + Item("SDG.Unturned.LocationDevkitNode", Inside, $"\"LocationName\" \"{Name} \\\"]}}\\\" town\"")
                + Item("SDG.Unturned.AirdropDevkitNode", Inside)
                + Item("SDG.Framework.Devkit.KillVolume", Outside)
                + "]\n";
        }

        private void WriteFoliage(BinaryWriter w)
        {
            (int X, int Y)[] tiles = { (3, 6), (46, 0) };
            const int tileSize = 4 + 4 + 4 + 65;

            w.Write(2);
            w.Write(tiles.Length);
            for (int i = 0; i < tiles.Length; i++) { w.Write(tiles[i].X); w.Write(tiles[i].Y); w.Write((long)i * tileSize); }
            w.Write(1);
            w.Write(FoliageGuid.ToByteArray());
            foreach (var point in new[] { Inside, Outside })
            {
                w.Write(1);
                w.Write(0);
                w.Write(1);
                float[] matrix = { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, point.X, point.Y, point.Z, 1 };
                foreach (float value in matrix) { w.Write(value); }
                w.Write(true);
            }
        }

        private static void WriteTrees(BinaryWriter w, byte version)
        {
            var points = new[] { Inside, Outside };
            w.Write(version);
            if (version < 7)
            {
                WriteRegions(w, points, (w, p) => { w.Write((ushort)5); WriteGuid(w, TreeGuid); WritePoint(w, p); w.Write(true); });
                return;
            }

            w.Write(points.Length);
            foreach (var point in points)
            {
                WriteGuid(w, TreeGuid);
                WritePoint(w, point);
                if (version >= 8) { WritePoint(w, (4, 50, 6)); WritePoint(w, (1.5f, 1.5f, 1.5f)); }
                w.Write(true);
            }
        }

        private void WriteTable(BinaryWriter w)
        {
            w.Write(new byte[] { 1, 2, 3 });
            w.Write(Name);
            w.Write((ushort)3);
            w.Write((byte)0);
        }

        private static void WriteRegions(BinaryWriter w, (float X, float Y, float Z)[] points, Action<BinaryWriter, (float X, float Y, float Z)> write)
        {
            for (int x = 0; x < 64; x++)
            {
                for (int y = 0; y < 64; y++)
                {
                    var inRegion = points.Where(p => (int)((p.X + 4096) / 128) == x && (int)((p.Z + 4096) / 128) == y).ToList();
                    w.Write((ushort)inRegion.Count);
                    inRegion.ForEach(p => write(w, p));
                }
            }
        }

        private static void WritePoint(BinaryWriter w, (float X, float Y, float Z) p) { w.Write(p.X); w.Write(p.Y); w.Write(p.Z); }

        private static void WriteGuid(BinaryWriter w, Guid guid) { w.Write((ushort)16); w.Write(guid.ToByteArray()); }

        private void Write(string file, Action<BinaryWriter> write)
        {
            string path = System.IO.Path.Combine(Path, file);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            using BinaryWriter writer = new(File.Create(path));
            write(writer);
        }
    }
}
