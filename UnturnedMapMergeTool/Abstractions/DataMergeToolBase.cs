using System.IO;
using Serilog;
using UnturnedMapMergeTool.Services;

namespace UnturnedMapMergeTool.Abstractions
{
    public abstract class DataMergeToolBase : IDataMergeTool
    {
        public abstract void CombineAndSaveData(OutputMap outputMap);

        public abstract void ReadData(CopyMap copyMap);

        /// <summary>Not every map has every file, for example maps saved without buildables</summary>
        protected static bool SourceFileExists(CopyMap copyMap, string fileNamePath)
        {
            if (File.Exists(fileNamePath))
            {
                return true;
            }

            Log.Warning($"[{copyMap.Config.Name}]: {fileNamePath} does not exist, skipping it");
            return false;
        }
    }
}
