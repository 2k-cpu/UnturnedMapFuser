using Serilog;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnturnedMapFuser.Abstractions;
using UnturnedMapFuser.Helpers;
using UnturnedMapFuser.Models;
using UnturnedMapFuser.Models.Contents;
using UnturnedMapFuser.Models.Contents.Objects;
using UnturnedMapFuser.Models.Contents.Trees;
using UnturnedMapFuser.Services;
using UnturnedMapFuser.Unturned;
using UnturnedMapFuser.Unturned.Unity;

namespace UnturnedMapFuser.DataMergeTools
{
    public class ObjectsDataMergeTool : DataMergeToolBase
    {
        public List<CopyMapData<ObjectDataContent>> Items { get; set; } = new List<CopyMapData<ObjectDataContent>>();

        public override void CombineAndSaveData(OutputMap outputMap)
        {
            uint availableInstanceId = 1;
            byte saveDataVersion = 12;
            CSteamID steamID = null;
            ObjectDataContent content = new(saveDataVersion, steamID, availableInstanceId);

            foreach (CopyMapData<ObjectDataContent> dataItem in Items)
            {
                int skippedCount = 0;
                List<ObjectData> copyMapObjects = dataItem.Content.ObjectRegions.SelectMany(x => x.Objects).ToList();

                foreach (ObjectData objectData in copyMapObjects)
                {
                    if (!dataItem.CopyMap.ShouldIncludePosition(objectData.Position))
                    {
                        skippedCount++;
                        continue;
                    }

                    if (dataItem.CopyMap.IsOriginalPositionBypassed(objectData.Position))
                    {
                        continue;
                    }

                    ObjectData shiftedObjectData = new()
                    {
                        Position = objectData.Position,
                        LocalScale = objectData.LocalScale,
                        AssetId = objectData.AssetId,
                        Guid = objectData.Guid,
                        PlacementOrigin = objectData.PlacementOrigin,
                        Rotation = objectData.Rotation,
                        InstanceId = 0,
                        CustomMaterialOverride = objectData.CustomMaterialOverride,
                        MaterialIndexOverride = objectData.MaterialIndexOverride,
                        IsOwnedCullingVolumeAllowed = objectData.IsOwnedCullingVolumeAllowed
                    };                    

                    dataItem.CopyMap.TransformPosition(shiftedObjectData.Position);
                    dataItem.CopyMap.Rotation.RotateAngles(shiftedObjectData.Rotation);

                    if (!Regions.tryGetCoordinate(shiftedObjectData.Position, out byte regionX, out byte regionY))
                    {
                        //Log.Warning($"OBJECT: Failed to get coordinates for {shiftedObjectData.Position}");
                        continue;
                    }

                    shiftedObjectData.InstanceId = availableInstanceId++;

                    ObjectRegionData objectRegionData = content.ObjectRegions[Regions.GetIndex(regionX, regionY)];

                    objectRegionData.Objects.Add(shiftedObjectData);
                    objectRegionData.Count++;
                }

                if (skippedCount > 0)
                {
                    Log.Information($"[{dataItem.CopyMap.Config.Name}]: Skipped {skippedCount} objects outside of the map border");
                }
            }

            content.AvailableInstanceId = availableInstanceId;

            string objectsSavePath = outputMap.CombinePath("Level/Objects.dat");

            content.SaveToFile(objectsSavePath);

            Log.Information($"Combined and saved {content.ObjectRegions.Sum(x => x.Count)} objects");
        }

        public override void ReadData(CopyMap copyMap)
        {
            string fileNamePath = Path.Combine(copyMap.Config.Path, "Level/Objects.dat");
            if (!SourceFileExists(copyMap, fileNamePath))
            {
                return;
            }

            ObjectDataContent content = ObjectDataContent.FromFile(fileNamePath);

            DebugOutput.Write($"objects_{copyMap.Config.Name}", content);

            int objectsCount = content.ObjectRegions.Sum(x => x.Count);

            CopyMapData<ObjectDataContent> dataItem = new()
            {
                CopyMap = copyMap,
                Content = content
            };

            Items.Add(dataItem);
            
            Log.Information($"Read {objectsCount} objects");
        }
    }
}
