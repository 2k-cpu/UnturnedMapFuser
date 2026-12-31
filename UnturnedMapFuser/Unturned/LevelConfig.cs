using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Serilog;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace UnturnedMapFuser.Unturned
{
    /// <summary>Config.json of a map. Unturned uses the settings of very old maps for everything that is missing in it</summary>
    public static class LevelConfig
    {
        public const string FileName = "Config.json";

        private const string LegacyGroundKey = "Use_Legacy_Ground";
        private const string LegacyWaterKey = "Use_Legacy_Water";
        private const string WorkshopFilesKey = "RequiredWorkshopFileIds";

        // Settings of the look and the weather. The others (credits, trains, loadouts, etc.) belong to one map only
        private static readonly string[] CopiedKeys =
        {
            "Asset", LegacyWaterKey, "Allow_Underwater_Features", "Use_Vanilla_Bubbles", "Terrain_Snow_Sparkle",
            "Use_Legacy_Snow_Height", "Use_Legacy_Fog_Height", "Use_Legacy_Oxygen_Height", "Use_Rain_Volumes", "Use_Snow_Volumes",
            "Is_Aurora_Borealis_Visible", "Snow_Affects_Temperature", "Weather_Override", "Has_Atmosphere", "Gravity"
        };

        /// <summary>Creates the config, or replaces only the copied settings if there already is one</summary>
        /// <param name="mainMapPath">Map to copy the settings from</param>
        public static void Create(string outputPath, string mainMapPath, IEnumerable<string> mapPaths)
        {
            JObject main = Read(mainMapPath);
            List<JObject> all = mapPaths.Select(Read).ToList();
            JObject config = Read(outputPath);
            all.Add((JObject)config.DeepClone());
            foreach (JProperty property in config.Properties().Where(x => CopiedKeys.Append(LegacyGroundKey).Append(WorkshopFilesKey).Contains(x.Name, StringComparer.OrdinalIgnoreCase)).ToList())
            {
                property.Remove();
            }

            foreach (string key in CopiedKeys)
            {
                if (Get(main, key) is JToken value)
                {
                    config[key] = value.DeepClone();
                }
            }

            // Without this Unturned replaces the terrain tiles with a conversion of the old terrain files, which the merged map doesn't have
            config[LegacyGroundKey] = false;

            JToken[] workshopFiles = all.SelectMany(x => Get(x, WorkshopFilesKey) as JArray ?? new JArray()).Distinct(new JTokenEqualityComparer()).ToArray();
            if (workshopFiles.Length > 0)
            {
                config[WorkshopFilesKey] = new JArray(workshopFiles);
            }

            if (mapPaths.Select(UsesLegacyWater).Distinct().Count() > 1)
            {
                Log.Warning($"Some maps have one sea for the whole map and others have water volumes. The merged map works like {Path.GetFileName(mainMapPath)}, so check the water in the editor");
            }

            File.WriteAllText(Path.Combine(outputPath, FileName), config.ToString(Formatting.Indented));
        }

        /// <summary>True if the terrain is only in the files used before landscape tiles, which can't be merged</summary>
        public static bool HasOnlyOldTerrain(string mapPath)
        {
            string heightmaps = Path.Combine(mapPath, "Landscape", "Heightmaps");
            return File.Exists(Path.Combine(mapPath, "Terrain", "Heightmap.png"))
                && (!Directory.Exists(heightmaps) || !Directory.EnumerateFiles(heightmaps, "*.heightmap").Any());
        }

        /// <summary>
        /// Tells Unturned that the terrain is already converted. It's the file that Unturned writes after converting a map,
        /// and it works also for a map with its own Config.json.
        /// </summary>
        public static void MarkTerrainAsConverted(string mapPath)
        {
            File.WriteAllText(Path.Combine(mapPath, "Terrain", "TerrainWasAutoConverted.txt"), "1");
        }

        /// <summary>True if the map has one sea level instead of water volumes. It's the default in Unturned</summary>
        public static bool UsesLegacyWater(string mapPath) => Get(Read(mapPath), LegacyWaterKey)?.Value<bool>() ?? true;

        private static JToken Get(JObject config, string key) => config.GetValue(key, StringComparison.OrdinalIgnoreCase);

        private static JObject Read(string mapPath)
        {
            string path = Path.Combine(mapPath, FileName);
            if (!File.Exists(path))
            {
                return new JObject();
            }

            try
            {
                return JObject.Parse(File.ReadAllText(path));
            }
            catch (JsonException e)
            {
                Log.Warning($"[{Path.GetFileName(mapPath)}]: Could not read {FileName}, so its settings are not used. {e.Message}");
                return new JObject();
            }
        }
    }
}
