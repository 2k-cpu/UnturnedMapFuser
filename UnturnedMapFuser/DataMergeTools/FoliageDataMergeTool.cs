using Serilog;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnturnedMapFuser.Abstractions;
using UnturnedMapFuser.Helpers;
using UnturnedMapFuser.Services;

namespace UnturnedMapFuser.DataMergeTools
{
    /// <summary>
    /// Foliage.blob has the baked grass, flowers and pebbles split into 32 m tiles.
    /// It can be hundreds of megabytes, so tiles are copied one by one instead of being loaded into memory.
    /// </summary>
    public class FoliageDataMergeTool : DataMergeToolBase
    {
        private const string FileName = "Foliage.blob";
        private const int NewestVersion = 2;
        private const int TileSize = 32;
        private const int LandscapeTileSize = 1024;
        private const int FoliageTilesPerLandscapeTile = LandscapeTileSize / TileSize;

        // Matrix of 16 floats and a "clear when baked" boolean. The position is in the last column of the matrix
        private const int InstanceSize = 16 * sizeof(float) + 1;
        private const int MatrixColumns = 4;
        private const int MatrixColumnSize = 4 * sizeof(float);
        private const int PositionOffset = 3 * MatrixColumnSize;
        private const int ZOffset = 2 * sizeof(float);

        private readonly List<CopyMap> copyMaps = new();

        public override void ReadData(CopyMap copyMap)
        {
            string fileNamePath = Path.Combine(copyMap.Config.Path, FileName);
            if (File.Exists(fileNamePath))
            {
                using BinaryReader reader = new(File.OpenRead(fileNamePath));
                int version = reader.ReadInt32();
                if (version > NewestVersion)
                {
                    throw new NotSupportedException($"{fileNamePath} has version {version}, but this tool supports up to {NewestVersion}. " +
                        "The map was saved by a newer version of Unturned and the tool needs an update");
                }

                copyMaps.Add(copyMap);
            }
            else if (Directory.Exists(Path.Combine(copyMap.Config.Path, "Foliage")))
            {
                Log.Warning($"[{copyMap.Config.Name}]: Foliage is saved in the old format. Open and save the map in the Unturned editor, then merge again to include it");
            }
        }

        public override void CombineAndSaveData(OutputMap outputMap)
        {
            if (copyMaps.Count == 0)
            {
                return;
            }

            string savePath = outputMap.CombinePath(FileName);
            string tilesPath = savePath + ".tmp";
            Dictionary<Guid, int> assets = new();
            List<(int X, int Y, long Offset)> tiles = new();

            // The header has the offsets of tiles, so it can only be written after them
            using (FileStream tilesStream = new(tilesPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.DeleteOnClose))
            {
                BinaryWriter tilesWriter = new(tilesStream);
                foreach (CopyMap copyMap in copyMaps)
                {
                    CopyTiles(copyMap, outputMap, tilesWriter, assets, tiles);
                }
                tilesWriter.Flush();

                using BinaryWriter writer = new(File.Create(savePath));
                writer.Write(NewestVersion);
                writer.Write(tiles.Count);
                foreach ((int x, int y, long offset) in tiles)
                {
                    writer.Write(x);
                    writer.Write(y);
                    writer.Write(offset);
                }

                writer.Write(assets.Count);
                foreach (Guid guid in assets.OrderBy(x => x.Value).Select(x => x.Key))
                {
                    writer.Write(guid.ToByteArray());
                }

                writer.Flush();
                tilesStream.Position = 0;
                tilesStream.CopyTo(writer.BaseStream);
            }

            outputMap.FoliageTiles.AddRange(tiles.Select(x => (x.X, x.Y)));

            Log.Information($"Combined and saved {tiles.Count} foliage tiles with {assets.Count} kinds of foliage");
        }

