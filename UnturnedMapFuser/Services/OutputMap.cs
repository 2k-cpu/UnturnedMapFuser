using Serilog;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnturnedMapFuser.App;
using UnturnedMapFuser.Helpers;
using UnturnedMapFuser.Models.Configs;
using UnturnedMapFuser.Models.Enums;
using UnturnedMapFuser.Unturned;

namespace UnturnedMapFuser.Services
{
    public partial class OutputMap
    {
        private readonly OutputMapConfig config;

        public OutputMap(OutputMapConfig config)
        {
            this.config = config;
        }

        public OutputMapConfig Config => config;

        public EMapSize Size => config.Size.Value;

        /// <summary>Map that each landscape tile was copied from</summary>
        public Dictionary<(int X, int Y), CopyMap> LandscapeOwners { get; } = new();

        /// <summary>Coordinates of tiles in the merged Foliage.blob</summary>
        public List<(int X, int Y)> FoliageTiles { get; } = new();

        /// <summary>How much smoothing moved each point of a heightmap up, in meters. Only for tiles that were changed</summary>
        public Dictionary<(int X, int Y), float[]> GroundChanges { get; } = new();

        /// <summary>Returns 0 where the terrain is from a different map, because that map's ground has nothing to do with this position</summary>
        public float GetGroundChange(CopyMap copyMap, float x, float z)
        {
            (int X, int Y) tile = ((int)MathF.Floor(x / 1024), (int)MathF.Floor(z / 1024));
            if (!GroundChanges.TryGetValue(tile, out float[] changes) || LandscapeOwners[tile] != copyMap)
            {
                return 0;
            }

            float column = (x - tile.X * 1024) / HeightmapFile.CellSize, row = (z - tile.Y * 1024) / HeightmapFile.CellSize;
            int left = Math.Min((int)column, HeightmapFile.Cells - 1), bottom = Math.Min((int)row, HeightmapFile.Cells - 1);
            float right = column - left, top = row - bottom;
            int index = bottom * HeightmapFile.Resolution + left;
            return (changes[index] * (1 - right) + changes[index + 1] * right) * (1 - top)
                + (changes[index + HeightmapFile.Resolution] * (1 - right) + changes[index + HeightmapFile.Resolution + 1] * right) * top;
        }

        // Everything here is created again by the merge
        private static readonly string[] ReplacedDirectories = { "Landscape", "Spawns", "Level" };
        private static readonly string[] ReplacedFiles =
        {
            "Level.hierarchy", "Foliage.blob", "Terrain/Trees.dat",
            "Environment/Roads.dat", "Environment/Paths.dat", "Environment/Nodes.dat",
            "Environment/Bounds.dat", "Environment/Flags.dat", "Environment/Flags_Data.dat"
        };

        // Files of a new map that the tool can't merge. They are copied from the first map that has them
        private static readonly string[] SharedFiles =
        {
            "Charts.unity3d", "Environment/Lighting.dat", "Environment/Roads.unity3d", "Environment/Ambience.unity3d",
            "Terrain/Details.unity3d", "Terrain/Details.dat", "Terrain/Materials.unity3d", "Terrain/Materials.dat", "Terrain/Resources.dat"
        };

        // From the map picked in LightingFrom, together with the settings in Config.json
        private static readonly string[] LightingFiles = { LightingFile.FileName, "Environment/Ambience.unity3d" };

        private bool ReplacesLighting => !string.IsNullOrWhiteSpace(config.LightingFrom);

        /// <summary>Moves the files that will be replaced to the backup directory. Returns null if there was nothing to back up</summary>
        public string Backup(string backupsDirectory)
        {
            List<string> files = GetReplacedFiles();
            if (files.Count == 0)
            {
                return null;
            }

            string mapName = Path.GetFileName(Path.TrimEndingDirectorySeparator(config.Path));
            string backupPath = Path.Combine(backupsDirectory, $"{mapName}_{DateTime.Now:yyyy-MM-dd_HH-mm-ss-fff}");

            // Copy everything before deleting anything, so a full disk can't lose files
            foreach (string file in files)
            {
                string targetPath = Path.Combine(backupPath, file);
                Directory.CreateDirectory(Path.GetDirectoryName(targetPath));
                File.Copy(CombinePath(file), targetPath);
            }

            // Only some of the settings in the config are replaced
            foreach (string file in files.Where(x => x != LevelConfig.FileName))
            {
                File.Delete(CombinePath(file));
            }

            return Path.GetFullPath(backupPath);
        }

