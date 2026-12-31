using Serilog;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnturnedMapFuser.Abstractions;
using UnturnedMapFuser.DataMergeTools;
using UnturnedMapFuser.DataMergeTools.Spawns;
using UnturnedMapFuser.Models.Configs;
using UnturnedMapFuser.Models.Enums;

namespace UnturnedMapFuser.Services
{
    public static class MapMerger
    {
        /// <param name="config">Config prepared by <see cref="ConfigResolver"/></param>
        /// <param name="backupsDirectory">Where to move the files of the output map that are replaced</param>
        public static void Merge(Config config, string backupsDirectory)
        {
            OutputMap outputMap = new(config.OutputMap);
            List<CopyMap> copyMaps = config.Maps.Select(x => new CopyMap(x, outputMap)).ToList();

            // The order matters:
            // items before zombies and jars, which refer to the combined item tables
            // zombies before their spawnpoints in animals
            // flags before bounds and navigations, which have to match the copied flags
            // foliage before hierarchy, which lists the foliage tiles
            List<(IDataMergeTool Tool, Func<CopyMapConfig, bool> IsUsedFor)> tools = new()
            {
                (new ObjectsDataMergeTool(), x => x.Copies(EMapContent.Objects)),
                (new BuildablesDataMergeTool(), x => x.Copies(EMapContent.Objects)),
                (new TreesDataMergeTool(), x => x.Copies(EMapContent.Trees)),
                (new RoadsDataMergeTool(), x => x.Copies(EMapContent.Roads)),
                (new PathsDataMergeTool(), x => x.Copies(EMapContent.Roads)),
                (new NodesDataMergeTool(), _ => true),
                (new FlagsDataMergeTool(), x => x.Copies(EMapContent.Navigation)),
                (new BoundsDataMergeTool(), x => x.Copies(EMapContent.Navigation)),
                (new NavigationsDataMergeTool(), x => x.Copies(EMapContent.Navigation)),
                // Zombies drop items from the same tables
                (new ItemsDataMergeTool(), x => x.Copies(EMapContent.Loot) || x.Copies(EMapContent.Zombies)),
                (new ZombiesDataMergeTool(), x => x.Copies(EMapContent.Zombies)),
                (new AnimalsDataMergeTool(), x => x.Copies(EMapContent.Zombies)),
                (new PlayersDataMergeTool(), x => x.Copies(EMapContent.PlayerSpawns)),
                (new FaunaDataMergeTool(), x => x.Copies(EMapContent.Animals)),
                (new VehiclesDataMergeTool(), x => x.Copies(EMapContent.Vehicles)),
                (new JarsDataMergeTool(), x => x.Copies(EMapContent.Loot)),
                (new FoliageDataMergeTool(), x => x.Copies(EMapContent.Foliage)),
                (new HierarchyDataMergeTool(), _ => true)
            };

            // Read all maps first, so the output map is not touched if one of them can't be read
            foreach (CopyMap copyMap in copyMaps)
            {
                Log.Information($"Reading {copyMap.Config.Name}");
                if (!copyMap.Rotation.IsNone)
                {
                    Log.Information($"[{copyMap.Config.Name}]: Turning the map {copyMap.Rotation.Degrees} degrees clockwise");
                }
                if (copyMap.Config.Height != 0)
                {
                    Log.Information($"[{copyMap.Config.Name}]: Moving the map {(copyMap.Config.Height > 0 ? "up" : "down")} {Math.Abs(copyMap.Config.Height)} m");
                }
                if (copyMap.Config.LeaveOut?.Length > 0)
                {
                    Log.Information($"[{copyMap.Config.Name}]: Leaving out {string.Join(", ", copyMap.Config.LeaveOut)}");
                }

                copyMap.CheckTiles();
                foreach (IDataMergeTool tool in tools.Where(x => x.IsUsedFor(copyMap.Config)).Select(x => x.Tool))
                {
                    tool.ReadData(copyMap);
                }
            }

            string backupPath = outputMap.Backup(backupsDirectory);
            if (backupPath != null)
            {
                Log.Information($"Moved the previous files of the output map to {backupPath}");
            }

            outputMap.Prepare(copyMaps);

            Log.Information("Saving the merged map");
            foreach (CopyMap copyMap in copyMaps)
            {
                copyMap.CopyAllTiles();
            }

            // Before everything else is moved, so it can follow the ground
            if (config.OutputMap.BlendDistance > 0)
            {
                EdgeBlender.Blend(outputMap, config.OutputMap.BlendDistance);
            }

            foreach ((IDataMergeTool tool, _) in tools)
            {
                tool.CombineAndSaveData(outputMap);
            }
        }
    }
}
