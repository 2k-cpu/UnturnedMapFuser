using System;
using System.Collections.Generic;
using UnturnedMapFuser.Helpers;
using UnturnedMapFuser.Models;
using UnturnedMapFuser.Models.Configs;
using UnturnedMapFuser.Models.Contents.Flags;
using UnturnedMapFuser.Models.Enums;
using UnturnedMapFuser.Unturned.Unity;

namespace UnturnedMapFuser.Services
{
    public partial class CopyMap
    {
        private readonly CopyMapConfig config;
        private readonly OutputMap outputMap;

        public Guid Identifier { get; private set; }

        public CopyMap(CopyMapConfig config, OutputMap outputMap)
        {
            Identifier = Guid.NewGuid();
            this.config = config;
            this.outputMap = outputMap;
            Rotation = new MapRotation(config.Rotation);
        }

        public CopyMapConfig Config => config;

        public MapRotation Rotation { get; }

        public int ShiftX => config.ShiftX.Value;
        public int ShiftY => config.ShiftY.Value;

        private Coordinate StartCoordinate => config.StartCoordinate;

        public bool IsOriginalPositionBypassed(Vector3 position)
        {
            if (!ShouldIncludePosition(position))
            {
                return true;
            }

            if (config.BypassTiles == null)
            {
                return false;
            }

            foreach (Coordinate coordinate in config.BypassTiles)
            {
                int shiftX = TilesHelper.TileToShift(coordinate.X, config.Size.Value);
                int shiftY = TilesHelper.TileToShift(coordinate.Y, config.Size.Value);
                int xMin = shiftX * 1024;
                int xMax = (shiftX + 1) * 1024;
                int yMin = shiftY * 1024;
                int yMax = (shiftY + 1) * 1024;

                if ((xMin <= position.x && xMax >= position.x) && (yMin <= position.z && yMax >= position.z))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Moves a position from the original map to the output map</summary>
        /// <param name="followGround">Also move it with the ground that was smoothed near the edge of the map</param>
        public void TransformPosition(Vector3 position, bool followGround = true)
        {
            Rotation.RotatePoint(position);
            position.x += ShiftX;
            position.z += ShiftY;
            position.y += config.Height + (followGround ? GetGroundChange(position.x, position.z) : 0);
        }

        /// <summary>How much the ground moved up at a position in the output map because of smoothing, in meters</summary>
        public float GetGroundChange(float x, float z) => outputMap.GetGroundChange(this, x, z);

        public byte MaterialShift { get; set; } = 0;

        // This doesn't work because there cannot be more than 10 materials (in the Roads.unity3d file) on one map
        public byte GetShiftedMaterialId(byte material)
        {
            return (byte)(material + MaterialShift);
        }

        public byte ZombieTypeShift { get; set; } = 0;

        public byte GetShiftedZombieType(byte zombieType)
        {
            return (byte)(zombieType + ZombieTypeShift);
        }

        public byte ItemTypeShift { get; set; } = 0;

        public byte GetShiftedItemType(byte itemType)
        {
            return (byte)(itemType + ItemTypeShift);
        }

        // Used and necessary for NavigationsDataMergeTool
        public List<FlagData> Flags { get; set; }
        // Index of the first flag of this map in the output map
        public int FlagsStartIndex { get; set; }

        // Indexes of flags that were copied to the output map. Bounds have to match the flags one to one
        public List<int> IncludedFlags { get; set; }

        public bool ShouldIncludePosition(Vector3 position) 
        {
            return config.WithBorders || !TilesHelper.IsBorder(position, config.Size.Value);
        }

        public bool IsOutputMapBorder(Vector3 position)
        {
            return TilesHelper.IsBorder(position, outputMap.Size);
        }
    }
}
