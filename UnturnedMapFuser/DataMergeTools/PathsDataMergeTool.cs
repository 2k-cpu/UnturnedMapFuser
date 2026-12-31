using Serilog;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnturnedMapFuser.Abstractions;
using UnturnedMapFuser.Helpers;
using UnturnedMapFuser.Models;
using UnturnedMapFuser.Models.Contents;
using UnturnedMapFuser.Models.Contents.Objects;
using UnturnedMapFuser.Models.Contents.Paths;
using UnturnedMapFuser.Models.Contents.Trees;
using UnturnedMapFuser.Services;
using UnturnedMapFuser.Unturned;
using UnturnedMapFuser.Unturned.Unity;

namespace UnturnedMapFuser.DataMergeTools
{
    public class PathsDataMergeTool : DataMergeToolBase
    {
        private List<CopyMapData<PathsDataContent>> Data { get; set; } = new();

        public override void CombineAndSaveData(OutputMap outputMap)
        {
            byte saveDataVersion = 6;
            ushort count = (ushort)Data.Sum(x => x.Content.PathLines.Count);
            PathsDataContent content = new(saveDataVersion, count);

            foreach (CopyMapData<PathsDataContent> dataItem in Data)
            {
                foreach (PathLineData pathLine in dataItem.Content.PathLines)
                {
                    foreach (List<PathJointData> joints in SplitJoints(dataItem.CopyMap, pathLine.Joints, pathLine.NewLoop))
                    {
                        foreach (PathJointData joint in joints)
                        {
                            dataItem.CopyMap.TransformPosition(joint.Vertex);
                            foreach (Vector3 tangent in joint.Tangents.Where(x => x != null))
                            {
                                dataItem.CopyMap.Rotation.RotatePoint(tangent);
                            }
                        }

                        content.PathLines.Add(new PathLineData()
                        {
                            Material = pathLine.Material,
                            Count = (ushort)joints.Count,
                            Joints = joints,
                            NewLoop = pathLine.NewLoop && joints.Count == pathLine.Joints.Count,
                            RoadAssetGuid = pathLine.RoadAssetGuid
                        });
                    }
                }

                content.Count = (ushort)content.PathLines.Count;
            }

            // Roads.unity3d of the first map is the only one in the output map
            foreach (CopyMapData<PathsDataContent> dataItem in Data.Skip(1))
            {
                int legacyRoadsCount = dataItem.Content.PathLines.Count(x => x.RoadAssetGuid == Guid.Empty);
                if (legacyRoadsCount > 0)
                {
                    Log.Warning($"[{dataItem.CopyMap.Config.Name}]: {legacyRoadsCount} roads use a texture from Roads.unity3d of this map, so they can look different. Check them in the editor");
                }
            }

            string pathsSavePath = outputMap.CombinePath("Environment/Paths.dat");

            content.SaveToFile(pathsSavePath);

            Log.Information($"Combined and saved {content.PathLines.Count} path lines and {content.PathLines.Sum(x => x.Count)} path joints");
        }

        /// <summary>Cuts a road where it crosses a part of the map that is not copied, so its ends are not connected across it</summary>
        private static List<List<PathJointData>> SplitJoints(CopyMap copyMap, List<PathJointData> joints, bool isLoop)
        {
            List<bool> isIncluded = joints.Select(x => !copyMap.IsOriginalPositionBypassed(x.Vertex)).ToList();

            // A loop goes on after its last joint, so start at a cut
            int start = isLoop ? Math.Max(0, isIncluded.IndexOf(false)) : 0;
            List<List<PathJointData>> parts = new() { new() };
            for (int i = 0; i < joints.Count; i++)
            {
                int index = (start + i) % joints.Count;
                if (isIncluded[index])
                {
                    parts[^1].Add(joints[index]);
                }
                else
                {
                    parts.Add(new());
                }
            }

            // Unturned does not save roads with a single joint
            return parts.Where(x => x.Count > 1).ToList();
        }

        public override void ReadData(CopyMap copyMap)
        {
            string fileNamePath = Path.Combine(copyMap.Config.Path, "Environment/Paths.dat");
            if (!SourceFileExists(copyMap, fileNamePath))
            {
                return;
            }

            PathsDataContent content = PathsDataContent.FromFile(fileNamePath);

            DebugOutput.Write($"paths_{copyMap.Config.Name}", content);

            int pathLinesCount = content.PathLines.Count;
            int pathJoinsCount = content.PathLines.Sum(x => x.Count);

            CopyMapData<PathsDataContent> dataItem = new()
            {
                CopyMap = copyMap,
                Content = content
            };

            Data.Add(dataItem);

            Log.Information($"Read {pathLinesCount} path lines and {pathJoinsCount} path joins");
        }
    }
}
