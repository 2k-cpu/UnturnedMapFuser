using System;
using System.Collections.Generic;
using System.Linq;
using UnturnedMapFuser.Models.Enums;
using UnturnedMapFuser.Unturned.Unity;

namespace UnturnedMapFuser.Helpers
{
    public class TilesHelper
    {
        private static Dictionary<EMapSize, int[]> MapTiles = new()
        {
            { EMapSize.Tiny, new int[] { -1, 0 } },
            { EMapSize.Small, new int[] { -1, 0 } },
            { EMapSize.Medium, new int[] { -1, 0 } },
            { EMapSize.Large, new int[] { -2, -1, 0, 1 } },
            { EMapSize.Insane, new int[] { -4, -3, -2, -1, 0, 1, 2, 3 } }
        };

        /// <summary>Number of landscape tiles in one row of the playable area</summary>
        public static int GetTilesCount(EMapSize mapSize) => MapTiles[mapSize].Length;

        public static int TileToIndex(int tile, EMapSize mapSize)
        {
            return mapSize switch
            {
                EMapSize.Tiny => tile + 1,
                EMapSize.Small => tile + 1,
                EMapSize.Medium => tile + 1,
                EMapSize.Large => tile + 2,
                EMapSize.Insane => tile + 4,                
                _ => throw new NotSupportedException($"{mapSize} map size is not supported")
            };
        }

        public static int IndexToTile(int index, EMapSize mapSize)
        {
            return mapSize switch
            {
                EMapSize.Tiny => index - 1,
                EMapSize.Small => index - 1,
                EMapSize.Medium => index - 1,
                EMapSize.Large => index - 2,
                EMapSize.Insane => index - 4,
                _ => throw new NotSupportedException($"{mapSize} map size not supported")
            };
        }

        public static int TileToShift(int tile, EMapSize mapSize)
        {
            return mapSize switch
            {
                EMapSize.Tiny => tile - 1,
                EMapSize.Small => tile - 1,
                EMapSize.Medium => tile - 1,
                EMapSize.Large => tile - 2,
                EMapSize.Insane => tile - 4,
                _ => throw new NotSupportedException($"{mapSize} map size not supported")
            };
        }

        public static bool IsBorder(int tileX, int tileY, EMapSize mapSize)
        {
            if (!MapTiles[mapSize].Contains(tileX))
            {
                return true;
            }

            if (!MapTiles[mapSize].Contains(tileY))
            {
                return true;
            }

            return false;
        }

        public static bool IsBorder(Vector3 position, EMapSize mapSize)
        {
            int min = MapTiles[mapSize].Min() * 1024;
            int max = (MapTiles[mapSize].Max() + 1) * 1024;

            if (position.z > max || position.z < min)
                return true;
            if (position.x > max || position.x < min)
                return true;

            return false;
        }
    }
}
