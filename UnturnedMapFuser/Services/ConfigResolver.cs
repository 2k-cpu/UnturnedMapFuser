using Serilog;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnturnedMapFuser.Helpers;
using UnturnedMapFuser.Models.Configs;
using UnturnedMapFuser.Models.Enums;
using UnturnedMapFuser.Unturned;

namespace UnturnedMapFuser.Services
{
    /// <summary>Fills in optional settings and finds mistakes before anything is written</summary>
    public static class ConfigResolver
    {
        /// <summary>Returns a list of errors. The config is ready to use only when it's empty</summary>
        public static List<string> Resolve(Config config)
        {
            List<string> errors = new();

            if (config?.Maps == null || config.Maps.Count == 0)
            {
                errors.Add("There are no maps in the config");
                return errors;
            }

            if (string.IsNullOrWhiteSpace(config.OutputMap?.Path))
            {
                errors.Add("OutputMap.Path is missing");
                return errors;
            }

            for (int i = 0; i < config.Maps.Count; i++)
            {
                CopyMapConfig map = config.Maps[i];

                if (string.IsNullOrWhiteSpace(map.Path))
                {
                    errors.Add($"Path of map {i + 1} is missing");
                    continue;
                }

                if (string.IsNullOrWhiteSpace(map.Name))
                {
                    map.Name = Path.GetFileName(Path.TrimEndingDirectorySeparator(map.Path));
                }

                if (!Directory.Exists(map.Path))
                {
                    errors.Add($"[{map.Name}]: Directory {map.Path} does not exist");
                    continue;
                }

                if (LevelConfig.HasOnlyOldTerrain(map.Path))
                {
                    errors.Add($"[{map.Name}]: The terrain is saved in an old format. Open the map in the Unturned editor, save it and try again");
                }
                else if (!Directory.Exists(Path.Combine(map.Path, "Landscape", "Heightmaps")))
                {
                    Log.Warning($"[{map.Name}]: The map has no terrain");
                }

                if (IsSameOrInside(config.OutputMap.Path, map.Path) || IsSameOrInside(map.Path, config.OutputMap.Path))
                {
                    errors.Add($"[{map.Name}]: The output map has to be in a different directory than the maps you merge");
                }

                if (map.StartCoordinate == null)
                {
                    errors.Add($"[{map.Name}]: StartCoordinate is missing");
                }

                if (!MapRotation.IsValid(map.Rotation))
                {
                    errors.Add($"[{map.Name}]: Rotation has to be 0, 90, 180 or 270");
                }

                map.Size ??= LevelFile.ReadSize(map.Path);
                if (map.Size == null)
                {
                    errors.Add($"[{map.Name}]: Could not read the size from Level.dat, set Size in the config");
                }
            }

            if (errors.Count > 0)
            {
                return errors;
            }

            int neededTiles = config.Maps.Max(x => Math.Max(x.StartCoordinate.X, x.StartCoordinate.Y) + TilesHelper.GetTilesCount(x.Size.Value));
            config.OutputMap.Size ??= LevelFile.ReadSize(config.OutputMap.Path) ?? GetSmallestSize(neededTiles);
            EMapSize outputSize = config.OutputMap.Size.Value;
            int outputTiles = TilesHelper.GetTilesCount(outputSize);

            foreach (CopyMapConfig map in config.Maps)
            {
                int tiles = TilesHelper.GetTilesCount(map.Size.Value);
                if (map.StartCoordinate.X < 0 || map.StartCoordinate.Y < 0
                    || map.StartCoordinate.X + tiles > outputTiles || map.StartCoordinate.Y + tiles > outputTiles)
                {
                    Log.Warning($"[{map.Name}]: {tiles}x{tiles} tiles at {map.StartCoordinate} do not fit in the {outputSize} output map ({outputTiles}x{outputTiles} tiles), the rest is outside of the border");
                }

                int shiftX = GetShift(map.StartCoordinate.X, map.Size.Value, outputSize);
                int shiftY = GetShift(map.StartCoordinate.Y, map.Size.Value, outputSize);

                if ((map.ShiftX ?? shiftX) != shiftX || (map.ShiftY ?? shiftY) != shiftY)
                {
                    Log.Warning($"[{map.Name}]: Shift [{map.ShiftX ?? shiftX}, {map.ShiftY ?? shiftY}] in the config does not match the terrain, which moves by [{shiftX}, {shiftY}]. " +
                        "Remove ShiftX and ShiftY from the config unless this is on purpose");
                }

                map.ShiftX ??= shiftX;
                map.ShiftY ??= shiftY;
            }

            return errors;
        }

