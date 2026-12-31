using System.IO;
using System.Linq;
using UnturnedMapMergeTool.Helpers;
using UnturnedMapMergeTool.Models;
using UnturnedMapMergeTool.Models.Enums;

namespace UnturnedMapMergeTool.Services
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

            if (!config.WithBorders && TilesHelper.IsBorder(tileX, tileY, config.Size))
            {
                return false;
            }

            Coordinate originalCoordinate = new()
            {
                X = TilesHelper.TileToIndex(tileX, config.Size),
                Y = TilesHelper.TileToIndex(tileY, config.Size)
            };

            if (config.BypassTiles != null && config.BypassTiles.Contains(originalCoordinate))
            {
                return false;
            }

            targetTileX = TilesHelper.IndexToTile(originalCoordinate.X + StartCoordinate.X, outputMap.Config.Size);
            targetTileY = TilesHelper.IndexToTile(originalCoordinate.Y + StartCoordinate.Y, outputMap.Config.Size);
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

            foreach (string fileNamePath in Directory.EnumerateFiles(directoryPath))
            {
                string fileName = Path.GetFileName(fileNamePath);
                TileFileInfo fileInfo = TileFileInfo.FromFileName(fileName, tileType);

                if (!TryGetTargetTile(fileInfo.OriginalTileX, fileInfo.OriginalTileY, out int targetTileX, out int targetTileY))
                {
                    LogTile(tileType, $"Skipping border or bypassed tile {fileName}");
                    continue;
                }

                string targetFileName = string.Format(fileInfo.FileNameFormat, targetTileX, targetTileY);
                string targetFileNamePath = Path.Combine(outputDirectoryPath, targetFileName);

                bool flag = File.Exists(targetFileNamePath);
                File.Copy(fileNamePath, targetFileNamePath, true);
                if (flag)
                {
                    LogTile(tileType, $"Overrided {targetFileName} with {fileName}");
                }
                else
                {
                    LogTile(tileType, $"Copied {fileName} to {targetFileName}");
                }
            }
        }
    }
}
