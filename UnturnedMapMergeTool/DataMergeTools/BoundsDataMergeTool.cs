using Newtonsoft.Json;
using Serilog;
using System.IO;
using UnturnedMapMergeTool.Abstractions;
using UnturnedMapMergeTool.Models.Contents;
using UnturnedMapMergeTool.Models;
using UnturnedMapMergeTool.Services;
using System.Collections.Generic;
using UnturnedMapMergeTool.Models.Contents.Bounds;
using System.Linq;
using UnturnedMapMergeTool.Models.Contents.FlagsData;

namespace UnturnedMapMergeTool.DataMergeTools
{
    public class BoundsDataMergeTool : DataMergeToolBase
    {
        private List<CopyMapData<BoundsDataContent>> Data { get; set; } = new();

        public override void CombineAndSaveData(OutputMap outputMap)
        {
            byte saveDataVersion = 1;
            BoundsDataContent content = new(saveDataVersion, 0);

            foreach (CopyMapData<BoundsDataContent> dataItem in Data)
            {
                CopyMap copyMap = dataItem.CopyMap;
                bool matchesFlags = copyMap.IncludedFlags != null && copyMap.Flags.Count == dataItem.Content.Bounds.Count;

                for (int i = 0; i < dataItem.Content.Bounds.Count; i++)
                {
                    BoundData bound = dataItem.Content.Bounds[i];

                    if (matchesFlags ? !copyMap.IncludedFlags.Contains(i) : copyMap.IsOriginalPositionBypassed(bound.Center))
                    {
                        continue;
                    }

                    dataItem.CopyMap.ApplyPositionShift(bound.Center);
                    content.Bounds.Add(bound);
                }
            }

            content.Count = checked((byte)content.Bounds.Count);

            string savePath = outputMap.CombinePath("Environment/Bounds.dat");

            content.SaveToFile(savePath);
            
            // DEBUG
            File.WriteAllText($"bounds_output.json", JsonConvert.SerializeObject(content, Formatting.Indented));

            Log.Information($"Combined and saved {content.Bounds.Count} bounds");
        }

        public override void ReadData(CopyMap copyMap)
        {
            string fileNamePath = Path.Combine(copyMap.Config.Path, "Environment/Bounds.dat");
            if (!SourceFileExists(copyMap, fileNamePath))
            {
                return;
            }

            BoundsDataContent content = BoundsDataContent.FromFile(fileNamePath);

            // Write to JSON file for debug
            File.WriteAllText($"bounds_{copyMap.Config.Name}.json", JsonConvert.SerializeObject(content, Formatting.Indented));

            CopyMapData<BoundsDataContent> dataItem = new()
            {
                CopyMap = copyMap,
                Content = content
            };

            Data.Add(dataItem);

            Log.Information($"Read {content.Bounds.Count} bounds");
        }
    }
}
