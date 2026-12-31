using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Net.Mime;
using System.Reflection.Metadata;
using System.Text;
using System.Threading.Tasks;
using UnturnedMapFuser.Models.Contents.Navigations;
using UnturnedMapFuser.Helpers;
using UnturnedMapFuser.Unturned;
using UnturnedMapFuser.Unturned.Unity;

namespace UnturnedMapFuser.Models.Contents
{
    public class NavigationsDataContent
    {
        public byte SaveDataNavigationVersion { get; set; }
        public Vector3 ForcedBoundsCenter { get; set; }
        public Vector3 ForcedBoundsSize { get; set; }
        public byte TileXCount { get; set; }
        public byte TileZCount { get; set; }

        public NavmeshTileData[] NavmeshTiles { get; set; }

        /// <summary>Vertices are integers in world space, in millimeters</summary>
        private const int VertexPrecision = 1000;

        /// <summary>Width of a navmesh tile, 128 cells of 0.1 m. Unturned uses the same one for every navmesh</summary>
        private const float TileSize = 12.8f;

        public void Rotate(MapRotation rotation)
        {
            if (rotation.IsNone)
            {
                return;
            }

            // Tiles start in the bottom left corner of the bounds and the last ones can reach over the other side.
            // Turn the whole grid of tiles instead of the bounds, so the tiles start in the corner again
            float startX = ForcedBoundsCenter.x - ForcedBoundsSize.x / 2;
            float startZ = ForcedBoundsCenter.z - ForcedBoundsSize.z / 2;
            (float x1, float z1) = rotation.RotatePoint(startX, startZ);
            (float x2, float z2) = rotation.RotatePoint(startX + TileXCount * TileSize, startZ + TileZCount * TileSize);
            ForcedBoundsCenter = new Vector3((x1 + x2) / 2, ForcedBoundsCenter.y, (z1 + z2) / 2);
            ForcedBoundsSize = new Vector3(Math.Abs(x2 - x1), ForcedBoundsSize.y, Math.Abs(z2 - z1));

            (int tileXCount, int tileZCount) = rotation.RotateSize((int)TileXCount, (int)TileZCount);
            NavmeshTileData[] tiles = new NavmeshTileData[NavmeshTiles.Length];
            for (int z = 0; z < TileZCount; z++)
            {
                for (int x = 0; x < TileXCount; x++)
                {
                    // Tiles on the negative side are moved back, so the first one is 0, 0 again
                    (int targetX, int targetZ) = rotation.RotateTile(x, z);
                    targetX += targetX < 0 ? tileXCount : 0;
                    targetZ += targetZ < 0 ? tileZCount : 0;
                    tiles[targetX + targetZ * tileXCount] = NavmeshTiles[x + z * TileXCount];
                }
            }

            NavmeshTiles = tiles;
            TileXCount = (byte)tileXCount;
            TileZCount = (byte)tileZCount;

            foreach (NavmeshTileVertData vert in NavmeshTiles.SelectMany(x => x.Verts))
            {
                (vert.X, vert.Z) = rotation.RotatePoint(vert.X, vert.Z);
            }
        }

        /// <param name="getHeight">How much to raise a position in the output map, in meters</param>
        public void ApplyPositionShift(int shiftX, int shiftZ, Func<float, float, float> getHeight)
        {
            ForcedBoundsCenter.x += shiftX;
            ForcedBoundsCenter.z += shiftZ;
            ForcedBoundsCenter.y += getHeight(ForcedBoundsCenter.x, ForcedBoundsCenter.z);

            foreach (NavmeshTileVertData vert in NavmeshTiles.SelectMany(x => x.Verts))
            {
                vert.X += shiftX * VertexPrecision;
                vert.Z += shiftZ * VertexPrecision;
                vert.Y += (int)MathF.Round(getHeight((float)vert.X / VertexPrecision, (float)vert.Z / VertexPrecision) * VertexPrecision);
            }
        }

        public void SaveToFile(string fileNamePath)
        {
            River river = new(fileNamePath);

            river.writeByte(SaveDataNavigationVersion);
            river.writeSingleVector3(ForcedBoundsCenter);
            river.writeSingleVector3(ForcedBoundsSize);
            river.writeByte(TileXCount);
            river.writeByte(TileZCount);

            for (int i = 0; i < TileZCount; i++)
            {
                for (int j = 0; j < TileXCount; j++)
                {
                    int index = j + i * TileXCount;
                    NavmeshTileData navmeshTile = NavmeshTiles[index];

                    river.writeUInt16(navmeshTile.TrisCount);
                    for (int k = 0; k < navmeshTile.TrisCount; k++)
                    {
                        river.writeUInt16(navmeshTile.Tris[k]);
                    }
                    river.writeUInt16(navmeshTile.VertsCount);
                    for (int l = 0; l < navmeshTile.VertsCount; l++)
                    {
                        NavmeshTileVertData navmeshTileVert = navmeshTile.Verts[l];
                        river.writeInt32(navmeshTileVert.X);
                        river.writeInt32(navmeshTileVert.Y);
                        river.writeInt32(navmeshTileVert.Z);
                    }
                }
            }

            river.closeRiver();
        }

        public static NavigationsDataContent FromFile(string fileNamePath)
        {
            River river = River.OpenRead(fileNamePath);

            NavigationsDataContent content = new();

            content.SaveDataNavigationVersion = river.readByte();
            SaveDataVersions.EnsureSupported(fileNamePath, content.SaveDataNavigationVersion, 1);
            content.ForcedBoundsCenter = river.readSingleVector3();
            content.ForcedBoundsSize = river.readSingleVector3();
            content.TileXCount = river.readByte();
            content.TileZCount = river.readByte();

            content.NavmeshTiles = new NavmeshTileData[content.TileXCount * content.TileZCount];

            for (int i = 0; i < content.TileZCount; i++)
            {
                for (int j = 0; j < content.TileXCount; j++)
                {
                    NavmeshTileData navmeshTile = new();

                    int index = j + i * content.TileXCount;

                    content.NavmeshTiles[index] = navmeshTile;

                    navmeshTile.TrisCount = river.readUInt16();
                    navmeshTile.Tris = new ushort[navmeshTile.TrisCount];
                    for (int k = 0; k < navmeshTile.TrisCount; k++)
                    {
                        navmeshTile.Tris[k] = river.readUInt16(); 
                    }

                    navmeshTile.VertsCount = river.readUInt16();
                    navmeshTile.Verts = new NavmeshTileVertData[navmeshTile.VertsCount];
                    for (int l = 0; l < navmeshTile.VertsCount; l++)
                    {
                        NavmeshTileVertData navmeshTileVert = new();
                        navmeshTileVert.X = river.readInt32();
                        navmeshTileVert.Y = river.readInt32();
                        navmeshTileVert.Z = river.readInt32();

                        navmeshTile.Verts[l] = navmeshTileVert;
                    }
                }
            }

            river.closeRiver();
            return content;
        }
    }
}
