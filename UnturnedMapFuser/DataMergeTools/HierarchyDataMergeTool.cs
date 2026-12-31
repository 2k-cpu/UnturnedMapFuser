using Serilog;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnturnedMapFuser.Abstractions;
using UnturnedMapFuser.Models;
using UnturnedMapFuser.Models.Enums;
using UnturnedMapFuser.Services;
using UnturnedMapFuser.Unturned;
using UnturnedMapFuser.Unturned.Unity;

namespace UnturnedMapFuser.DataMergeTools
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
                        if (copyMap.Config.Copies(EMapContent.Terrain))
                        {
                            AddLandscapeTiles(copyMap, item, landscapeTiles);
                        }
                        continue;
                    }

                    if (type == "SDG.Framework.Foliage.FoliageSystem")
                    {
                        // Written below, because it has to list the merged foliage tiles
                        continue;
                    }

                    if (!copyMap.Config.Copies(GetContent(type)))
                    {
                        continue;
                    }

                    KeyValueTable positionTable = item?.GetTable("Position");
                    if (positionTable != null)
                    {
                        Vector3 position = new(ReadSingle(positionTable, "X"), ReadSingle(positionTable, "Y"), ReadSingle(positionTable, "Z"));
                        float originalY = position.y;

                        if (copyMap.IsOriginalPositionBypassed(position))
                        {
                            skippedCount++;
                            continue;
                        }

                        // A volume can be as big as the whole map, so the ground at its center says nothing about it
                        copyMap.TransformPosition(position, followGround: type?.EndsWith("Volume") != true);

                        if (copyMap.IsOutputMapBorder(position))
                        {
                            skippedCount++;
                            continue;
                        }

                        positionTable["X"] = position.x.ToString(CultureInfo.InvariantCulture);
                        if (position.y != originalY)
                        {
                            positionTable["Y"] = position.y.ToString(CultureInfo.InvariantCulture);
                        }
                        positionTable["Z"] = position.z.ToString(CultureInfo.InvariantCulture);
                        RotateItem(copyMap, item);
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

            if (outputMap.FoliageTiles.Count > 0)
            {
                items.Add(CreateFoliageSystem(outputMap.FoliageTiles, availableInstanceId++));
            }

            if (seaLevelCount > 1)
            {
                Log.Warning($"The merged map has {seaLevelCount} sea level water volumes. Open it in the editor and keep only one of them");
            }

            KeyValueTable content = new();
            content["Available_Instance_ID"] = availableInstanceId.ToString();
            content["Items"] = items;

            string savePath = outputMap.CombinePath(FileName);
            content.SaveToFile(savePath);

            Log.Information($"Combined and saved {landscapeTiles.Count} landscape tiles and {items.Count(x => x != landscape) - (outputMap.FoliageTiles.Count > 0 ? 1 : 0)} volumes and nodes");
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

        private static KeyValueTable CreateFoliageSystem(IEnumerable<(int X, int Y)> foliageTiles, uint instanceId)
        {
            List<object> tiles = new();
            foreach ((int x, int y) in foliageTiles)
            {
                KeyValueTable coord = new();
                coord["X"] = x.ToString(CultureInfo.InvariantCulture);
                coord["Y"] = y.ToString(CultureInfo.InvariantCulture);

                KeyValueTable tile = new();
                tile["Coord"] = coord;
                tiles.Add(tile);
            }

            KeyValueTable item = new();
            // Version 2 keeps foliage in Foliage.blob
            item["Version"] = "2";
            item["Tiles"] = tiles;

            KeyValueTable foliageSystem = new();
            foliageSystem["Type"] = "SDG.Framework.Foliage.FoliageSystem, Assembly-CSharp, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null";
            foliageSystem["Instance_ID"] = instanceId.ToString();
            foliageSystem["Item"] = item;
            return foliageSystem;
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

        private static EMapContent GetContent(string type)
        {
            return type switch
            {
                "SDG.Unturned.AirdropDevkitNode" => EMapContent.Airdrops,
                "SDG.Unturned.ArenaCompactorVolume" => EMapContent.Arenas,
                "SDG.Unturned.LocationDevkitNode" => EMapContent.Locations,
                "SDG.Framework.Water.WaterVolume" => EMapContent.Water,
                "SDG.Framework.Foliage.FoliageVolume" => EMapContent.Foliage,
                "SDG.Unturned.CullingVolume" => EMapContent.Objects,
                _ => EMapContent.Zones
            };
        }

        private static void RotateItem(CopyMap copyMap, KeyValueTable item)
        {
            KeyValueTable table = item.GetTable("Rotation");
            if (copyMap.Rotation.IsNone || table == null)
            {
                return;
            }

            (float x, float y, float z, float w) = copyMap.Rotation.RotateQuaternion(
                ReadSingle(table, "X"), ReadSingle(table, "Y"), ReadSingle(table, "Z"), ReadSingle(table, "W"));

            table["X"] = x.ToString(CultureInfo.InvariantCulture);
            table["Y"] = y.ToString(CultureInfo.InvariantCulture);
            table["Z"] = z.ToString(CultureInfo.InvariantCulture);
            table["W"] = w.ToString(CultureInfo.InvariantCulture);
        }

        private static float ReadSingle(KeyValueTable table, string key)
        {
            float.TryParse(table.GetString(key), NumberStyles.Any, CultureInfo.InvariantCulture, out float value);
            return value;
        }
    }
}
