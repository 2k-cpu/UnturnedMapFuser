using Newtonsoft.Json;
using Serilog;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using UnturnedMapMergeTool.Abstractions;
using UnturnedMapMergeTool.Models;
using UnturnedMapMergeTool.Models.Contents;
using UnturnedMapMergeTool.Models.Contents.Flags;
using UnturnedMapMergeTool.Models.Contents.FlagsData;
using UnturnedMapMergeTool.Models.Contents.Nodes;
using UnturnedMapMergeTool.Services;

namespace UnturnedMapMergeTool.DataMergeTools
{
    public class FlagsDataMergeTool : DataMergeToolBase
    {
        public List<CopyMapData<FlagsDataContent>> Flags { get; set; } = new();
        private List<CopyMapData<FlagsDataDataContent>> FlagsData { get; set; } = new();

        private int flagsIndex = 0;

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

                for (int i = 0; i < flagItem.Content.Count; i++)
                {
                    FlagData flag = flagItem.Content.Flags[i];
                    FlagDataData flagData = flagsData[i];

                    if (flagItem.CopyMap.IsOriginalPositionBypassed(flag.Point))
                    {
                        continue;
                    }

                    flagItem.CopyMap.ApplyPositionShift(flag.Point);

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
            File.WriteAllText($"flags_output.json", JsonConvert.SerializeObject(flagsContent, Formatting.Indented));
            Log.Information($"Combined and saved {flagsContent.Flags.Count} flags");
            
            string FlagsDataSavePath = outputMap.CombinePath("Environment/Flags_Data.dat");
            flagsDataContent.SaveToFile(FlagsDataSavePath);
            File.WriteAllText($"flags_data_output.json", JsonConvert.SerializeObject(flagsDataContent, Formatting.Indented));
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

            // Write to JSON file for debug
            File.WriteAllText($"flags_{copyMap.Config.Name}.json", JsonConvert.SerializeObject(content, Formatting.Indented));

            // Add flag to the copy maps because it will be used by the navigation
            copyMap.Flags = new();
            copyMap.FlagsStartIndex = flagsIndex;
            foreach (FlagData flag in content.Flags)
            {
                copyMap.Flags.Add(flag);
                flagsIndex++;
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

            // Write to JSON file for debug
            File.WriteAllText($"flags_data_{copyMap.Config.Name}.json", JsonConvert.SerializeObject(content, Formatting.Indented));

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
