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
                    PathLineData shiftedPathLine = new()
                    {
                        Material = pathLine.Material,
                        Joints = new(),
                        NewLoop = pathLine.NewLoop,
                        RoadAssetGuid = pathLine.RoadAssetGuid
                    };

                    //pathLine.Material = dataItem.CopyMap.ApplyMaterialShift(pathLine.Material);
                    foreach (PathJointData pathJoint in pathLine.Joints)
                    {
                        PathJointData shiftedPathJoint = new()
                        {
                            Tangents = pathJoint.Tangents,
                            IgnoreTerrain = pathJoint.IgnoreTerrain,
                            Offset = pathJoint.Offset,
                            RoadMode = pathJoint.RoadMode,
                            Vertex = pathJoint.Vertex
                        };

                        if (dataItem.CopyMap.IsOriginalPositionBypassed(pathJoint.Vertex))
                        {
                            continue;
                        }

                        dataItem.CopyMap.TransformPosition(shiftedPathJoint.Vertex);
                        foreach (Vector3 tangent in shiftedPathJoint.Tangents.Where(x => x != null))
                        {
                            dataItem.CopyMap.Rotation.RotatePoint(tangent);
                        }
                        shiftedPathLine.Joints.Add(shiftedPathJoint);
                    }


                    shiftedPathLine.Count = (ushort)shiftedPathLine.Joints.Count;

                    // Unturned does not save roads with a single joint
                    if (shiftedPathLine.Count > 1)
                    {
                        content.PathLines.Add(shiftedPathLine);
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
