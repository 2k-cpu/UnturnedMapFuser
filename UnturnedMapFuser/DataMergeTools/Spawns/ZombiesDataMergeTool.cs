using Serilog;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnturnedMapFuser.Abstractions;
using UnturnedMapFuser.Helpers;
using UnturnedMapFuser.Models;
using UnturnedMapFuser.Models.Contents;
using UnturnedMapFuser.Models.Contents.Bounds;
using UnturnedMapFuser.Models.Contents.Flags;
using UnturnedMapFuser.Models.Contents.Zombies;
using UnturnedMapFuser.Services;

namespace UnturnedMapFuser.DataMergeTools.Spawns
{
    public class ZombiesDataMergeTool : DataMergeToolBase
    {
        private List<CopyMapData<ZombiesDataContent>> Data { get; set; } = new();

        public override void CombineAndSaveData(OutputMap outputMap)
        {
            byte saveDataVersion = 10;
            byte count = checked((byte)Data.Sum(x => x.Content.Tables.Count));

            ZombiesDataContent content = new(saveDataVersion, count);

            // Quests refer to zombie tables by their unique id, so keep the original one unless it is already taken
            HashSet<int> usedIds = new();
            int nextUniqueId = Data.SelectMany(x => x.Content.Tables).Select(x => x.TableUniqueId).DefaultIfEmpty(0).Max() + 1;

            byte zombieType = 0;
            foreach (CopyMapData<ZombiesDataContent> dataItem in Data)
            {
                dataItem.CopyMap.ZombieTypeShift = zombieType;

                foreach (ZombieTableData zombieTable in dataItem.Content.Tables)
                {
                    if (zombieTable.TableUniqueId <= 0 || !usedIds.Add(zombieTable.TableUniqueId))
                    {
                        if (zombieTable.TableUniqueId > 0)
                        {
                            Log.Warning($"[{dataItem.CopyMap.Config.Name}]: Zombie table {zombieTable.Name} unique id changed from {zombieTable.TableUniqueId} to {nextUniqueId}");
                        }
                        zombieTable.TableUniqueId = nextUniqueId++;
                        usedIds.Add(zombieTable.TableUniqueId);
                    }

                    // Loot index is a position in the item tables, which are combined as well
                    zombieTable.LootIndex = dataItem.CopyMap.GetShiftedItemType(zombieTable.LootIndex);
                    content.Tables.Add(zombieTable);
                    zombieType++;
                }
            }

            content.NextTableUniqueId = nextUniqueId;

            string savePath = outputMap.CombinePath("Spawns/Zombies.dat");

            content.SaveToFile(savePath);

            DebugOutput.Write($"zombies_output", content);

            Log.Information($"Combined and saved {content.Tables.Count} zombie tables");
        }

        public override void ReadData(CopyMap copyMap)
        {
            string fileNamePath = Path.Combine(copyMap.Config.Path, "Spawns/Zombies.dat");
            if (!SourceFileExists(copyMap, fileNamePath))
            {
                return;
            }

            ZombiesDataContent content = ZombiesDataContent.FromFile(fileNamePath);

            DebugOutput.Write($"zombies_{copyMap.Config.Name}", content);


            CopyMapData<ZombiesDataContent> dataItem = new()
            {
                CopyMap = copyMap,
                Content = content
            };

            Data.Add(dataItem);

            Log.Information($"Read {content.Tables.Count} zombie tables");
        }
    }
}
