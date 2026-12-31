using UnturnedMapFuser.Models.Enums;

namespace UnturnedMapFuser.Models.Configs
{
    public class OutputMapConfig
    {
        public string Path { get; set; }
        /// <summary>By default read from Level.dat, or the smallest size that fits all maps if the output map is new</summary>
        public EMapSize? Size { get; set; }
    }
}
