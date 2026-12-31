using Serilog;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnturnedMapMergeTool.Abstractions;
using UnturnedMapMergeTool.Models;
using UnturnedMapMergeTool.Services;
using UnturnedMapMergeTool.Unturned;
using UnturnedMapMergeTool.Unturned.Unity;

namespace UnturnedMapMergeTool.DataMergeTools
{
    /// <summary>
    /// Level.hierarchy has the materials of landscape tiles, all volumes (water, safezone, deadzone, arena, etc.)
    /// and the location, airdrop and spawnpoint nodes.
    /// </summary>
    public class HierarchyDataMergeTool : DataMergeToolBase
    {
        private const string FileName = "Level.hierarchy";

        private List<CopyMapData<KeyValueTable>> Data { get; set; } = new();

        public override void CombineAndSaveData(OutputMap outputMap)
        {
            if (Data.Count == 0)
            {
                return;
            }

            uint availableInstanceId = 1;
            List<object> items = new();
            KeyValueTable landscape = null;
            // Same as with the tile files, the last map wins when maps overlap
            Dictionary<(int, int), object> landscapeTiles = new();
            int seaLevelCount = 0;

            foreach (CopyMapData<KeyValueTable> dataItem in Data)
            {
                CopyMap copyMap = dataItem.CopyMap;
                int skippedCount = 0;

                foreach (KeyValueTable hierarchyItem in dataItem.Content.GetList("Items").OfType<KeyValueTable>())
                {
                    string type = GetTypeName(hierarchyItem);
                    KeyValueTable item = hierarchyItem.GetTable("Item");

                    if (type == "SDG.Framework.Landscapes.Landscape")
                    {
                        // Unturned uses only one landscape per map
                        landscape ??= hierarchyItem;
                        AddLandscapeTiles(copyMap, item, landscapeTiles);
                        continue;
                    }

                    if (type == "SDG.Framework.Foliage.FoliageSystem")
                    {
                        // Foliage.blob is not merged. The editor adds a new foliage system when it's missing
                        continue;
                    }

                    if (copyMap.Config.IgnoreAirdropNodes && type == "SDG.Unturned.AirdropDevkitNode"
                        || copyMap.Config.IgnoreArenaNodes && type == "SDG.Unturned.ArenaCompactorVolume")
                    {
                        continue;
                    }

                    KeyValueTable positionTable = item?.GetTable("Position");
                    if (positionTable != null)
                    {
                        Vector3 position = new(ReadSingle(positionTable, "X"), ReadSingle(positionTable, "Y"), ReadSingle(positionTable, "Z"));

                        if (copyMap.IsOriginalPositionBypassed(position))
                        {
                            skippedCount++;
                            continue;
                        }

                        copyMap.ApplyPositionShift(position);

                        if (copyMap.IsOutputMapBorder(position))
                        {
                            skippedCount++;
                            continue;
                        }

                        positionTable["X"] = position.x.ToString(CultureInfo.InvariantCulture);
                        positionTable["Z"] = position.z.ToString(CultureInfo.InvariantCulture);
                    }

                    if (string.Equals(item?.GetString("Is_Sea_Level"), "true", System.StringComparison.OrdinalIgnoreCase))
                    {
                        seaLevelCount++;
                    }

                    hierarchyItem["Instance_ID"] = (availableInstanceId++).ToString();
                    items.Add(hierarchyItem);
                }

                if (skippedCount > 0)
                {
                    Log.Information($"[{copyMap.Config.Name}]: Skipped {skippedCount} volumes and nodes outside of the copied area");
                }
            }

            if (landscape != null)
            {
                landscape.GetTable("Item")["Tiles"] = landscapeTiles.Values.ToList();
                landscape["Instance_ID"] = (availableInstanceId++).ToString();
                items.Insert(0, landscape);
            }

            if (seaLevelCount > 1)
            {
                Log.Warning($"The merged map has {seaLevelCount} sea level water volumes. Open it in the editor and keep only one of them");
            }

            KeyValueTable content = new();
            content["Available_Instance_ID"] = availableInstanceId.ToString();
            content["Items"] = items;

            string savePath = outputMap.CombinePath(FileName);
            if (File.Exists(savePath))
            {
                File.Copy(savePath, savePath + ".bak", true);
            }

            content.SaveToFile(savePath);

            Log.Information($"Combined and saved {landscapeTiles.Count} landscape tiles and {items.Count - (landscape != null ? 1 : 0)} volumes and nodes");
        }

        public override void ReadData(CopyMap copyMap)
        {
            string fileNamePath = Path.Combine(copyMap.Config.Path, FileName);
            if (!SourceFileExists(copyMap, fileNamePath))
            {
                return;
            }

            KeyValueTable content = KeyValueTable.FromFile(fileNamePath);

            Data.Add(new CopyMapData<KeyValueTable>()
            {
                CopyMap = copyMap,
                Content = content
            });

            Log.Information($"Read {content.GetList("Items").Count} hierarchy items");
        }

        private static void AddLandscapeTiles(CopyMap copyMap, KeyValueTable item, Dictionary<(int, int), object> landscapeTiles)
        {
            if (item == null)
            {
                return;
            }

            foreach (KeyValueTable tile in item.GetList("Tiles").OfType<KeyValueTable>())
            {
                KeyValueTable coord = tile.GetTable("Coord");
                int x = int.Parse(coord.GetString("X"), CultureInfo.InvariantCulture);
                int y = int.Parse(coord.GetString("Y"), CultureInfo.InvariantCulture);

                if (!copyMap.TryGetTargetTile(x, y, out int targetX, out int targetY))
                {
                    continue;
                }

                coord["X"] = targetX.ToString(CultureInfo.InvariantCulture);
                coord["Y"] = targetY.ToString(CultureInfo.InvariantCulture);
                landscapeTiles[(targetX, targetY)] = tile;
            }
        }

        // Type is saved with the assembly name: "SDG.Unturned.SafezoneVolume, Assembly-CSharp, Version=0.0.0.0, ..."
        private static string GetTypeName(KeyValueTable hierarchyItem)
        {
            return hierarchyItem.GetString("Type")?.Split(',')[0].Trim();
        }

        private static float ReadSingle(KeyValueTable table, string key)
        {
            float.TryParse(table.GetString(key), NumberStyles.Any, CultureInfo.InvariantCulture, out float value);
            return value;
        }
    }
}
