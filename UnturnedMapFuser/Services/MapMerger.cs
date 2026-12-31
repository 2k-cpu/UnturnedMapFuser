using Serilog;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnturnedMapFuser.Abstractions;
using UnturnedMapFuser.DataMergeTools;
using UnturnedMapFuser.DataMergeTools.Spawns;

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
            List<IDataMergeTool> tools = new()
            {
                new ObjectsDataMergeTool(),
                new BuildablesDataMergeTool(),
                new TreesDataMergeTool(),
                new RoadsDataMergeTool(),
                new PathsDataMergeTool(),
                new NodesDataMergeTool(),
                new FlagsDataMergeTool(),
                new BoundsDataMergeTool(),
                new NavigationsDataMergeTool(),
                new ItemsDataMergeTool(),
                new ZombiesDataMergeTool(),
                new AnimalsDataMergeTool(),
                new PlayersDataMergeTool(),
                new FaunaDataMergeTool(),
                new VehiclesDataMergeTool(),
                new JarsDataMergeTool(),
                new FoliageDataMergeTool(),
                new HierarchyDataMergeTool()
            };

            // Read all maps first, so the output map is not touched if one of them can't be read
            foreach (CopyMap copyMap in copyMaps)
            {
                Log.Information($"Reading {copyMap.Config.Name}");
                if (!copyMap.Rotation.IsNone)
                {
                    Log.Information($"[{copyMap.Config.Name}]: Turning the map {copyMap.Rotation.Degrees} degrees clockwise");
                }

                copyMap.CheckTiles();
                foreach (IDataMergeTool tool in tools)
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

            foreach (IDataMergeTool tool in tools)
            {
                tool.CombineAndSaveData(outputMap);
            }
        }
    }
}
