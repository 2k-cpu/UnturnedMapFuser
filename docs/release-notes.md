Merges multiple Unturned maps into one big map. Supports the map formats of Unturned 3.26.3.17 and maps saved by older versions.

**Fixed in 1.0.1**
- The terrain of merged maps was missing, because Unturned replaced it with a flat one. To repair a map, merge it again into the same name.
- Water and weather settings are now copied to the merged map.
- Maps with terrain in the old format are refused with an explanation, instead of being merged without terrain.

**How to use it**
1. Download `UnturnedMapFuser.exe` below and put it in its own folder.
2. Double-click it. Windows may warn you because the file is not signed. If it does, click **More info** and then **Run anyway**.
3. Place your maps on the grid and click **Merge maps**.
4. Open the new map in the Unturned editor and check it. The README lists what to finish there.

**What it does**
- Finds your Unturned and Workshop maps by itself.
- Merges terrain, objects, trees, roads, spawns, volumes, foliage and baked navigation.
- Never changes your original maps, and backs up a merged map before replacing it.

**Please note:** the terrain fix is based on how the game loads maps and has not been confirmed in the game yet. Check the result in the editor before you build on it.
