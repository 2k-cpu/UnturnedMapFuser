# UnturnedMapFuser

[![Build](https://github.com/2k-cpu/UnturnedMapFuser/actions/workflows/build.yml/badge.svg)](https://github.com/2k-cpu/UnturnedMapFuser/actions/workflows/build.yml)

UnturnedMapFuser merges multiple [Unturned](https://store.steampowered.com/app/304930/Unturned/) maps into one big map. You place the maps on a grid, and it moves the terrain, objects, roads, spawns and everything else there.

It supports the map formats of **Unturned 3.26.3.17**, and maps saved by older versions. It was previously called Unturned Map Merge Tool.

![UnturnedMapFuser with four maps placed on the grid](docs/app.png)

*The map images here are placeholders. The app shows the real images of your maps.*

## Quick start

1. Download `UnturnedMapFuser.exe` from [Releases](https://github.com/2k-cpu/UnturnedMapFuser/releases) and put it in its own folder.
2. Double-click it. The app opens in your browser and finds your Unturned and Workshop maps by itself.
3. Click the maps you want to merge, and drag them where you want them on the grid. **Turn left** and **Turn right** turn a map in steps of 90 degrees.
4. Give the new map a name and click **Merge maps**.
5. Open the new map in the Unturned editor and [finish it](#finish-the-map-in-the-editor).

Your original maps are never changed. If you merge into the same name again, the previous version is moved to the `backups` folder. Your layout is remembered for the next time.

### Customize the merge

Select a map on the grid to change these for it:

* **Height** raises or lowers the map with everything on it. **Match ground** lines it up with the maps that touch it, and **Match sea** lines up its sea with the sea of another map.
* **Squares to copy** crops the map. Click a square to leave it out. The rest can be moved right up to the edge of the grid.
* **What to copy** leaves out parts of the map, for example its loot, roads or water. Without its terrain, a map only adds its objects and spawns to the map below it.

These are for the whole merged map, at the top:

* **Smooth edges** removes the cliffs where maps meet. Objects, trees, roads, grass and spawns near the edge move with the ground. Volumes like water and safezones stay at their height.
* **Lighting and weather** picks the map they come from. The sea level of maps without water volumes and the weather settings in `Config.json` come with them. A picked map also replaces the lighting of a map you merged before, while **From the first map** keeps it.
* **Layouts** saves what is on the grid under a name, so you can work on more than one project. They are in the `layouts` folder, and each one also works as a config for the command line.

The app runs only on your computer and nothing is uploaded. Windows may warn you about the file because it is not signed. If it does, click **More info** and then **Run anyway**.

## Command line

You can also merge without the app, for example in a script:

```
UnturnedMapFuser config.json [--check] [--debug-json]
```

If the config does not exist, an example is created. The app saves its layout to `config.json` too, so you can start there.

| Option | Description |
| --- | --- |
| `--check` | Check the config and show the layout without merging |
| `--debug-json` | Write everything that was read and saved to JSON files in the `debug` folder |

### Placing maps

The output map is a grid of 1024 m tiles, and `StartCoordinate` is the tile where the **bottom left corner** of a map goes. `X` goes from left to right and `Y` from bottom to top, both starting at 0.

| Map size | Tiles |
| --- | --- |
| Tiny, Small, Medium | 2 x 2 |
| Large | 4 x 4 |
| Insane | 8 x 8 |

This is an Insane map with four maps placed on it. The start coordinates are in red:

![Example layout of an Insane map](docs/layout.jpg)

### Config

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
| `Rotation` | `0` | Degrees to turn the map clockwise: `0`, `90`, `180` or `270` |
| `WithBorders` | `false` | Also copy what is outside of the playable area |
| `BypassTiles` | None | Tiles of this map to leave out, like `[{ "X": 0, "Y": 1 }]`. Count them before the map is turned |
| `Height` | `0` | Meters to raise the map, or to lower it when negative. Up to 500 |
| `LeaveOut` | None | Parts that are not copied, like `["Loot", "Roads"]`. They are listed below |
| `IgnoreAirdropNodes`, `IgnoreArenaNodes` | `false` | Older way to leave out `Airdrops` and `Arenas` |
| `ShiftX`, `ShiftY` | From `StartCoordinate` | Position shift in meters. You don't need to set it |

`LeaveOut` can have `Terrain`, `Foliage`, `Objects`, `Trees`, `Roads`, `Loot`, `Zombies`, `Navigation`, `Vehicles`, `Animals`, `PlayerSpawns`, `Water`, `Zones`, `Locations`, `Airdrops` and `Arenas`. Foliage is never copied without the terrain, and zombies only spawn where there is navigation.

**Output map**

| Setting | Default | Description |
| --- | --- | --- |
| `Path` | | Folder of the merged map. A new map is created if it does not exist |
| `Size` | From `Level.dat`, or the smallest that fits | Size of the merged map |
| `BlendDistance` | `0` | Meters from the edges between maps where the terrain is smoothed, up to 256. The app starts with 64 |
| `LightingFrom` | First map, if the output map has none | Name or path of the map that the lighting and weather come from |

If maps overlap, the terrain and foliage come from the one that is later in the config, but objects and spawns come from both.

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

* **Lighting and road textures** come from one map, because a map can have only one set. You can choose the map for the lighting. The road textures are from the first map whose roads are copied. Roads that use a road asset keep their look.
* **Map settings** like water and weather come from the same map as the lighting. If it has a `Config.json`, they are copied to the `Config.json` of the merged map. Add credits, trains and loadouts there yourself.
* **Water:** if more than one map has sea level water, keep only one of the volumes. UnturnedMapFuser warns you about it.
* **Edges:** check the ground, buildings and roads where maps meet. Smoothing changes the heights, but not the ground textures. Bake navigation again if zombies should walk across.
* **Turned maps:** the sun and the compass are the same for the whole merged map, so they don't turn with it.
* **Chart and satellite images** of the map have to be created again.

## Troubleshooting

* **The merged map is flat.** Version 1.0.0 had this problem. Merge again with a newer version into the same name.
* **"The terrain is saved in an old format".** Open that map in the Unturned editor, save it and try again.
* **Trees or foliage are missing or look different.** The map was probably saved by an old version of Unturned. Open and save it in the editor, then merge again.
* **"this tool supports up to..."** The map was saved by a newer version of Unturned with a format UnturnedMapFuser does not know yet. The output map was not changed.
* **UnturnedMapFuser did not find your maps.** Open "Add maps from another folder" and paste the path of the Unturned folder.
* **Something else.** The details are in `log.txt`, next to `UnturnedMapFuser.exe`.

## Build from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```
dotnet test
dotnet publish UnturnedMapFuser -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
```

To publish a new release, raise `<Version>` in `UnturnedMapFuser/UnturnedMapFuser.csproj`, update `docs/release-notes.md` and merge to `master`. GitHub builds the app and publishes it.

## Maps made with this tool

* [Triple Classic (Peyukton)](https://steamcommunity.com/sharedfiles/filedetails/?id=2867004062) by [adLay](https://steamcommunity.com/profiles/76561199059647240)
* [AMIO (All Maps in One)](https://steamcommunity.com/workshop/filedetails/?id=2877846948) by [landsQuid](https://steamcommunity.com/id/BearFlewOverTheOcean)
* [Trilogy (Triple Classic Remastered)](https://steamcommunity.com/sharedfiles/filedetails/?id=2876376295) by [landsQuid](https://steamcommunity.com/id/BearFlewOverTheOcean)
* [Anomaly](https://steamcommunity.com/workshop/filedetails/?id=2880116065) by [landsQuid](https://steamcommunity.com/id/BearFlewOverTheOcean)

## License

[MIT](LICENSE). Originally created by Restore Monarchy.
