using Serilog;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnturnedMapFuser.Abstractions;
using UnturnedMapFuser.Helpers;
using UnturnedMapFuser.Models;
using UnturnedMapFuser.Models.Contents;
using UnturnedMapFuser.Models.Contents.Items;
using UnturnedMapFuser.Models.Contents.Vehicles;
using UnturnedMapFuser.Services;

namespace UnturnedMapFuser.DataMergeTools.Spawns
{
    public class ItemsDataMergeTool : DataMergeToolBase
    {
        private List<CopyMapData<ItemsDataContent>> Data { get; set; } = new();

        public override void CombineAndSaveData(OutputMap outputMap)
        {
            byte saveDataVersion = 4;
            byte tablesCount = checked((byte)Data.Sum(x => x.Content.TablesCount));

            ItemsDataContent content = new(saveDataVersion, tablesCount);

            byte tableId = 0;
            foreach (CopyMapData<ItemsDataContent> dataItem in Data)
            {
                dataItem.CopyMap.ItemTypeShift = tableId;

                foreach (ItemTableData vehicleTable in dataItem.Content.Tables)
                {
                    content.Tables.Add(vehicleTable);
                    tableId++;
                }
            }

            string savePath = outputMap.CombinePath("Spawns/Items.dat");

            content.SaveToFile(savePath);

            DebugOutput.Write($"items_output", content);

            Log.Information($"Combined and saved {content.TablesCount} item tables");
        }

        public override void ReadData(CopyMap copyMap)
        {
            string fileNamePath = Path.Combine(copyMap.Config.Path, "Spawns/Items.dat");
            if (!SourceFileExists(copyMap, fileNamePath))
            {
                return;
            }

            ItemsDataContent content = ItemsDataContent.FromFile(fileNamePath);

            DebugOutput.Write($"items_{copyMap.Config.Name}", content);

            CopyMapData<ItemsDataContent> dataItem = new()
            {
                CopyMap = copyMap,
                Content = content
            };

            Data.Add(dataItem);

            Log.Information($"Read {content.TablesCount} item tables");
        }
    }
}