        /// <summary>Draws where the maps are in the output map and returns pairs of maps that overlap</summary>
        public static string DrawLayout(Config config, out List<(string, string)> overlaps)
        {
            overlaps = new();
            int size = TilesHelper.GetTilesCount(config.OutputMap.Size.Value);
            int[,] owners = new int[size, size];

            for (int i = 0; i < config.Maps.Count; i++)
            {
                CopyMapConfig map = config.Maps[i];
                int tiles = TilesHelper.GetTilesCount(map.Size.Value);
                MapRotation rotation = new(map.Rotation);

                for (int x = 0; x < tiles; x++)
                {
                    for (int y = 0; y < tiles; y++)
                    {
                        (int rotatedX, int rotatedY) = rotation.RotateTile(TilesHelper.IndexToTile(x, map.Size.Value), TilesHelper.IndexToTile(y, map.Size.Value));
                        int targetX = TilesHelper.TileToIndex(rotatedX, map.Size.Value) + map.StartCoordinate.X;
                        int targetY = TilesHelper.TileToIndex(rotatedY, map.Size.Value) + map.StartCoordinate.Y;
                        bool isBypassed = map.BypassTiles?.Any(t => t.X == x && t.Y == y) ?? false;

                        if (isBypassed || targetX < 0 || targetY < 0 || targetX >= size || targetY >= size)
                        {
                            continue;
                        }

                        if (owners[targetX, targetY] != 0)
                        {
                            (string, string) pair = (config.Maps[owners[targetX, targetY] - 1].Name, map.Name);
                            if (!overlaps.Contains(pair))
                            {
                                overlaps.Add(pair);
                            }
                        }

                        owners[targetX, targetY] = i + 1;
                    }
                }
            }

            StringBuilder builder = new();
            for (int y = size - 1; y >= 0; y--)
            {
                builder.Append($"  {y} |");
                for (int x = 0; x < size; x++)
                {
                    builder.Append(owners[x, y] == 0 ? " ." : $" {GetSymbol(owners[x, y] - 1)}");
                }
                builder.AppendLine();
            }
            builder.AppendLine("    +" + new string('-', size * 2));
            builder.AppendLine("      " + string.Join(' ', Enumerable.Range(0, size)));
            for (int i = 0; i < config.Maps.Count; i++)
            {
                builder.AppendLine($"  {GetSymbol(i)} = {config.Maps[i].Name} ({config.Maps[i].Size}{(config.Maps[i].Rotation == 0 ? "" : $", turned {config.Maps[i].Rotation} degrees")})");
            }

            return builder.ToString();
        }

        private static char GetSymbol(int index) => index < 26 ? (char)('A' + index) : '#';

        private static int GetShift(int start, EMapSize size, EMapSize outputSize)
        {
            // Bottom left tile of the map before and after merging
            return (TilesHelper.IndexToTile(start, outputSize) - TilesHelper.IndexToTile(0, size)) * 1024;
        }

        private static EMapSize GetSmallestSize(int tiles)
        {
            return tiles <= 2 ? EMapSize.Medium : tiles <= 4 ? EMapSize.Large : EMapSize.Insane;
        }

        private static bool IsSameOrInside(string path, string directory)
        {
            string relative = Path.GetRelativePath(directory, path);
            return relative == "." || !Path.IsPathRooted(relative) && relative.Split(Path.DirectorySeparatorChar)[0] != "..";
        }
    }
}
