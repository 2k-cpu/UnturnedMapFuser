using UnturnedMapFuser.Unturned.Unity;

namespace UnturnedMapFuser.Unturned
{
    public class Regions
    {
        public static readonly byte WORLD_SIZE = 64;
        public static readonly byte REGION_SIZE = 128;

        /// <summary>Position of the region in lists that have all regions in the order they are saved</summary>
        public static int GetIndex(byte x, byte y) => x * WORLD_SIZE + y;

        public static bool tryGetCoordinate(Vector3 point, out byte x, out byte y)
        {
            x = byte.MaxValue;
            y = byte.MaxValue;
            if (Regions.checkSafe(point))
            {
                x = (byte)((point.x + 4096f) / (float)Regions.REGION_SIZE);
                y = (byte)((point.z + 4096f) / (float)Regions.REGION_SIZE);
                return true;
            }
            return false;
        }

        public static bool checkSafe(Vector3 point)
        {
            return point.x >= -4096f && point.z >= -4096f && point.x < 4096f && point.z < 4096f;
        }
    }
}
