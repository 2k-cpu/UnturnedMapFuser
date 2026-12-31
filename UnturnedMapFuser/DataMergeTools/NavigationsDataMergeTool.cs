using Serilog;
using System.IO;
using System.Collections.Generic;
using UnturnedMapFuser.Abstractions;
using UnturnedMapFuser.Models.Contents;
using UnturnedMapFuser.Services;

namespace UnturnedMapFuser.DataMergeTools
{
    /// <summary>
    /// Navigation_X.dat has the baked navmesh of flag X, so this has to run after <see cref="FlagsDataMergeTool"/>.
    /// The files are large, so they are read and saved one by one.
    /// </summary>
    public class NavigationsDataMergeTool : DataMergeToolBase
    {
        private readonly List<CopyMap> copyMaps = new();

        public override void ReadData(CopyMap copyMap)
        {
            copyMaps.Add(copyMap);
        }

        public override void CombineAndSaveData(OutputMap outputMap)
        {
            int count = 0;
            int missingCount = 0;

            foreach (CopyMap copyMap in copyMaps)
            {
                if (copyMap.IncludedFlags == null)
                {
                    continue;
                }

                for (int i = 0; i < copyMap.IncludedFlags.Count; i++)
                {
                    string fileNamePath = Path.Combine(copyMap.Config.Path, $"Environment/Navigation_{copyMap.IncludedFlags[i]}.dat");
                    if (!File.Exists(fileNamePath))
                    {
                        missingCount++;
                        continue;
                    }

                    NavigationsDataContent content = NavigationsDataContent.FromFile(fileNamePath);
                    content.Rotate(copyMap.Rotation);
                    content.ApplyPositionShift(copyMap.ShiftX, copyMap.ShiftY, (x, z) => copyMap.Config.Height + copyMap.GetGroundChange(x, z));
                    content.SaveToFile(outputMap.CombinePath($"Environment/Navigation_{copyMap.FlagsStartIndex + i}.dat"));
                    count++;
                }
            }

            if (missingCount > 0)
            {
                Log.Warning($"{missingCount} navigation flags have no baked navmesh. Bake them in the editor");
            }

            Log.Information($"Combined and saved {count} navmeshes");
        }
    }
}
