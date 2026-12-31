using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnturnedMapFuser.Helpers;
using UnturnedMapFuser.Models;
using UnturnedMapFuser.Models.Enums;

namespace UnturnedMapFuser.Services
{
    public partial class CopyMap
    {
        private static readonly (string Directory, ETileType Type)[] TileDirectories =
        {
            ("Landscape/Heightmaps", ETileType.Heightmap),
            ("Landscape/Splatmaps", ETileType.Splatmap),
            ("Landscape/Holes", ETileType.Hole)
        };

        public void CopyAllTiles()
        {
            if (!config.Copies(EMapContent.Terrain))
            {
                return;
            }

            foreach ((string directory, ETileType tileType) in TileDirectories)
            {
                CopyTilesFromDirectory(directory, tileType);
            }
        }

        /// <summary>Returns false if the tile should not be copied to the output map</summary>
        public bool TryGetTargetTile(int tileX, int tileY, out int targetTileX, out int targetTileY)
        {
            targetTileX = 0;
            targetTileY = 0;

            if (!config.WithBorders && TilesHelper.IsBorder(tileX, tileY, config.Size.Value))
            {
                return false;
            }

            Coordinate originalCoordinate = new()
            {
                X = TilesHelper.TileToIndex(tileX, config.Size.Value),
                Y = TilesHelper.TileToIndex(tileY, config.Size.Value)
            };

            if (config.BypassTiles != null && config.BypassTiles.Contains(originalCoordinate))
            {
                return false;
            }

            // The map is turned around its center, so it still takes the same tiles
            (int rotatedX, int rotatedY) = Rotation.RotateTile(tileX, tileY);
            targetTileX = TilesHelper.IndexToTile(TilesHelper.TileToIndex(rotatedX, config.Size.Value) + StartCoordinate.X, outputMap.Size);
            targetTileY = TilesHelper.IndexToTile(TilesHelper.TileToIndex(rotatedY, config.Size.Value) + StartCoordinate.Y, outputMap.Size);
            return true;
        }

        private bool IsRaised(ETileType tileType) => config.Height != 0 && tileType == ETileType.Heightmap;

        /// <summary>Content of a terrain file, turned and raised</summary>
        public byte[] ReadTile(string path, ETileType tileType)
        {
            byte[] bytes = File.ReadAllBytes(path);
            if (bytes.Length < TerrainRotator.GetFileSize(tileType))
            {
                throw new InvalidDataException($"{path} is damaged or in an unknown format. Open and save the map in the Unturned editor, then try again");
            }

            bytes = Rotation.IsNone ? bytes : TerrainRotator.Rotate(bytes, tileType, Rotation);
            return IsRaised(tileType) ? HeightmapFile.Raise(bytes, config.Height) : bytes;
        }

        /// <summary>Paths of the heightmaps that are copied, by their tile in the output map</summary>
        public Dictionary<(int X, int Y), string> FindHeightmaps()
        {
            Dictionary<(int X, int Y), string> tiles = new();
            string directoryPath = Path.Combine(config.Path, TileDirectories[0].Directory);
            if (config.Copies(EMapContent.Terrain) && Directory.Exists(directoryPath))
            {
                foreach (string path in Directory.EnumerateFiles(directoryPath).Where(x => TerrainRotator.IsUsed(Path.GetFileName(x), ETileType.Heightmap)))
                {
                    TileFileInfo tile = TileFileInfo.FromFileName(Path.GetFileName(path), ETileType.Heightmap);
                    if (TryGetTargetTile(tile.OriginalTileX, tile.OriginalTileY, out int targetX, out int targetY))
                    {
                        tiles[(targetX, targetY)] = path;
                    }
                }
            }
            return tiles;
        }

        /// <summary>Finds terrain files that can't be turned, raised or smoothed before anything is written</summary>
        public void CheckTiles()
        {
            if (!config.Copies(EMapContent.Terrain))
            {
                return;
            }

            foreach ((string directory, ETileType tileType) in TileDirectories)
            {
                string directoryPath = Path.Combine(config.Path, directory);
                bool isChanged = !Rotation.IsNone || IsRaised(tileType) || outputMap.Config.BlendDistance > 0 && tileType == ETileType.Heightmap;
                if (!isChanged || !Directory.Exists(directoryPath))
                {
                    continue;
                }

                foreach (FileInfo file in new DirectoryInfo(directoryPath).EnumerateFiles())
                {
                    TileFileInfo tile = TileFileInfo.FromFileName(file.Name, tileType);
                    if (TryGetTargetTile(tile.OriginalTileX, tile.OriginalTileY, out _, out _)
                        && TerrainRotator.IsUsed(file.Name, tileType) && file.Length < TerrainRotator.GetFileSize(tileType))
                    {
                        throw new InvalidDataException($"{file.FullName} is damaged or in an unknown format, so the map can't be turned, raised or smoothed. Open and save the map in the Unturned editor, then try again");
                    }
                }
            }
        }

        private void CopyTilesFromDirectory(string directory, ETileType tileType)
        {
            string directoryPath = Path.Combine(config.Path, directory);

            if (!Directory.Exists(directoryPath))
            {
                LogTile(tileType, $"No {tileType} tiles on this map");
                return;
            }

            string outputDirectoryPath = outputMap.CombinePath(directory);

            int copiedCount = 0;
            foreach (string fileNamePath in Directory.EnumerateFiles(directoryPath))
            {
                string fileName = Path.GetFileName(fileNamePath);
                TileFileInfo fileInfo = TileFileInfo.FromFileName(fileName, tileType);

                if (!TryGetTargetTile(fileInfo.OriginalTileX, fileInfo.OriginalTileY, out int targetTileX, out int targetTileY))
                {
                    continue;
                }

                string targetFileName = string.Format(fileInfo.FileNameFormat, targetTileX, targetTileY);
                string targetFileNamePath = Path.Combine(outputDirectoryPath, targetFileName);

                if (Rotation.IsNone && !IsRaised(tileType))
                {
                    File.Copy(fileNamePath, targetFileNamePath, true);
                }
                else if (TerrainRotator.IsUsed(fileName, tileType))
                {
                    File.WriteAllBytes(targetFileNamePath, ReadTile(fileNamePath, tileType));
                }
                copiedCount++;

                if (tileType == ETileType.Heightmap)
                {
                    outputMap.LandscapeOwners[(targetTileX, targetTileY)] = this;
                }
            }

            LogTile(tileType, $"Copied {copiedCount} tiles");
        }
    }
}
