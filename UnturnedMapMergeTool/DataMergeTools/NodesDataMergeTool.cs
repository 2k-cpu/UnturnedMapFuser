using Newtonsoft.Json;
using Serilog;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnturnedMapMergeTool.Abstractions;
using UnturnedMapMergeTool.Models;
using UnturnedMapMergeTool.Models.Contents;
using UnturnedMapMergeTool.Models.Contents.Nodes;
using UnturnedMapMergeTool.Services;

namespace UnturnedMapMergeTool.DataMergeTools
{
    public class NodesDataMergeTool : DataMergeToolBase
    {
        private List<CopyMapData<NodesDataContent>> Data { get; set; } = new();

        public override void CombineAndSaveData(OutputMap outputMap)
        {
            NodesDataContent content = new(NodesDataContent.NewestSaveDataVersion, 0);

            foreach (CopyMapData<NodesDataContent> dataItem in Data)
            {
                foreach (NodeData node in dataItem.Content.Nodes)
                {
                    // Since version 8 volumes and since version 9 all nodes are in the Level.hierarchy file.
                    // The leftovers in this file are ignored by Unturned
                    bool isVolume = node.Type != 0 && node.Type != 5;
                    if (dataItem.Content.SaveDataVersion >= (isVolume ? 8 : 9))
                    {
                        continue;
                    }

                    if (dataItem.CopyMap.Config.IgnoreAirdropNodes && node.Type == 5)
                    {
                        continue;
                    }

                    if (dataItem.CopyMap.Config.IgnoreArenaNodes && node.Type == 3)
                    {
                        continue;
                    }

                    if (dataItem.CopyMap.IsOriginalPositionBypassed(node.Point))
                    {
                        continue;
                    }

                    dataItem.CopyMap.ApplyPositionShift(node.Point);

                    if (dataItem.CopyMap.IsOutputMapBorder(node.Point))
                    {
                        continue;
                    }

                    content.Nodes.Add(node);

                    // Unturned converts the nodes on load only when the version is older than the one that moved them
                    content.SaveDataVersion = Math.Min(content.SaveDataVersion, (byte)(isVolume ? 7 : 8));
                }
            }

            content.Count = checked((byte)content.Nodes.Count);
            content.Nodes = content.Nodes.ToList();

            // DEBUG
            File.WriteAllText($"nodes_output.json", JsonConvert.SerializeObject(content, Formatting.Indented));

            string nodesSavePath = outputMap.CombinePath("Environment/Nodes.dat");

            content.SaveToFile(nodesSavePath);

            Log.Information($"Combined and saved {content.Nodes.Count} nodes");
        }

        public override void ReadData(CopyMap copyMap)
        {
            string fileNamePath = Path.Combine(copyMap.Config.Path, "Environment/Nodes.dat");
            if (!SourceFileExists(copyMap, fileNamePath))
            {
                return;
            }

            NodesDataContent content = NodesDataContent.FromFile(fileNamePath);

            // Write to JSON file for debug
            File.WriteAllText($"nodes_{copyMap.Config.Name}.json", JsonConvert.SerializeObject(content, Formatting.Indented));

            CopyMapData<NodesDataContent> dataItem = new()
            {
                CopyMap = copyMap,
                Content = content
            };

            Data.Add(dataItem);

            Log.Information($"Read {content.Nodes.Count} nodes");
        }
    }
}
