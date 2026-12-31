using System;
using UnturnedMapFuser.Models.Enums;

namespace UnturnedMapFuser.Models.Configs
{
    public class OutputMapConfig
    {
        public string Path { get; set; }
        /// <summary>By default read from Level.dat, or the smallest size that fits all maps if the output map is new</summary>
        public EMapSize? Size { get; set; }
        /// <summary>Meters from the edges between maps where the terrain is smoothed. 0 keeps the terrain as it is</summary>
        public int BlendDistance { get; set; }
        /// <summary>
        /// Name or path of the map to take the lighting and weather from. They are replaced also when the output map already has them.
        /// By default they are from the first map, and only for a new output map
        /// </summary>
        public string LightingFrom { get; set; }

        public bool IsLightingFrom(CopyMapConfig map)
        {
            return !string.IsNullOrWhiteSpace(LightingFrom)
                && (string.Equals(LightingFrom, map.Name, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(System.IO.Path.TrimEndingDirectorySeparator(LightingFrom), System.IO.Path.TrimEndingDirectorySeparator(map.Path), StringComparison.OrdinalIgnoreCase));
        }
    }
}
