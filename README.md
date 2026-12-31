# MapFuse

[![Build](https://github.com/2k-cpu/unturnedmapmergetool/actions/workflows/build.yml/badge.svg)](https://github.com/2k-cpu/unturnedmapmergetool/actions/workflows/build.yml)

MapFuse merges multiple [Unturned](https://store.steampowered.com/app/304930/Unturned/) maps into one big map. You choose where each map goes, and it moves the terrain, objects, roads, spawns and everything else there.

It supports the map formats of **Unturned 3.26.3.17**, and maps saved by older versions. It was previously called Unturned Map Merge Tool.

## Quick start

1. Download `MapFuse.exe` from [Releases](https://github.com/2k-cpu/unturnedmapmergetool/releases) and put it in its own folder. If there is no release yet, [build it from source](#build-from-source).
2. Run it once. It creates an example `config.json` next to it.
3. Edit `config.json`: set the paths of your maps and where each one goes. See [Placing maps](#placing-maps).
4. Run `MapFuse.exe --check` to see the layout without changing anything:

   ```
   3 | B B C C
   2 | B B C C
   1 | . A A .
   0 | . A A .
     +--------
       0 1 2 3
   A = PEI (Medium)
   B = Washington (Medium)
   C = Yukon (Medium)
   ```

5. Run `MapFuse.exe` to merge, then open the new map in the Unturned editor and [finish it](#finish-the-map-in-the-editor).

Your original maps are never changed. If the output map already exists, the files that get replaced are moved to the `backups` folder first.

## Placing maps

The output map is a grid of 1024 m tiles, and `StartCoordinate` is the tile where the **bottom left corner** of a map goes. `X` goes from left to right and `Y` from bottom to top, both starting at 0.

| Map size | Tiles |
| --- | --- |
| Tiny, Small, Medium | 2 x 2 |
| Large | 4 x 4 |
| Insane | 8 x 8 |

This is an Insane map with four maps placed on it. The start coordinates are in red:

![Example layout of an Insane map](docs/layout.jpg)

## Config

```json
{
  "Maps": [
    {
      "Path": "C:\\Program Files (x86)\\Steam\\steamapps\\common\\Unturned\\Maps\\PEI",
      "StartCoordinate": { "X": 1, "Y": 0 }
    },
    {
      "Path": "C:\\Program Files (x86)\\Steam\\steamapps\\common\\Unturned\\Maps\\Washington",
      "StartCoordinate": { "X": 0, "Y": 2 }
    }
  ],
  "OutputMap": {
    "Path": "C:\\Program Files (x86)\\Steam\\steamapps\\common\\Unturned\\Maps\\MergedMaps"
  }
}
```

Only the paths and start coordinates are required. Use double backslashes in paths.

**Each map**

| Setting | Default | Description |
| --- | --- | --- |
| `Path` | | Folder of the map |
| `StartCoordinate` | | Where the map goes, see above |
| `Name` | Folder name | Name shown in the log |
| `Size` | From `Level.dat` | `Tiny`, `Small`, `Medium`, `Large` or `Insane` |
| `WithBorders` | `false` | Also copy what is outside of the playable area |
| `BypassTiles` | None | Tiles of this map to leave out, like `[{ "X": 0, "Y": 1 }]` |
| `IgnoreAirdropNodes` | `false` | Leave out airdrops |
| `IgnoreArenaNodes` | `false` | Leave out arena circles |
| `ShiftX`, `ShiftY` | From `StartCoordinate` | Position shift in meters. You don't need to set it |

**Output map**

| Setting | Default | Description |
| --- | --- | --- |
| `Path` | | Folder of the merged map. A new map is created if it does not exist |
| `Size` | From `Level.dat`, or the smallest that fits | Size of the merged map |

If maps overlap, the terrain and foliage come from the one that is later in the config, but objects and spawns come from both.

## Command line

```
MapFuse [config.json] [--check] [--debug-json] [--help]
```

| Option | Description |
| --- | --- |
| `--check` | Check the config and show the layout without merging |
| `--debug-json` | Write everything that was read and saved to JSON files in the `debug` folder |

## What gets merged

| | |
| --- | --- |
| Terrain | Heights, materials and holes |
| Foliage | Baked grass, flowers and pebbles |
| Objects | Objects with their material and culling settings, trees, buildables |
| Roads | Roads and their settings |
| Navigation | Flags, bounds and baked navmeshes |
| Spawns | Items, vehicles, animals, zombies and players, with their tables |
| Volumes and nodes | Water, safezones, deadzones, arenas, locations, airdrops and all other volumes |

## Finish the map in the editor

* **Lighting and road textures** come from the first map that has them, because a map can have only one set. Roads that use a road asset keep their look.
* **Water:** if more than one map has sea level water, keep only one of the volumes. MapFuse warns you about it.
* **Edges:** smooth the terrain where maps meet, and bake navigation again if zombies should walk across.
* **Chart and satellite images** of the map have to be created again.

## Troubleshooting

* **Terrain, trees or foliage are missing or look different.** The map was probably saved by an old version of Unturned. Open and save it in the editor, then merge again.
* **"this tool supports up to..."** The map was saved by a newer version of Unturned with a format MapFuse does not know yet. The output map was not changed.
* **Something else.** Everything is in `log.txt`, attach it when you [open an issue](https://github.com/2k-cpu/unturnedmapmergetool/issues).

## Build from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```
dotnet test
dotnet publish MapFuse -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
```

## Maps made with this tool

* [Triple Classic (Peyukton)](https://steamcommunity.com/sharedfiles/filedetails/?id=2867004062) by [adLay](https://steamcommunity.com/profiles/76561199059647240)
* [AMIO (All Maps in One)](https://steamcommunity.com/workshop/filedetails/?id=2877846948) by [landsQuid](https://steamcommunity.com/id/BearFlewOverTheOcean)
* [Trilogy (Triple Classic Remastered)](https://steamcommunity.com/sharedfiles/filedetails/?id=2876376295) by [landsQuid](https://steamcommunity.com/id/BearFlewOverTheOcean)
* [Anomaly](https://steamcommunity.com/workshop/filedetails/?id=2880116065) by [landsQuid](https://steamcommunity.com/id/BearFlewOverTheOcean)

## License

[MIT](LICENSE). Originally created by Restore Monarchy.
