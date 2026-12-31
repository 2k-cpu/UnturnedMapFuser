using Serilog;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnturnedMapFuser.Abstractions;
using UnturnedMapFuser.Helpers;
using UnturnedMapFuser.Models;
using UnturnedMapFuser.Models.Contents;
using UnturnedMapFuser.Models.Contents.Nodes;
using UnturnedMapFuser.Models.Enums;
using UnturnedMapFuser.Services;

namespace UnturnedMapFuser.DataMergeTools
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

                    EMapContent nodeContent = node.Type switch
                    {
                        0 => EMapContent.Locations,
                        3 => EMapContent.Arenas,
                        5 => EMapContent.Airdrops,
                        _ => EMapContent.Zones
                    };
                    if (!dataItem.CopyMap.Config.Copies(nodeContent))
                    {
                        continue;
                    }

                    if (dataItem.CopyMap.IsOriginalPositionBypassed(node.Point))
                    {
                        continue;
                    }

                    dataItem.CopyMap.TransformPosition(node.Point);
                    if (node.Bounds != null)
                    {
                        dataItem.CopyMap.Rotation.RotateSize(node.Bounds);
                    }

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

            DebugOutput.Write($"nodes_output", content);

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

            DebugOutput.Write($"nodes_{copyMap.Config.Name}", content);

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
