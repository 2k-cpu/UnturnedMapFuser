using System.IO;
using System.Linq;
using UnturnedMapFuser.Helpers;
using UnturnedMapFuser.Models;
using UnturnedMapFuser.Models.Enums;

namespace UnturnedMapFuser.Services
{
    public partial class CopyMap
    {
        public void CopyAllTiles()
        {
            CopyTilesFromDirectory("Landscape/Heightmaps", ETileType.Heightmap);
            CopyTilesFromDirectory("Landscape/Splatmaps", ETileType.Splatmap);
            CopyTilesFromDirectory("Landscape/Holes", ETileType.Hole);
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

            targetTileX = TilesHelper.IndexToTile(originalCoordinate.X + StartCoordinate.X, outputMap.Size);
            targetTileY = TilesHelper.IndexToTile(originalCoordinate.Y + StartCoordinate.Y, outputMap.Size);
            return true;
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

                File.Copy(fileNamePath, targetFileNamePath, true);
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
