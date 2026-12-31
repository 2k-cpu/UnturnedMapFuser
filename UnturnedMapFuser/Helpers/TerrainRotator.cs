using System;
using System.IO;
using UnturnedMapFuser.Models.Enums;

namespace UnturnedMapFuser.Helpers
{
    /// <summary>Turns the content of landscape tile files. The formats are from LandscapeTile in Unturned</summary>
    public static class TerrainRotator
    {
        // Neighboring tiles share their edge, so there is one more point than cells
        private const int HeightmapResolution = 257;
        private const int HeightSize = sizeof(ushort);
        private const int SplatmapResolution = 256;
        private const int SplatmapLayers = 8;
        private const int HolesResolution = 256;
        private const int HolesHeaderSize = 1;

        /// <summary>Unturned only reads heights and materials from files with _Source in the name</summary>
        public static bool IsUsed(string fileName, ETileType tileType) => tileType == ETileType.Hole || fileName.Contains("_Source.");

        public static byte[] Rotate(byte[] source, ETileType tileType, MapRotation rotation)
        {
            return tileType switch
            {
                ETileType.Heightmap => RotateCells(source, HeightmapResolution, HeightSize, rotation),
                ETileType.Splatmap => RotateCells(source, SplatmapResolution, SplatmapLayers, rotation),
                ETileType.Hole => RotateHoles(source, rotation),
                _ => throw new NotSupportedException($"{tileType} tiles are not supported")
            };
        }

        /// <summary>Size of the file in bytes</summary>
        public static int GetFileSize(ETileType tileType)
        {
            return tileType switch
            {
                ETileType.Heightmap => HeightmapResolution * HeightmapResolution * HeightSize,
                ETileType.Splatmap => SplatmapResolution * SplatmapResolution * SplatmapLayers,
                ETileType.Hole => HolesHeaderSize + HolesResolution * HolesResolution / 8,
                _ => throw new NotSupportedException($"{tileType} tiles are not supported")
            };
        }

        private static byte[] RotateCells(byte[] source, int resolution, int cellSize, MapRotation rotation)
        {
            byte[] target = new byte[resolution * resolution * cellSize];
            rotation.RotateGrid(resolution, (from, to) => Buffer.BlockCopy(source, from * cellSize, target, to * cellSize, cellSize));
            return target;
        }

        // One bit for each cell, starting from the lowest one
        private static byte[] RotateHoles(byte[] source, MapRotation rotation)
        {
            byte[] target = new byte[HolesHeaderSize + HolesResolution * HolesResolution / 8];
            target[0] = source[0];
            rotation.RotateGrid(HolesResolution, (from, to) =>
            {
                int bit = source[HolesHeaderSize + from / 8] >> (from % 8) & 1;
                target[HolesHeaderSize + to / 8] |= (byte)(bit << (to % 8));
            });
            return target;
        }
    }
}
