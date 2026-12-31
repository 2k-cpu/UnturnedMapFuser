using Serilog;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using UnturnedMapFuser.Abstractions;
using UnturnedMapFuser.Helpers;
using UnturnedMapFuser.Models;
using UnturnedMapFuser.Models.Contents;
using UnturnedMapFuser.Models.Contents.Flags;
using UnturnedMapFuser.Models.Contents.FlagsData;
using UnturnedMapFuser.Models.Contents.Nodes;
using UnturnedMapFuser.Services;

namespace UnturnedMapFuser.DataMergeTools
{
    public class FlagsDataMergeTool : DataMergeToolBase
    {
        public List<CopyMapData<FlagsDataContent>> Flags { get; set; } = new();
        private List<CopyMapData<FlagsDataDataContent>> FlagsData { get; set; } = new();

        public override void CombineAndSaveData(OutputMap outputMap)
        {
            byte flagsSaveVersion = 4;
            byte flagsDataSaveVersion = 5;

            FlagsDataContent flagsContent = new(flagsSaveVersion, 0);
            FlagsDataDataContent flagsDataContent = new(flagsDataSaveVersion, 0);

            foreach (CopyMapData<FlagsDataContent> flagItem in Flags)
            {
                List<FlagDataData> flagsData = FlagsData.FirstOrDefault(x => x.CopyMap == flagItem.CopyMap)?.Content.FlagsData ?? new();

                // Same as Unturned, use default data for the flags that are missing it
                while (flagsData.Count < flagItem.Content.Flags.Count)
                {
                    flagsData.Add(new FlagDataData() { DifficultyGuid = string.Empty, MaxZombies = 64, SpawnZombies = true, MaxBossZombies = -1 });
                }

                flagItem.CopyMap.IncludedFlags = new();
                flagItem.CopyMap.FlagsStartIndex = flagsContent.Flags.Count;

                for (int i = 0; i < flagItem.Content.Count; i++)
                {
                    FlagData flag = flagItem.Content.Flags[i];
                    FlagDataData flagData = flagsData[i];

                    if (flagItem.CopyMap.IsOriginalPositionBypassed(flag.Point))
                    {
                        continue;
                    }

                    flagItem.CopyMap.TransformPosition(flag.Point);
                    (flag.Width, flag.Height) = flagItem.CopyMap.Rotation.RotateSize(flag.Width, flag.Height);

                    if (flagItem.CopyMap.IsOutputMapBorder(flag.Point))
                    {
                        continue;
                    }

                    flagItem.CopyMap.IncludedFlags.Add(i);
                    flagsContent.Flags.Add(flag);
                    flagsDataContent.FlagsData.Add(flagData);
                }
            }

            flagsContent.Count = checked((byte)flagsContent.Flags.Count);
            flagsDataContent.Count = (byte)flagsDataContent.FlagsData.Count;

            string flagsSavePath = outputMap.CombinePath("Environment/Flags.dat");
            flagsContent.SaveToFile(flagsSavePath);
            DebugOutput.Write("flags_output", flagsContent);
            Log.Information($"Combined and saved {flagsContent.Flags.Count} flags");
            
            string FlagsDataSavePath = outputMap.CombinePath("Environment/Flags_Data.dat");
            flagsDataContent.SaveToFile(FlagsDataSavePath);
            DebugOutput.Write("flags_data_output", flagsDataContent);
            Log.Information($"Combined and saved {flagsDataContent.FlagsData.Count} flags data");
        }

        public override void ReadData(CopyMap copyMap)
        {
            ReadFlags(copyMap);
            ReadFlagsData(copyMap); 
        }

        private void ReadFlags(CopyMap copyMap)
        {
            string fileNamePath = Path.Combine(copyMap.Config.Path, "Environment/Flags.dat");
            if (!SourceFileExists(copyMap, fileNamePath))
            {
                return;
            }

            FlagsDataContent content = FlagsDataContent.FromFile(fileNamePath);

            DebugOutput.Write($"flags_{copyMap.Config.Name}", content);

            // Add flag to the copy maps because it will be used by the navigation
            copyMap.Flags = new();
            foreach (FlagData flag in content.Flags)
            {
                copyMap.Flags.Add(flag);
            }

            CopyMapData<FlagsDataContent> dataItem = new()
            {
                CopyMap = copyMap,
                Content = content
            };

            Flags.Add(dataItem);

            Log.Information($"Read {content.Flags.Count} flags");
        }

        public void ReadFlagsData(CopyMap copyMap)
        {
            string fileNamePath = Path.Combine(copyMap.Config.Path, "Environment/Flags_Data.dat");
            if (!SourceFileExists(copyMap, fileNamePath))
            {
                return;
            }

            FlagsDataDataContent content = FlagsDataDataContent.FromFile(fileNamePath);

            DebugOutput.Write($"flags_data_{copyMap.Config.Name}", content);

            CopyMapData<FlagsDataDataContent> dataItem = new()
            {
                CopyMap = copyMap,
                Content = content
            };

            FlagsData.Add(dataItem);

            Log.Information($"Read {content.FlagsData.Count} flags data");
        }
    }
}
