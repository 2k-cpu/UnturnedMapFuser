using System.IO;
using UnturnedMapFuser.Models.Enums;

namespace UnturnedMapFuser.Unturned
{
    /// <summary>Level.dat has the size and type of the map</summary>
    public static class LevelFile
    {
        public const string FileName = "Level.dat";
        private const byte SaveDataVersion = 2;
        private const byte SurvivalType = 0;

        // Order of ELevelSize in Unturned
        private static readonly EMapSize[] Sizes = { EMapSize.Tiny, EMapSize.Small, EMapSize.Medium, EMapSize.Large, EMapSize.Insane };

        /// <summary>Returns null if the file is missing or invalid</summary>
        public static EMapSize? ReadSize(string mapPath)
        {
            string path = Path.Combine(mapPath, FileName);
            if (!File.Exists(path))
            {
                return null;
            }

            // Version, steam id of the owner, size, type
            byte[] bytes = File.ReadAllBytes(path);
            const int sizeIndex = sizeof(byte) + sizeof(ulong);
            if (bytes.Length <= sizeIndex || bytes[sizeIndex] >= Sizes.Length)
            {
                return null;
            }

            return Sizes[bytes[sizeIndex]];
        }

        public static void Create(string mapPath, EMapSize size)
        {
            using (BinaryWriter writer = new(File.Create(Path.Combine(mapPath, FileName))))
            {
                writer.Write(SaveDataVersion);
                writer.Write(0UL);
                writer.Write((byte)System.Array.IndexOf(Sizes, size));
                writer.Write(SurvivalType);
            }

            // Lets everyone open the map in the editor, not only its owner
            File.WriteAllBytes(Path.Combine(mapPath, ".unlocker"), System.Array.Empty<byte>());
        }
    }
}
