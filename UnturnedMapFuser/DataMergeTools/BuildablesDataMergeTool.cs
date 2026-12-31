using Serilog;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnturnedMapFuser.Abstractions;
using UnturnedMapFuser.Helpers;
using UnturnedMapFuser.Models;
using UnturnedMapFuser.Models.Contents;
using UnturnedMapFuser.Models.Contents.Buildables;
using UnturnedMapFuser.Services;
using UnturnedMapFuser.Unturned;

namespace UnturnedMapFuser.DataMergeTools
{
    public class BuildablesDataMergeTool : DataMergeToolBase
    {
        private List<CopyMapData<BuildableDataContent>> Data { get; set; } = new();

        public override void CombineAndSaveData(OutputMap outputMap)
        {
            byte saveDataVersion = 10;
            BuildableDataContent content = new(saveDataVersion);

            foreach (CopyMapData<BuildableDataContent> dataItem in Data)
            {
                IEnumerable<BuildableData> copyMapBuildables = dataItem.Content.BuildableRegions.SelectMany(x => x.Buildables);

                foreach (BuildableData buildableData in copyMapBuildables)
                {
                    if (dataItem.CopyMap.IsOriginalPositionBypassed(buildableData.Position))
                    {
                        continue;
                    }

                    BuildableData shiftedBuildableData = new()
                    {
                        Position = buildableData.Position,
                        AssetId = buildableData.AssetId,
                        Rotation = buildableData.Rotation
                    };

                    dataItem.CopyMap.TransformPosition(shiftedBuildableData.Position);
                    dataItem.CopyMap.Rotation.RotateAngles(shiftedBuildableData.Rotation);

                    if (!Regions.tryGetCoordinate(shiftedBuildableData.Position, out byte regionX, out byte regionY))
                    {
                        continue;
                    }

                    BuildableRegionData objectRegionData = content.BuildableRegions[Regions.GetIndex(regionX, regionY)];

                    objectRegionData.Buildables.Add(shiftedBuildableData);
                    objectRegionData.Count++;
                }
            }

            string objectsSavePath = outputMap.CombinePath("Level/Buildables.dat");

            content.SaveToFile(objectsSavePath);

            Log.Information($"Combined and saved {content.BuildableRegions.Sum(x => x.Count)} buildables");
        }

        public override void ReadData(CopyMap copyMap)
        {
            string fileNamePath = Path.Combine(copyMap.Config.Path, "Level/Buildables.dat");
            if (!SourceFileExists(copyMap, fileNamePath))
            {
                return;
            }

            BuildableDataContent content = BuildableDataContent.FromFile(fileNamePath);

            DebugOutput.Write($"buildables_{copyMap.Config.Name}", content);

            CopyMapData<BuildableDataContent> dataItem = new()
            {
                CopyMap = copyMap,
                Content = content
            };
            Data.Add(dataItem);

            int buildablesCount = content.BuildableRegions.Sum(x => x.Count);
            Log.Information($"Read {buildablesCount} buildables");
        }
    }
}
