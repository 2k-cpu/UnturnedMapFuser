using System;

namespace UnturnedMapMergeTool.Helpers
{
    public static class SaveDataVersions
    {
        /// <summary>Reading an unknown format would silently produce a corrupted map</summary>
        public static void EnsureSupported(string fileNamePath, byte version, byte newestVersion)
        {
            if (version > newestVersion)
            {
                throw new NotSupportedException($"{fileNamePath} has version {version}, but this tool supports up to {newestVersion}. " +
                    "The map was saved by a newer version of Unturned and the tool needs an update");
            }
        }
    }
}
