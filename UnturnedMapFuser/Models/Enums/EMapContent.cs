namespace UnturnedMapFuser.Models.Enums
{
    /// <summary>Parts of a map that can be left out. The names are used in the config</summary>
    public enum EMapContent
    {
        /// <summary>Heights, materials and holes</summary>
        Terrain,
        /// <summary>Baked grass, flowers and pebbles. It stands on the terrain, so it's never copied without it</summary>
        Foliage,
        /// <summary>Objects and buildables</summary>
        Objects,
        Trees,
        Roads,
        /// <summary>Item spawns</summary>
        Loot,
        Zombies,
        /// <summary>Flags, bounds and navmeshes. Zombies only spawn where there is one</summary>
        Navigation,
        Vehicles,
        Animals,
        PlayerSpawns,
        Water,
        /// <summary>Safezones, deadzones, and all volumes and nodes that don't have their own name here</summary>
        Zones,
        Locations,
        Airdrops,
        Arenas
    }
}
