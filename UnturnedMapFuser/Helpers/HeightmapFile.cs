using System;

namespace UnturnedMapFuser.Helpers
{
    /// <summary>Content of a .heightmap file: rows go north (+z), columns go east (+x). The format is from LandscapeTile in Unturned</summary>
    public static class HeightmapFile
    {
        /// <summary>Neighboring tiles share their edge, so there is one more point than cells</summary>
        public const int Resolution = 257;
        public const int Cells = Resolution - 1;
        /// <summary>Meters between two points</summary>
        public const int CellSize = 1024 / Cells;
        /// <summary>Heights go from -1024 m to 1024 m</summary>
        public const float MetersPerUnit = 2048f / ushort.MaxValue;

        public static ushort[] Decode(byte[] bytes)
        {
            ushort[] heights = new ushort[Resolution * Resolution];
            for (int i = 0; i < heights.Length; i++)
            {
                heights[i] = (ushort)(bytes[i * 2] << 8 | bytes[i * 2 + 1]);
            }
            return heights;
        }

        public static byte[] Encode(ushort[] heights)
        {
            byte[] bytes = new byte[heights.Length * 2];
            for (int i = 0; i < heights.Length; i++)
            {
                bytes[i * 2] = (byte)(heights[i] >> 8);
                bytes[i * 2 + 1] = (byte)heights[i];
            }
            return bytes;
        }

        public static ushort Clamp(double height) => (ushort)Math.Clamp(Math.Round(height), 0, ushort.MaxValue);

        public static byte[] Raise(byte[] bytes, float meters)
        {
            ushort[] heights = Decode(bytes);
            for (int i = 0; i < heights.Length; i++)
            {
                heights[i] = Clamp(heights[i] + meters / MetersPerUnit);
            }
            return Encode(heights);
        }
    }
}
