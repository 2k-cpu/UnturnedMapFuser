using Serilog;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnturnedMapFuser.Abstractions;
using UnturnedMapFuser.Helpers;
using UnturnedMapFuser.Models.Contents;
using UnturnedMapFuser.Models;
using UnturnedMapFuser.Services;
using UnturnedMapFuser.Models.Contents.Zombies;
using UnturnedMapFuser.Models.Contents.Animals;
using UnturnedMapFuser.Models.Contents.Trees;
using UnturnedMapFuser.Unturned;
using UnturnedMapFuser.Models.Contents.Objects;

namespace UnturnedMapFuser.DataMergeTools.Spawns
{
    public class AnimalsDataMergeTool : DataMergeToolBase
    {
        private List<CopyMapData<AnimalsDataContent>> Data { get; set; } = new();

        public override void CombineAndSaveData(OutputMap outputMap)
        {
            byte saveDataVersion = 1;

            AnimalsDataContent content = new(saveDataVersion);

            foreach (CopyMapData<AnimalsDataContent> dataItem in Data)
            {
                IEnumerable<ZombieSpawnpointData> zombieSpawnpoints = dataItem.Content.ZombieRegions.SelectMany(x => x.ZombieSpawnpoints);

                foreach (ZombieSpawnpointData zombieSpawnpoint in zombieSpawnpoints)
                {
                    if (dataItem.CopyMap.IsOriginalPositionBypassed(zombieSpawnpoint.Point))
                    {
                        continue;
                    }

                    ZombieSpawnpointData shiftedZombieSpawnpoint = new()
                    {
                        Point = zombieSpawnpoint.Point,
                        Type = zombieSpawnpoint.Type
                    };

                    dataItem.CopyMap.ApplyPositionShift(shiftedZombieSpawnpoint.Point);

                    if (dataItem.CopyMap.IsOutputMapBorder(shiftedZombieSpawnpoint.Point))
                    {
                        continue;
                    }

                    shiftedZombieSpawnpoint.Type = dataItem.CopyMap.GetShiftedZombieType(shiftedZombieSpawnpoint.Type);

                    if (!Regions.tryGetCoordinate(shiftedZombieSpawnpoint.Point, out byte regionX, out byte regionY))
                    {
                        Log.Warning($"Zombie SpawnPoint: Failed to get coordinates for {shiftedZombieSpawnpoint.Point}");
                        continue;
                    }

                    ZombieRegionData zombieRegionData = content.ZombieRegions[Regions.GetIndex(regionX, regionY)];
                    zombieRegionData.ZombieSpawnpoints.Add(shiftedZombieSpawnpoint);
                    zombieRegionData.Count++;
                }
            }

            string savePath = outputMap.CombinePath("Spawns/Animals.dat");

            content.SaveToFile(savePath);

            DebugOutput.Write($"animals_output", content);

            Log.Information($"Combined and saved {content.ZombieRegions.Sum(x => x.Count)} zombie spawnpoints");
        }

        public override void ReadData(CopyMap copyMap)
        {
            string fileNamePath = Path.Combine(copyMap.Config.Path, "Spawns/Animals.dat");
            if (!SourceFileExists(copyMap, fileNamePath))
            {
                return;
            }

            AnimalsDataContent content = AnimalsDataContent.FromFile(fileNamePath);

            DebugOutput.Write($"animals_{copyMap.Config.Name}", content);


            CopyMapData<AnimalsDataContent> dataItem = new()
            {
                CopyMap = copyMap,
                Content = content
            };

            Data.Add(dataItem);

            Log.Information($"Read {content.ZombieRegions.Sum(x => x.Count)} zombie spawnpoints");
        }
    }
}