        private static void CopyTiles(CopyMap copyMap, OutputMap outputMap, BinaryWriter writer, Dictionary<Guid, int> assets, List<(int X, int Y, long Offset)> tiles)
        {
            using BinaryReader reader = new(new BufferedStream(File.OpenRead(Path.Combine(copyMap.Config.Path, FileName)), 1 << 16));

            int version = reader.ReadInt32();
            var sourceTiles = new (int X, int Y, long Offset)[reader.ReadInt32()];
            for (int i = 0; i < sourceTiles.Length; i++)
            {
                sourceTiles[i] = (reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt64());
            }

            Guid[] sourceAssets = Array.Empty<Guid>();
            if (version >= 2)
            {
                sourceAssets = new Guid[reader.ReadInt32()];
                for (int i = 0; i < sourceAssets.Length; i++)
                {
                    sourceAssets[i] = new Guid(reader.ReadBytes(16));
                }
            }

            long tilesStart = reader.BaseStream.Position;

            foreach ((int x, int y, long offset) in sourceTiles)
            {
                int landscapeX = (int)Math.Floor((double)x / FoliageTilesPerLandscapeTile);
                int landscapeY = (int)Math.Floor((double)y / FoliageTilesPerLandscapeTile);

                // When maps overlap, only the map that owns the landscape tile keeps its foliage
                if (!copyMap.TryGetTargetTile(landscapeX, landscapeY, out int targetX, out int targetY)
                    || outputMap.LandscapeOwners.GetValueOrDefault((targetX, targetY)) != copyMap)
                {
                    continue;
                }

                // The map is turned around 0, 0 and then moved
                (int rotatedX, int rotatedY) = copyMap.Rotation.RotateTile(x, y);
                (int rotatedLandscapeX, int rotatedLandscapeY) = copyMap.Rotation.RotateTile(landscapeX, landscapeY);
                int tileX = rotatedX + (targetX - rotatedLandscapeX) * FoliageTilesPerLandscapeTile;
                int tileY = rotatedY + (targetY - rotatedLandscapeY) * FoliageTilesPerLandscapeTile;
                float shiftX = (targetX - rotatedLandscapeX) * LandscapeTileSize;
                float shiftZ = (targetY - rotatedLandscapeY) * LandscapeTileSize;

                tiles.Add((tileX, tileY, writer.BaseStream.Position));
                reader.BaseStream.Position = tilesStart + offset;

                int listsCount = reader.ReadInt32();
                writer.Write(listsCount);
                for (int i = 0; i < listsCount; i++)
                {
                    Guid guid = Guid.Empty;
                    if (version >= 2)
                    {
                        int sourceIndex = reader.ReadInt32();
                        if (sourceIndex >= 0 && sourceIndex < sourceAssets.Length)
                        {
                            guid = sourceAssets[sourceIndex];
                        }
                    }
                    else
                    {
                        guid = new Guid(reader.ReadBytes(16));
                    }

                    if (!assets.TryGetValue(guid, out int assetIndex))
                    {
                        assetIndex = assets.Count;
                        assets.Add(guid, assetIndex);
                    }
                    writer.Write(assetIndex);

                    int instancesCount = reader.ReadInt32();
                    writer.Write(instancesCount);

                    byte[] instances = new byte[checked(instancesCount * InstanceSize)];
                    reader.BaseStream.ReadExactly(instances);
                    for (int start = 0; start < instances.Length; start += InstanceSize)
                    {
                        TransformInstance(instances.AsSpan(start, InstanceSize), copyMap, shiftX, shiftZ);
                    }
                    writer.Write(instances);
                }
            }
        }

        private static void TransformInstance(Span<byte> instance, CopyMap copyMap, float shiftX, float shiftZ)
        {
            MapRotation rotation = copyMap.Rotation;
            // The first columns are the directions of the axes and the last one is the position
            for (int column = rotation.IsNone ? MatrixColumns - 1 : 0; column < MatrixColumns; column++)
            {
                Span<byte> x = instance.Slice(column * MatrixColumnSize, sizeof(float));
                Span<byte> z = instance.Slice(column * MatrixColumnSize + ZOffset, sizeof(float));
                (float rotatedX, float rotatedZ) = rotation.RotatePoint(BitConverter.ToSingle(x), BitConverter.ToSingle(z));
                bool isPosition = column * MatrixColumnSize == PositionOffset;
                if (isPosition)
                {
                    Span<byte> y = instance.Slice(PositionOffset + sizeof(float), sizeof(float));
                    float change = copyMap.Config.Height + copyMap.GetGroundChange(rotatedX + shiftX, rotatedZ + shiftZ);
                    BitConverter.TryWriteBytes(y, BitConverter.ToSingle(y) + change);
                }
                BitConverter.TryWriteBytes(x, isPosition ? rotatedX + shiftX : rotatedX);
                BitConverter.TryWriteBytes(z, isPosition ? rotatedZ + shiftZ : rotatedZ);
            }
        }
    }
}
