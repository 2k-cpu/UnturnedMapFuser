using Serilog;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnturnedMapFuser.Abstractions;
using UnturnedMapFuser.Helpers;
using UnturnedMapFuser.Models;
using UnturnedMapFuser.Models.Contents;
using UnturnedMapFuser.Models.Contents.Faunas;
using UnturnedMapFuser.Services;

namespace UnturnedMapFuser.DataMergeTools.Spawns
{
    public class FaunaDataMergeTool : DataMergeToolBase
    {
        private List<CopyMapData<FaunaDataContent>> Data { get; set; } = new();

        public override void CombineAndSaveData(OutputMap outputMap)
        {
            byte saveDataVersion = 3;
            byte tablesCount = checked((byte)Data.Sum(x => x.Content.TablesCount));
            ushort spawnpointsCount = (ushort)Data.Sum(x => x.Content.SpawnPointsCount);

            FaunaDataContent content = new(saveDataVersion, tablesCount, spawnpointsCount);

            byte tableId = 0;
            foreach (CopyMapData<FaunaDataContent> dataItem in Data)
            {
                byte startTableId = tableId;

                foreach (AnimalTableData animalTable in dataItem.Content.Tables)
                {
                    content.Tables.Add(animalTable);
                    tableId++;
                }

                foreach (AnimalSpawnpointData animalSpawnPoint in dataItem.Content.SpawnPoints)
                {
                    if (dataItem.CopyMap.IsOriginalPositionBypassed(animalSpawnPoint.Point))
                    {
                        continue;
                    }

                    animalSpawnPoint.Type = (byte)(animalSpawnPoint.Type + startTableId);
                    dataItem.CopyMap.ApplyPositionShift(animalSpawnPoint.Point);

                    if (dataItem.CopyMap.IsOutputMapBorder(animalSpawnPoint.Point))
                    {
                        continue;
                    }

                    content.SpawnPoints.Add(animalSpawnPoint);
                }
            }

            content.SpawnPointsCount = (ushort)content.SpawnPoints.Count;

            string savePath = outputMap.CombinePath("Spawns/Fauna.dat");

            content.SaveToFile(savePath);

            DebugOutput.Write($"fauna_output", content);

            Log.Information($"Combined and saved {content.TablesCount} fauna tables and {content.SpawnPointsCount} spawnpoints");
        }

        public override void ReadData(CopyMap copyMap)
        {
            string fileNamePath = Path.Combine(copyMap.Config.Path, "Spawns/Fauna.dat");
            if (!SourceFileExists(copyMap, fileNamePath))
            {
                return;
            }

            FaunaDataContent content = FaunaDataContent.FromFile(fileNamePath);

            DebugOutput.Write($"fauna_{copyMap.Config.Name}", content);


            CopyMapData<FaunaDataContent> dataItem = new()
            {
                CopyMap = copyMap,
                Content = content
            };

            Data.Add(dataItem);

            Log.Information($"Read {content.TablesCount} fauna tables and {content.SpawnPointsCount} spawnpoints");
        }
    }
}
