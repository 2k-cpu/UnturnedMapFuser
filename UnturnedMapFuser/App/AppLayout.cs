using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnturnedMapFuser.Models;
using UnturnedMapFuser.Models.Configs;
using UnturnedMapFuser.Models.Enums;

namespace UnturnedMapFuser.App
{
    /// <summary>What is on the grid of the page. It's saved as a normal config, so it also works from the command line</summary>
    public class AppLayout
    {
        public class Map
        {
            public string Path { get; set; }
            public int X { get; set; }
            public int Y { get; set; }
            public int Rotation { get; set; }
            public float Height { get; set; }
            public bool WithBorders { get; set; }
            public EMapContent[] LeaveOut { get; set; }
            /// <summary>Tiles to leave out, counted before the map is turned</summary>
            public Coordinate[] SkippedTiles { get; set; }
        }

        public string Name { get; set; }
        public EMapSize? Size { get; set; }
        public int BlendDistance { get; set; }
        /// <summary>Path of the map, or null for the default</summary>
        public string LightingFrom { get; set; }
        public List<Map> Maps { get; set; } = new();

        public Config ToConfig(string mapsDirectory)
        {
            return new Config()
            {
                Maps = Maps.Select(x => new CopyMapConfig()
                {
                    Path = x.Path,
                    StartCoordinate = new Coordinate() { X = x.X, Y = x.Y },
                    Rotation = x.Rotation,
                    Height = x.Height,
                    WithBorders = x.WithBorders,
                    LeaveOut = x.LeaveOut?.Length > 0 ? x.LeaveOut : null,
                    BypassTiles = x.SkippedTiles?.Length > 0 ? x.SkippedTiles : null
                }).ToList(),
                OutputMap = new OutputMapConfig()
                {
                    Path = System.IO.Path.Combine(mapsDirectory ?? "", Name),
                    Size = Size,
                    BlendDistance = BlendDistance,
                    LightingFrom = string.IsNullOrEmpty(LightingFrom) ? null : LightingFrom
                }
            };
        }

        public static AppLayout FromConfig(Config config)
        {
            static string Trim(string path) => System.IO.Path.TrimEndingDirectorySeparator(path);

            // The name is optional in a config written by hand
            foreach (CopyMapConfig map in config.Maps.Where(x => x.Path != null))
            {
                map.Name ??= System.IO.Path.GetFileName(Trim(map.Path));
            }

            CopyMapConfig lightingMap = config.Maps.FirstOrDefault(x => x.Path != null && config.OutputMap?.IsLightingFrom(x) == true);
            return new AppLayout()
            {
                Name = System.IO.Path.GetFileName(Trim(config.OutputMap?.Path ?? "")),
                Size = config.OutputMap?.Size,
                BlendDistance = config.OutputMap?.BlendDistance ?? 0,
                LightingFrom = lightingMap == null ? null : Trim(lightingMap.Path),
                Maps = config.Maps.Where(x => x.Path != null && x.StartCoordinate != null).Select(x => new Map()
                {
                    Path = Trim(x.Path),
                    X = x.StartCoordinate.X,
                    Y = x.StartCoordinate.Y,
                    Rotation = x.Rotation,
                    Height = x.Height,
                    WithBorders = x.WithBorders,
                    LeaveOut = GetLeftOut(x).Distinct().ToArray(),
                    SkippedTiles = x.BypassTiles ?? Array.Empty<Coordinate>()
                }).ToList()
            };
        }

        // The page only knows LeaveOut, not the older settings for airdrops and arenas
        private static IEnumerable<EMapContent> GetLeftOut(CopyMapConfig map)
        {
            IEnumerable<EMapContent> contents = map.LeaveOut ?? Array.Empty<EMapContent>();
            contents = map.IgnoreAirdropNodes ? contents.Append(EMapContent.Airdrops) : contents;
            return map.IgnoreArenaNodes ? contents.Append(EMapContent.Arenas) : contents;
        }
    }
}
