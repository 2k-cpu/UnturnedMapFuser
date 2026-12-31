using System;
using UnturnedMapFuser.Unturned.Unity;

namespace UnturnedMapFuser.Helpers
{
    /// <summary>
    /// Turns a map clockwise, as seen from above, in steps of 90 degrees around its center, which is at 0, 0.
    /// One step moves what is in the north (+z) to the east (+x).
    /// </summary>
    public class MapRotation
    {
        private static readonly float Sqrt2Half = MathF.Sqrt(0.5f);

        private readonly int steps;

        public MapRotation(int degrees)
        {
            if (!IsValid(degrees))
            {
                throw new ArgumentException($"{degrees} is not a multiple of 90", nameof(degrees));
            }

            steps = (degrees / 90 % 4 + 4) % 4;
        }

        public static bool IsValid(int degrees) => degrees % 90 == 0;

        public int Degrees => steps * 90;
        public bool IsNone => steps == 0;

        /// <summary>True when the width (x) and length (z) of an area are swapped</summary>
        private bool SwapsAxes => steps % 2 == 1;

        /// <summary>Works for positions and for directions</summary>
        public (float X, float Z) RotatePoint(float x, float z)
        {
            // 0 - x instead of -x, so there is no negative zero
            return steps switch
            {
                1 => (z, 0 - x),
                2 => (0 - x, 0 - z),
                3 => (0 - z, x),
                _ => (x, z)
            };
        }

        public (int X, int Z) RotatePoint(int x, int z)
        {
            return steps switch
            {
                1 => (z, -x),
                2 => (-x, -z),
                3 => (-z, x),
                _ => (x, z)
            };
        }

        public void RotatePoint(Vector3 point)
        {
            (point.x, point.z) = RotatePoint(point.x, point.z);
        }

        /// <summary>For tiles where tile 0 is between 0 and 1, and tile -1 between -1 and 0</summary>
        public (int X, int Y) RotateTile(int x, int y)
        {
            return steps switch
            {
                1 => (y, -x - 1),
                2 => (-x - 1, -y - 1),
                3 => (-y - 1, x),
                _ => (x, y)
            };
        }

        public (T Width, T Length) RotateSize<T>(T width, T length) => SwapsAxes ? (length, width) : (width, length);

        public void RotateSize(Vector3 size)
        {
            (size.x, size.z) = RotateSize(size.x, size.z);
        }

        /// <summary>Unity applies the Y angle last, so turning around the Y axis only changes that angle</summary>
        public void RotateAngles(EulerAngles angles)
        {
            if (!IsNone)
            {
                angles.y = (angles.y + Degrees) % 360f;
            }
        }

        /// <summary>Spawnpoints save the angle divided by 2</summary>
        public byte RotateHalfAngle(byte angle) => IsNone ? angle : (byte)((angle + Degrees / 2) % 180);

        public (float X, float Y, float Z, float W) RotateQuaternion(float x, float y, float z, float w)
        {
            // Rotation around the Y axis, multiplied by the original one
            (float sin, float cos) = steps switch
            {
                1 => (Sqrt2Half, Sqrt2Half),
                2 => (1f, 0f),
                3 => (Sqrt2Half, -Sqrt2Half),
                _ => (0f, 1f)
            };

            return (cos * x + sin * z, cos * y + sin * w, cos * z - sin * x, cos * w - sin * y);
        }

        /// <summary>Turns a square grid saved row by row, where rows go north (+z) and columns go east (+x)</summary>
        public void RotateGrid(int size, Action<int, int> copyCell)
        {
            int last = size - 1;
            for (int row = 0; row < size; row++)
            {
                for (int column = 0; column < size; column++)
                {
                    (int targetColumn, int targetRow) = steps switch
                    {
                        1 => (row, last - column),
                        2 => (last - column, last - row),
                        3 => (last - row, column),
                        _ => (column, row)
                    };
                    copyCell(row * size + column, targetRow * size + targetColumn);
                }
            }
        }
    }
}
