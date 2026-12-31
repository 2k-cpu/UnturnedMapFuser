using Serilog;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnturnedMapFuser.Abstractions;
using UnturnedMapFuser.Helpers;
using UnturnedMapFuser.Models;
using UnturnedMapFuser.Models.Contents;
using UnturnedMapFuser.Models.Contents.Players;
using UnturnedMapFuser.Models.Contents.Zombies;
using UnturnedMapFuser.Services;

namespace UnturnedMapFuser.DataMergeTools.Spawns
{
    public class PlayersDataMergeTool : DataMergeToolBase
    {
        private List<CopyMapData<PlayersDataContent>> Data { get; set; } = new();

        public override void CombineAndSaveData(OutputMap outputMap)
        {
            byte saveDataVersion = 4;
            byte count = (byte)Data.Sum(x => x.Content.Spawns.Count);

            PlayersDataContent content = new(saveDataVersion, count);

            foreach (CopyMapData<PlayersDataContent> dataItem in Data)
            {
                foreach (PlayerSpawnData playerSpawn in dataItem.Content.Spawns)
                {
                    if (dataItem.CopyMap.IsOriginalPositionBypassed(playerSpawn.Point))
                    {
                        continue;
                    }

                    dataItem.CopyMap.TransformPosition(playerSpawn.Point);
                    playerSpawn.Angle = dataItem.CopyMap.Rotation.RotateHalfAngle(playerSpawn.Angle);

                    if (dataItem.CopyMap.IsOutputMapBorder(playerSpawn.Point))
                    {
                        continue;
                    }

                    content.Spawns.Add(playerSpawn);
                }
            }

            if (content.Spawns.Count > byte.MaxValue)
            {
                Log.Warning($"Unturned supports up to {byte.MaxValue} player spawns, dropping {content.Spawns.Count - byte.MaxValue}");
                content.Spawns = content.Spawns.Take(byte.MaxValue).ToList();
            }
            content.Count = (byte)content.Spawns.Count;

            string savePath = outputMap.CombinePath("Spawns/Players.dat");

            content.SaveToFile(savePath);

            DebugOutput.Write($"players_output", content);

            Log.Information($"Combined and saved {content.Count} players spawns");
        }

        public override void ReadData(CopyMap copyMap)
        {
            string fileNamePath = Path.Combine(copyMap.Config.Path, "Spawns/Players.dat");
            if (!SourceFileExists(copyMap, fileNamePath))
            {
                return;
            }

            PlayersDataContent content = PlayersDataContent.FromFile(fileNamePath);

            DebugOutput.Write($"players_{copyMap.Config.Name}", content);


            CopyMapData<PlayersDataContent> dataItem = new()
            {
                CopyMap = copyMap,
                Content = content
            };

            Data.Add(dataItem);

            Log.Information($"Read {content.Spawns.Count} player spawns");
        }
    }
}
