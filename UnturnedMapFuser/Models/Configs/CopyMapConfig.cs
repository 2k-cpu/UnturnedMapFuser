using UnturnedMapFuser.Models.Enums;

namespace UnturnedMapFuser.Models.Configs
{
    public class CopyMapConfig
    {
        /// <summary>Used only in the log. Name of the map directory by default</summary>
        public string Name { get; set; }
        public string Path { get; set; }
        /// <summary>Read from Level.dat of the map by default</summary>
        public EMapSize? Size { get; set; }
        /// <summary>Also copy what is outside of the playable area</summary>
        public bool WithBorders { get; set; }
        /// <summary>Tile of the output map where the bottom left tile of this map goes</summary>
        public Coordinate StartCoordinate { get; set; }
        /// <summary>Degrees to turn the map clockwise, in steps of 90</summary>
        public int Rotation { get; set; }
        /// <summary>Position shift in meters. Calculated from the start coordinate by default</summary>
        public int? ShiftX { get; set; }
        public int? ShiftY { get; set; }
        public bool IgnoreAirdropNodes { get; set; }
        public bool IgnoreArenaNodes { get; set; }
        /// <summary>Tiles of this map that should not be copied. Tiles are counted before the map is turned</summary>
        public Coordinate[] BypassTiles { get; set; }
    }
}
