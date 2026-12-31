using Serilog;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using UnturnedMapFuser.Helpers;

namespace UnturnedMapFuser.Services
{
    /// <summary>
    /// Removes the cliffs where the terrain of two maps meets. Both sides meet in the middle of their heights,
    /// and the change fades out with the distance from the edge.
    /// </summary>
    public static class EdgeBlender
    {
        /// <summary>Point on an edge between maps, in heightmap cells from the center of the output map</summary>
        private readonly record struct EdgePoint(int X, int Z, float Change, ushort Target);

        /// <param name="distance">How far from the edge the terrain changes, in meters</param>
        public static void Blend(OutputMap outputMap, int distance)
        {
            Dictionary<(int X, int Y), ushort[]> tiles = new();
            foreach ((int x, int y) in outputMap.LandscapeOwners.Keys)
            {
                string path = GetPath(outputMap, x, y);
                if (File.Exists(path))
                {
                    tiles[(x, y)] = HeightmapFile.Decode(File.ReadAllBytes(path));
                }
            }

            float radius = (float)distance / HeightmapFile.CellSize;
            Dictionary<CopyMap, List<EdgePoint>> edges = FindEdges(outputMap, tiles, radius);
            if (edges.Count == 0)
            {
                return;
            }

            foreach (((int x, int y), ushort[] heights) in tiles)
            {
                int startX = x * HeightmapFile.Cells, startZ = y * HeightmapFile.Cells;
                if (!edges.TryGetValue(outputMap.LandscapeOwners[(x, y)], out List<EdgePoint> mapEdges))
                {
                    continue;
                }

                EdgePoint[] nearby = mapEdges.Where(p => p.X > startX - radius && p.X < startX + HeightmapFile.Cells + radius
                    && p.Z > startZ - radius && p.Z < startZ + HeightmapFile.Cells + radius).ToArray();
                if (nearby.Length == 0)
                {
                    continue;
                }

                float[] changes = new float[heights.Length];
                Parallel.For(0, HeightmapFile.Resolution, row =>
                {
                    EdgePoint[] rowEdges = nearby.Where(p => Math.Abs(p.Z - startZ - row) < radius).ToArray();
                    for (int column = 0; column < HeightmapFile.Resolution && rowEdges.Length > 0; column++)
                    {
                        int index = row * HeightmapFile.Resolution + column;
                        ushort height = GetHeight(rowEdges, startX + column, startZ + row, radius, heights[index]);
                        changes[index] = (height - heights[index]) * HeightmapFile.MetersPerUnit;
                        heights[index] = height;
                    }
                });

                outputMap.GroundChanges[(x, y)] = changes;
                File.WriteAllBytes(GetPath(outputMap, x, y), HeightmapFile.Encode(heights));
            }

            Log.Information($"Smoothed the terrain up to {distance} m from the edges between maps");
        }

        private static string GetPath(OutputMap outputMap, int x, int y) => outputMap.CombinePath("Landscape", "Heightmaps", $"Tile_{x}_{y}_Source.heightmap");

        private static Dictionary<CopyMap, List<EdgePoint>> FindEdges(OutputMap outputMap, Dictionary<(int X, int Y), ushort[]> tiles, float radius)
        {
            // Every point on the border of a tile, with its height in each of the maps that have it
            Dictionary<(int X, int Z), Dictionary<CopyMap, ushort>> points = new();
            foreach (((int x, int y), ushort[] heights) in tiles)
            {
                CopyMap owner = outputMap.LandscapeOwners[(x, y)];
                for (int row = 0; row < HeightmapFile.Resolution; row++)
                {
                    int step = row is 0 or HeightmapFile.Cells ? 1 : HeightmapFile.Cells;
                    for (int column = 0; column < HeightmapFile.Resolution; column += step)
                    {
                        (int, int) position = (x * HeightmapFile.Cells + column, y * HeightmapFile.Cells + row);
                        if (!points.TryGetValue(position, out Dictionary<CopyMap, ushort> pointHeights))
                        {
                            points.Add(position, pointHeights = new());
                        }
                        pointHeights[owner] = heights[row * HeightmapFile.Resolution + column];
                    }
                }
            }

            Dictionary<CopyMap, List<EdgePoint>> edges = new();
            var corners = points.Where(p => p.Value.Count > 2).ToList();
            foreach (((int x, int z), Dictionary<CopyMap, ushort> pointHeights) in points.Where(p => p.Value.Count > 1))
            {
                double average = pointHeights.Values.Average(h => (double)h);
                // Where more than two maps meet, the middle is different than on the edges that lead there,
                // so the edges have to get closer to it on the way
                foreach (((int cornerX, int cornerZ), Dictionary<CopyMap, ushort> cornerHeights) in corners)
                {
                    float fade = Fade(Vector2.Distance(new(x, z), new(cornerX, cornerZ)), radius);
                    if (fade > 0 && pointHeights.Keys.All(cornerHeights.ContainsKey))
                    {
                        average += fade * (cornerHeights.Values.Average(h => (double)h) - pointHeights.Keys.Average(m => (double)cornerHeights[m]));
                    }
                }

                ushort target = HeightmapFile.Clamp(average);
                foreach ((CopyMap map, ushort height) in pointHeights)
                {
                    if (!edges.TryGetValue(map, out List<EdgePoint> mapEdges))
                    {
                        edges.Add(map, mapEdges = new());
                    }
                    mapEdges.Add(new EdgePoint(x, z, target - height, target));
                }
            }
            return edges;
        }

        // The change of the closest edge points, weighted by 1 / distance². The further from the edge, the more points
        // count about the same, so bumps on the edge don't become long ridges
        private static ushort GetHeight(EdgePoint[] edges, int x, int z, float radius, ushort height)
        {
            float maxSquared = radius * radius;
            float closest = maxSquared, sum = 0, weights = 0;

            foreach (EdgePoint edge in edges)
            {
                float squared = (float)(edge.X - x) * (edge.X - x) + (float)(edge.Z - z) * (edge.Z - z);
                if (squared == 0)
                {
                    return edge.Target;
                }

                if (squared < maxSquared)
                {
                    float weight = 1 / squared - 1 / maxSquared;
                    sum += edge.Change * weight;
                    weights += weight;
                    closest = Math.Min(closest, squared);
                }
            }

            if (weights <= 0)
            {
                return height;
            }

            // The edge is the middle of one slope from map to map. Each map has a half of it, so there is no step on the edge
            float fade = 2 * Fade(MathF.Sqrt(closest) + radius, 2 * radius);
            return HeightmapFile.Clamp(height + sum / weights * fade);
        }

        /// <summary>From 1 at no distance to 0 at the radius, without a sudden change at either end</summary>
        private static float Fade(float distance, float radius)
        {
            float value = Math.Max(0, 1 - distance / radius);
            return value * value * (3 - 2 * value);
        }
    }
}
