using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnturnedMapFuser.Helpers;
using UnturnedMapFuser.Models.Configs;
using UnturnedMapFuser.Models.Enums;
using UnturnedMapFuser.Unturned;

namespace UnturnedMapFuser.Services
{
    /// <summary>Calculates how much to raise a map, so it lines up with the other ones</summary>
    public static class HeightMatcher
    {
        /// <summary>Returns the new height of the map, or null if no other map touches it</summary>
        /// <param name="config">Config prepared by <see cref="ConfigResolver"/></param>
        public static float? MatchGround(Config config, CopyMapConfig map)
        {
            OutputMap outputMap = new(config.OutputMap);
            Dictionary<(int X, int Y), string> tiles = new CopyMap(map, outputMap).FindHeightmaps();
            Dictionary<(int X, int Y), (CopyMap Map, string Path)> others = new();
            foreach (CopyMap other in config.Maps.Where(x => x != map).Select(x => new CopyMap(x, outputMap)))
            {
                foreach (((int, int) tile, string path) in other.FindHeightmaps())
                {
                    others[tile] = (other, path);
                }
            }

            CopyMap copyMap = new(map, outputMap);
            const int last = HeightmapFile.Cells;
            List<int> differences = new();
            foreach (((int x, int y), string path) in tiles)
            {
                ushort[] heights = null;
                foreach ((int stepX, int stepY) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    (int, int) neighbor = (x + stepX, y + stepY);
                    if (tiles.ContainsKey(neighbor) || !others.TryGetValue(neighbor, out var other))
                    {
                        continue;
                    }

                    heights ??= HeightmapFile.Decode(copyMap.ReadTile(path, ETileType.Heightmap));
                    ushort[] otherHeights = HeightmapFile.Decode(other.Map.ReadTile(other.Path, ETileType.Heightmap));
                    for (int i = 0; i <= last; i++)
                    {
                        (int column, int row) = stepX != 0 ? (stepX > 0 ? last : 0, i) : (i, stepY > 0 ? last : 0);
                        (int otherColumn, int otherRow) = stepX != 0 ? (last - column, i) : (i, last - row);
                        differences.Add(otherHeights[otherRow * HeightmapFile.Resolution + otherColumn] - heights[row * HeightmapFile.Resolution + column]);
                    }
                }
            }

            if (differences.Count == 0)
            {
                return null;
            }

            // The middle one, so a few mountains or holes on the edge don't matter
            differences.Sort();
            return Round(map.Height + differences[differences.Count / 2] * HeightmapFile.MetersPerUnit);
        }

        /// <summary>Returns the new height of the map, or null if this map or all the other ones have no sea</summary>
        public static float? MatchWater(Config config, CopyMapConfig map)
        {
            float? sea = GetSeaLevel(map.Path);
            // The sea of the map with the lighting is the one that Unturned uses for the whole merged map
            float? target = config.Maps.Where(x => x != map).OrderByDescending(x => config.OutputMap.IsLightingFrom(x))
                .Select(x => GetSeaLevel(x.Path) + x.Height).FirstOrDefault(x => x != null);
            return sea == null || target == null ? null : Round(target.Value - sea.Value);
        }

        private static float Round(float height) => MathF.Round(Math.Clamp(height, -ConfigResolver.MaxHeight, ConfigResolver.MaxHeight), 1);

        /// <summary>Height of the sea in meters, or null if the map has none</summary>
        public static float? GetSeaLevel(string mapPath)
        {
            if (LevelConfig.UsesLegacyWater(mapPath))
            {
                return LightingFile.ReadSeaLevel(mapPath);
            }

            string path = Path.Combine(mapPath, "Level.hierarchy");
            if (!File.Exists(path))
            {
                return null;
            }

            foreach (KeyValueTable item in KeyValueTable.FromFile(path).GetList("Items").OfType<KeyValueTable>().Select(x => x.GetTable("Item")))
            {
                if (string.Equals(item?.GetString("Is_Sea_Level"), "true", StringComparison.OrdinalIgnoreCase)
                    && TryReadY(item, "Position", out float center) && TryReadY(item, "Scale", out float size))
                {
                    return center + size / 2;
                }
            }
            return null;
        }

        private static bool TryReadY(KeyValueTable item, string key, out float value)
        {
            value = 0;
            return float.TryParse(item.GetTable(key)?.GetString("Y"), NumberStyles.Any, CultureInfo.InvariantCulture, out value);
        }
    }
}
