using Serilog;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnturnedMapFuser.Abstractions;
using UnturnedMapFuser.Helpers;
using UnturnedMapFuser.Models;
using UnturnedMapFuser.Models.Contents;
using UnturnedMapFuser.Models.Contents.Jars;
using UnturnedMapFuser.Services;
using UnturnedMapFuser.Unturned;

namespace UnturnedMapFuser.DataMergeTools.Spawns
{
    public class JarsDataMergeTool : DataMergeToolBase
    {
        private List<CopyMapData<JarsDataContent>> Data { get; set; } = new();

        public override void CombineAndSaveData(OutputMap outputMap)
        {
            byte saveDataVersion = 1;

            JarsDataContent content = new(saveDataVersion);

            foreach (CopyMapData<JarsDataContent> dataItem in Data)
            {
                IEnumerable<ItemSpawnpointData> itemSpawnpoints = dataItem.Content.ItemRegions.SelectMany(x => x.Spawnpoints);

                foreach (ItemSpawnpointData itemSpawnpoint in itemSpawnpoints)
                {
                    if (dataItem.CopyMap.IsOriginalPositionBypassed(itemSpawnpoint.Point))
                    {
                        continue;
                    }

                    ItemSpawnpointData shiftedItemSpawnpoint = new()
                    {
                        Point = itemSpawnpoint.Point,
                        Type = itemSpawnpoint.Type
                    };

                    dataItem.CopyMap.ApplyPositionShift(shiftedItemSpawnpoint.Point);

                    if (dataItem.CopyMap.IsOutputMapBorder(shiftedItemSpawnpoint.Point))
                    {
                        continue;
                    }

                    shiftedItemSpawnpoint.Type = dataItem.CopyMap.GetShiftedItemType(shiftedItemSpawnpoint.Type);

                    if (!Regions.tryGetCoordinate(shiftedItemSpawnpoint.Point, out byte regionX, out byte regionY))
                    {
                        Log.Warning($"Item SpawnPoint: Failed to get coordinates for {shiftedItemSpawnpoint.Point}");
                        continue;
                    }

                    ItemRegionData itemRegionData = content.ItemRegions[Regions.GetIndex(regionX, regionY)];
                    itemRegionData.Spawnpoints.Add(shiftedItemSpawnpoint);
                    itemRegionData.SpawnpointsCount++;
                }
            }

            string savePath = outputMap.CombinePath("Spawns/Jars.dat");

            content.SaveToFile(savePath);

            DebugOutput.Write($"jars_output", content);

            Log.Information($"Combined and saved {content.ItemRegions.Sum(x => x.SpawnpointsCount)} item spawnpoints");
        }

        public override void ReadData(CopyMap copyMap)
        {
            string fileNamePath = Path.Combine(copyMap.Config.Path, "Spawns/Jars.dat");
            if (!SourceFileExists(copyMap, fileNamePath))
            {
                return;
            }

            JarsDataContent content = JarsDataContent.FromFile(fileNamePath);

            DebugOutput.Write($"jars_{copyMap.Config.Name}", content);


            CopyMapData<JarsDataContent> dataItem = new()
            {
                CopyMap = copyMap,
                Content = content
            };

            Data.Add(dataItem);

            Log.Information($"Read {content.ItemRegions.Sum(x => x.SpawnpointsCount)} item spawnpoints");
        }
    }
}
