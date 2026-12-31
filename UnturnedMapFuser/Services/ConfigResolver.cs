using Serilog;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnturnedMapFuser.Helpers;
using UnturnedMapFuser.Models;
using UnturnedMapFuser.Models.Configs;
using UnturnedMapFuser.Models.Enums;
using UnturnedMapFuser.Unturned;

namespace UnturnedMapFuser.Services
{
    /// <summary>Fills in optional settings and finds mistakes before anything is written</summary>
    public static class ConfigResolver
    {
        /// <summary>How far a map can be raised or lowered, in meters</summary>
        public const int MaxHeight = 500;

        /// <summary>The terrain of a map can change at most this far from its edge, in meters</summary>
        public const int MaxBlendDistance = 256;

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

                if (!map.Copies(EMapContent.Terrain))
                {
                    // Nothing to check
                }
                else if (LevelConfig.HasOnlyOldTerrain(map.Path))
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

                if (!(Math.Abs(map.Height) <= MaxHeight))
                {
                    errors.Add($"[{map.Name}]: Height has to be between -{MaxHeight} and {MaxHeight}");
                }

                map.Size ??= LevelFile.ReadSize(map.Path);
                if (map.Size == null)
                {
                    errors.Add($"[{map.Name}]: Could not read the size from Level.dat, set Size in the config");
                }
            }

            if (config.OutputMap.BlendDistance is < 0 or > MaxBlendDistance)
            {
                errors.Add($"BlendDistance has to be between 0 and {MaxBlendDistance}");
            }

            if (!string.IsNullOrWhiteSpace(config.OutputMap.LightingFrom))
            {
                CopyMapConfig lightingMap = config.Maps.FirstOrDefault(config.OutputMap.IsLightingFrom);
                if (lightingMap == null)
                {
                    errors.Add($"LightingFrom is {config.OutputMap.LightingFrom}, but there is no such map in the config");
                }
                else if (!File.Exists(Path.Combine(lightingMap.Path ?? "", LightingFile.FileName)))
                {
                    errors.Add($"[{lightingMap.Name}]: The map has no {LightingFile.FileName}, so the lighting can't be from it");
                }
            }

            if (errors.Count > 0)
            {
                return errors;
            }

            foreach (CopyMapConfig map in config.Maps.Where(x => GetTiles(x).Count == 0))
            {
                errors.Add($"[{map.Name}]: All tiles of the map are left out");
            }

            if (errors.Count > 0)
            {
                return errors;
            }

            int neededTiles = config.Maps.SelectMany(GetTiles).Max(x => Math.Max(x.X, x.Y)) + 1;
            config.OutputMap.Size ??= LevelFile.ReadSize(config.OutputMap.Path) ?? GetSmallestSize(neededTiles);
            EMapSize outputSize = config.OutputMap.Size.Value;
            int outputTiles = TilesHelper.GetTilesCount(outputSize);

            foreach (CopyMapConfig map in config.Maps)
            {
                if (GetTiles(map).Any(x => x.X < 0 || x.Y < 0 || x.X >= outputTiles || x.Y >= outputTiles))
                {
                    int tiles = TilesHelper.GetTilesCount(map.Size.Value);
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
                foreach ((int x, int y) in GetTiles(map).Where(t => t.X >= 0 && t.Y >= 0 && t.X < size && t.Y < size))
                {
                    CopyMapConfig previous = owners[x, y] == 0 ? null : config.Maps[owners[x, y] - 1];
                    bool hasTerrain = map.Copies(EMapContent.Terrain);

                    // Without its terrain, a map only adds to the one that is already there
                    if (previous != null && hasTerrain && previous.Copies(EMapContent.Terrain) && !overlaps.Contains((previous.Name, map.Name)))
                    {
                        overlaps.Add((previous.Name, map.Name));
                    }

                    if (previous == null || hasTerrain)
                    {
                        owners[x, y] = i + 1;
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

        /// <summary>Tiles of the output map that a map is copied to, counted from the bottom left corner like StartCoordinate</summary>
        private static List<(int X, int Y)> GetTiles(CopyMapConfig map)
        {
            EMapSize size = map.Size.Value;
            int count = TilesHelper.GetTilesCount(size);
            MapRotation rotation = new(map.Rotation);
            List<(int X, int Y)> tiles = new();

            for (int x = 0; x < count; x++)
            {
                for (int y = 0; y < count; y++)
                {
                    if (map.BypassTiles?.Contains(new Coordinate() { X = x, Y = y }) ?? false)
                    {
                        continue;
                    }

                    (int rotatedX, int rotatedY) = rotation.RotateTile(TilesHelper.IndexToTile(x, size), TilesHelper.IndexToTile(y, size));
                    tiles.Add((TilesHelper.TileToIndex(rotatedX, size) + map.StartCoordinate.X, TilesHelper.TileToIndex(rotatedY, size) + map.StartCoordinate.Y));
                }
            }

            return tiles;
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
