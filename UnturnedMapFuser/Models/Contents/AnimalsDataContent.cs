using System.Collections.Generic;
using System.Linq;
using UnturnedMapFuser.Models.Contents.Animals;
using UnturnedMapFuser.Helpers;
using UnturnedMapFuser.Unturned;

namespace UnturnedMapFuser.Models.Contents
{
    public class AnimalsDataContent
    {
        /// <summary>Newest version written by Unturned that this tool can read</summary>
        public const byte NewestSaveDataVersion = 1;

        public byte SaveDataVersion { get; set; }
        public List<ZombieRegionData> ZombieRegions { get; set; }

        public AnimalsDataContent()
        {

        }

        public AnimalsDataContent(byte saveDataVersion)
        {
            SaveDataVersion = saveDataVersion;

            ZombieRegions = new List<ZombieRegionData>();

            for (byte i = 0; i < Regions.WORLD_SIZE; i++)
            {
                for (byte j = 0; j < Regions.WORLD_SIZE; j++)
                {
                    ZombieRegionData zombieRegionData = new()
                    {
                        RegionX = i,
                        RegionY = j,
                        Count = 0,
                        ZombieSpawnpoints = new List<ZombieSpawnpointData>()
                    };

                    ZombieRegions.Add(zombieRegionData);
                }
            }
        }

        public void SaveToFile(string fileNamePath)
        {
            River river = new(fileNamePath);
            river.writeByte(SaveDataVersion);

            for (byte i = 0; i < Regions.WORLD_SIZE; i++)
            {
                for (byte j = 0; j < Regions.WORLD_SIZE; j++)
                {
                    ZombieRegionData regionData = ZombieRegions[Regions.GetIndex(i, j)];
                    river.writeUInt16(regionData.Count);

                    foreach (ZombieSpawnpointData zombieSpawnpoint in regionData.ZombieSpawnpoints)
                    {
                        river.writeByte(zombieSpawnpoint.Type);
                        river.writeSingleVector3(zombieSpawnpoint.Point);
                    }
                }
            }

            river.closeRiver();
        }

        public static AnimalsDataContent FromFile(string fileNamePath)
        {
            River river = River.OpenRead(fileNamePath);

            AnimalsDataContent content = new();

            content.SaveDataVersion = river.readByte();
            SaveDataVersions.EnsureSupported(fileNamePath, content.SaveDataVersion, NewestSaveDataVersion);

            content.ZombieRegions = new List<ZombieRegionData>();

            for (byte i = 0; i < Regions.WORLD_SIZE; i++)
            {
                for (byte j = 0; j < Regions.WORLD_SIZE; j++)
                {
                    ZombieRegionData region = new()
                    {
                        RegionX = i,
                        RegionY = j
                    };
                    
                    region.Count = river.readUInt16();

                    region.ZombieSpawnpoints = new List<ZombieSpawnpointData>();

                    for (ushort k = 0; k < region.Count; k++)
                    {
                        ZombieSpawnpointData zombieSpawnpoint = new();

                        zombieSpawnpoint.Type = river.readByte();
                        zombieSpawnpoint.Point = river.readSingleVector3();

                        region.ZombieSpawnpoints.Add(zombieSpawnpoint);
                    }

                    content.ZombieRegions.Add(region);
                }
            }

            river.closeRiver();

            return content;
        }
    }
}
