using Serilog;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnturnedMapFuser.Abstractions;
using UnturnedMapFuser.Helpers;
using UnturnedMapFuser.Models;
using UnturnedMapFuser.Models.Contents;
using UnturnedMapFuser.Models.Contents.Trees;
using UnturnedMapFuser.Services;
using UnturnedMapFuser.Unturned;
using UnturnedMapFuser.Unturned.Unity;

namespace UnturnedMapFuser.DataMergeTools
{
    public class TreesDataMergeTool : DataMergeToolBase
    {
        private List<CopyMapData<TreesDataContent>> Data { get; set; } = new List<CopyMapData<TreesDataContent>>();

        public override void CombineAndSaveData(OutputMap outputMap)
        {
            // Rotation and scale of trees older than version 8 are calculated by Unturned from the tree asset,
            // so write the oldest version that can hold the data of every map
            byte saveDataVersion = Data.Select(x => x.Content.SaveDataTreesVersion).Append((byte)6).Max();
            int missingGuidCount = 0;
            int convertedCount = 0;
            TreesDataContent content = new(saveDataVersion);

            foreach (CopyMapData<TreesDataContent> dataItem in Data)
            {
                IEnumerable<TreeData> copyMapBuildables = dataItem.Content.TreeRegions.SelectMany(x => x.Trees);

                foreach (TreeData treeData in copyMapBuildables)
                {
                    if (dataItem.CopyMap.IsOriginalPositionBypassed(treeData.Position))
                    {
                        continue;
                    }

                    if (saveDataVersion >= 7 && treeData.Guid == Guid.Empty)
                    {
                        missingGuidCount++;
                        continue;
                    }

                    if (saveDataVersion >= 8 && treeData.Rotation == null)
                    {
                        ApplyLegacyRotationAndScale(treeData);
                        convertedCount++;
                    }

                    TreeData shiftedTreeData = new()
                    {
                        Position = treeData.Position,
                        Guid = treeData.Guid,
                        AssetId = treeData.AssetId,
                        IsGenerated = treeData.IsGenerated,
                        Rotation = treeData.Rotation,
                        Scale = treeData.Scale
                    };

                    dataItem.CopyMap.TransformPosition(shiftedTreeData.Position);
                    if (shiftedTreeData.Rotation != null)
                    {
                        dataItem.CopyMap.Rotation.RotateAngles(shiftedTreeData.Rotation);
                    }

                    if (!Regions.tryGetCoordinate(shiftedTreeData.Position, out byte regionX, out byte regionY))
                    {
                        //Log.Warning($"TREE: Failed to get coordinates for {shiftedTreeData.Position}");
                        continue;
                    }

                    TreeRegionData treeRegionData = content.TreeRegions[Regions.GetIndex(regionX, regionY)];
                    treeRegionData.Trees.Add(shiftedTreeData);
                    treeRegionData.Count++;
                }
            }

            if (missingGuidCount > 0)
            {
                Log.Warning($"Skipped {missingGuidCount} trees without a GUID. Open and save their map in the Unturned editor, then merge again to include them");
            }

            if (convertedCount > 0)
            {
                Log.Warning($"{convertedCount} trees were saved by an older version of Unturned and got the default scale. Open and save their map in the Unturned editor, then merge again to get the exact one");
            }

            string treesSavePath = outputMap.CombinePath("Terrain/Trees.dat");

            content.SaveToFile(treesSavePath);

            Log.Information($"Combined and saved {content.TreeRegions.Sum(x => x.Count)} trees");
        }

        // Same as ResourceAsset.GetLegacyRotationAndScale in Unturned, with the default values of the asset
        private static void ApplyLegacyRotationAndScale(TreeData treeData)
        {
            float sin = MathF.Sin((treeData.Position.x + 4096f) * 32f + (treeData.Position.z + 4096f) * 32f);
            float angleDeviation = sin * 5f;

            treeData.Rotation = new EulerAngles(angleDeviation, sin * 360f, 0f);
            treeData.Scale = new Vector3(1.1f, 1.1f, 1.1f);
        }

        public override void ReadData(CopyMap copyMap)
        {
            string fileNamePath = Path.Combine(copyMap.Config.Path, "Terrain/Trees.dat");
            if (!SourceFileExists(copyMap, fileNamePath))
            {
                return;
            }

            TreesDataContent content = TreesDataContent.FromFile(fileNamePath);

            DebugOutput.Write($"trees_{copyMap.Config.Name}", content);

            CopyMapData<TreesDataContent> dataItem = new()
            {
                CopyMap = copyMap,
                Content = content
            };

            Data.Add(dataItem);

            int treesCount = content.TreeRegions.Sum(x => x.Trees.Count);
            Log.Information($"Read {treesCount} trees");
        }
    }
}
