using System;
using System.IO;

namespace UnturnedMapFuser.Unturned
{
    /// <summary>
    /// Environment/Lighting.dat. It has the colors, the weather, and the sea and snow levels of maps without water volumes.
    /// Only the levels are read, the rest is copied as it is.
    /// </summary>
    public static class LightingFile
    {
        public const string FileName = "Environment/Lighting.dat";

        // Before version 5 the levels are after the colors
        private const byte MinVersion = 5;
        private const int SeaLevelOffset = 1 + 4 * sizeof(float) + 1;
        private const int SnowLevelOffset = SeaLevelOffset + sizeof(float);

        // Levels are saved as a part of this height. See Level.TERRAIN in Unturned
        private const float LevelHeight = 256f;
        // Same limits as in LevelLighting of Unturned
        private const float NoSea = 0.99f;
        private const float NoSnow = 0.01f;

        /// <summary>Height of the sea in meters, or null if there is none</summary>
        public static float? ReadSeaLevel(string mapPath)
        {
            string path = Path.Combine(mapPath, FileName);
            if (!File.Exists(path))
            {
                return null;
            }

            byte[] bytes = File.ReadAllBytes(path);
            return HasLevels(bytes) && BitConverter.ToSingle(bytes, SeaLevelOffset) is < NoSea and float level ? level * LevelHeight : null;
        }

        /// <summary>Moves the sea and the snow with a raised map. Returns false if the file is too old for it</summary>
        public static bool Raise(string filePath, float meters)
        {
            byte[] bytes = File.ReadAllBytes(filePath);
            if (!HasLevels(bytes))
            {
                return false;
            }

            float sea = BitConverter.ToSingle(bytes, SeaLevelOffset);
            float snow = BitConverter.ToSingle(bytes, SnowLevelOffset);
            if (sea < NoSea)
            {
                // Stay below the value that turns the sea off
                BitConverter.TryWriteBytes(bytes.AsSpan(SeaLevelOffset), Math.Clamp(sea + meters / LevelHeight, 0f, NoSea - 0.001f));
            }
            if (snow > NoSnow)
            {
                BitConverter.TryWriteBytes(bytes.AsSpan(SnowLevelOffset), Math.Clamp(snow + meters / LevelHeight, NoSnow + 0.001f, 1f));
            }

            File.WriteAllBytes(filePath, bytes);
            return true;
        }

        private static bool HasLevels(byte[] bytes) => bytes.Length >= SnowLevelOffset + sizeof(float) && bytes[0] >= MinVersion;
    }
}