        public void Prepare(IReadOnlyList<CopyMap> copyMaps)
        {
            CopyMap lightingMap = copyMaps.FirstOrDefault(x => config.IsLightingFrom(x.Config));
            foreach (string directory in new[] { "Landscape/Heightmaps", "Landscape/Splatmaps", "Landscape/Holes", "Spawns", "Level", "Environment", "Terrain" })
            {
                Directory.CreateDirectory(CombinePath(directory));
            }

            if (!File.Exists(CombinePath(LevelFile.FileName)))
            {
                LevelFile.Create(config.Path, Size);
                File.WriteAllText(CombinePath(MapLibrary.MarkerFileName), "Created with UnturnedMapFuser. While this file is here, UnturnedMapFuser can replace this map when you merge into the same name again.");
                Log.Information($"Created a new {Size} map in {config.Path}");
            }

            if (ReplacesLighting || !File.Exists(CombinePath(LevelConfig.FileName)) && MapLibrary.IsCreatedByTool(config.Path))
            {
                List<string> paths = copyMaps.Select(x => x.Config.Path).ToList();
                // The sea level is in Lighting.dat, so the settings have to be from the same map
                string mainPath = lightingMap?.Config.Path ?? paths.FirstOrDefault(x => File.Exists(Path.Combine(x, LightingFile.FileName))) ?? paths[0];
                LevelConfig.Create(config.Path, mainPath, paths);
            }

            LevelConfig.MarkTerrainAsConverted(config.Path);

            if (File.Exists(CombinePath(LightingFile.FileName)) && copyMaps.Any(x => x.Config.Height != 0))
            {
                Log.Information("The lighting and the sea level of the map you merged before are kept. Pick a map for the lighting to replace them");
            }

            foreach (string file in SharedFiles.Where(x => !File.Exists(CombinePath(x))))
            {
                IEnumerable<CopyMap> sources = copyMaps;
                if (lightingMap != null && LightingFiles.Contains(file))
                {
                    sources = new[] { lightingMap };
                }
                else if (file == "Environment/Roads.unity3d")
                {
                    // It has to match the first settings in the merged Roads.dat
                    sources = copyMaps.Where(x => x.Config.Copies(EMapContent.Roads));
                }

                CopyMap source = sources.FirstOrDefault(x => File.Exists(Path.Combine(x.Config.Path, file)));
                if (source != null)
                {
                    File.Copy(Path.Combine(source.Config.Path, file), CombinePath(file));
                    Log.Information($"Copied {file} from {source.Config.Name}");

                    // The sea is a part of the lighting on maps without water volumes, so it has to move with its map
                    if (file == LightingFile.FileName && source.Config.Height != 0 && !LightingFile.Raise(CombinePath(file), source.Config.Height))
                    {
                        Log.Warning($"[{source.Config.Name}]: The lighting is saved in an old format, so the sea did not move with the map. Open and save the map in the Unturned editor, then merge again");
                    }
                }
            }
        }

        private List<string> GetReplacedFiles()
        {
            List<string> files = new();
            if (!Directory.Exists(config.Path))
            {
                return files;
            }

            foreach (string directory in ReplacedDirectories.Select(x => CombinePath(x)).Where(Directory.Exists))
            {
                files.AddRange(Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories));
            }

            files.AddRange(ReplacedFiles.Select(x => CombinePath(x)).Where(File.Exists));

            if (ReplacesLighting)
            {
                files.AddRange(LightingFiles.Append(LevelConfig.FileName).Select(x => CombinePath(x)).Where(File.Exists));
            }

            string environment = CombinePath("Environment");
            if (Directory.Exists(environment))
            {
                files.AddRange(Directory.EnumerateFiles(environment, "Navigation_*.dat"));
            }

            return files.Select(x => Path.GetRelativePath(config.Path, x)).ToList();
        }
    }
}
