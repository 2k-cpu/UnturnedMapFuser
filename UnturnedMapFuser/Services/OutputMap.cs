using Serilog;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnturnedMapFuser.App;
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

            foreach (string file in files)
            {
                File.Delete(CombinePath(file));
            }

            return Path.GetFullPath(backupPath);
        }

        public void Prepare(IEnumerable<CopyMap> copyMaps)
        {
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

            if (!File.Exists(CombinePath(LevelConfig.FileName)) && MapLibrary.IsCreatedByTool(config.Path))
            {
                List<string> paths = copyMaps.Select(x => x.Config.Path).ToList();
                // The sea level is in Lighting.dat, so the settings have to be from the same map
                string mainPath = paths.FirstOrDefault(x => File.Exists(Path.Combine(x, "Environment", "Lighting.dat"))) ?? paths[0];
                LevelConfig.Create(config.Path, mainPath, paths);
            }

            LevelConfig.MarkTerrainAsConverted(config.Path);

            foreach (string file in SharedFiles.Where(x => !File.Exists(CombinePath(x))))
            {
                CopyMap source = copyMaps.FirstOrDefault(x => File.Exists(Path.Combine(x.Config.Path, file)));
                if (source != null)
                {
                    File.Copy(Path.Combine(source.Config.Path, file), CombinePath(file));
                    Log.Information($"Copied {file} from {source.Config.Name}");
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

            string environment = CombinePath("Environment");
            if (Directory.Exists(environment))
            {
                files.AddRange(Directory.EnumerateFiles(environment, "Navigation_*.dat"));
            }

            return files.Select(x => Path.GetRelativePath(config.Path, x)).ToList();
        }
    }
}
