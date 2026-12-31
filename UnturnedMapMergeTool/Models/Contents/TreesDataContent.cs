using System;
using System.Collections.Generic;
using System.Linq;
using UnturnedMapMergeTool.Models.Contents.Trees;
using UnturnedMapMergeTool.Helpers;
using UnturnedMapMergeTool.Unturned;

namespace UnturnedMapMergeTool.Models.Contents
{
    public class TreesDataContent
    {
        /// <summary>Newest version written by Unturned that this tool can read</summary>
        public const byte NewestSaveDataVersion = 8;

        public byte SaveDataTreesVersion { get; set; }
        public List<TreeRegionData> TreeRegions { get; set; }

        public TreesDataContent() { }

        public TreesDataContent(byte saveDataTreesVersion)
        {
            SaveDataTreesVersion = saveDataTreesVersion;

            TreeRegions = new List<TreeRegionData>();

            for (byte i = 0; i < Regions.WORLD_SIZE; i++)
            {
                for (byte j = 0; j < Regions.WORLD_SIZE; j++)
                {
                    TreeRegionData objectRegionData = new()
                    {
                        RegionX = i,
                        RegionY = j,
                        Count = 0,
                        Trees = new List<TreeData>()
                    };

                    TreeRegions.Add(objectRegionData);
                }
            }
        }

        public void SaveToFile(string fileNamePath)
        {
            River river = new(fileNamePath);
            river.writeByte(SaveDataTreesVersion);

            if (SaveDataTreesVersion >= 7)
            {
                List<TreeData> trees = TreeRegions.SelectMany(x => x.Trees).ToList();
                river.writeInt32(trees.Count);

                foreach (TreeData treeData in trees)
                {
                    river.writeGUID(treeData.Guid);
                    river.writeSingleVector3(treeData.Position);
                    if (SaveDataTreesVersion >= 8)
                    {
                        river.writeSingleQuaternion(treeData.Rotation);
                        river.writeSingleVector3(treeData.Scale);
                    }
                    river.writeBoolean(treeData.IsGenerated);
                }

                river.closeRiver();
                return;
            }

            for (byte i = 0; i < Regions.WORLD_SIZE; i++)
            {
                for (byte j = 0; j < Regions.WORLD_SIZE; j++)
                {
                    TreeRegionData regionData = TreeRegions.First(x => x.RegionX == i && x.RegionY == j);
                    river.writeUInt16(regionData.Count);

                    foreach (TreeData treeData in regionData.Trees)
                    {
                        river.writeUInt16(treeData.AssetId);
                        river.writeGUID(treeData.Guid);
                        river.writeSingleVector3(treeData.Position);
                        river.writeBoolean(treeData.IsGenerated);                        
                    }
                }
            }

            river.closeRiver();
        }

        // Since version 7 trees are saved as a single list instead of being grouped by region
        private static void ReadTreesList(River river, TreesDataContent content)
        {
            // The region only groups trees in memory here, so all of them can be in the first one
            TreeRegionData region = new() { Trees = new List<TreeData>() };
            content.TreeRegions = new List<TreeRegionData>() { region };

            int count = river.readInt32();
            for (int i = 0; i < count; i++)
            {
                TreeData treeData = new();

                treeData.Guid = river.readGUID();
                treeData.Position = river.readSingleVector3();
                if (content.SaveDataTreesVersion >= 8)
                {
                    treeData.Rotation = river.readSingleQuaternion();
                    treeData.Scale = river.readSingleVector3();
                }
                treeData.IsGenerated = river.readBoolean();

                // Unturned writes an empty guid in place of invalid trees
                if (treeData.Guid != Guid.Empty)
                {
                    region.Trees.Add(treeData);
                }
            }
        }

        public static TreesDataContent FromFile(string fileNamePath)
        {
            River river = River.OpenRead(fileNamePath);

            TreesDataContent content = new();

            content.SaveDataTreesVersion = river.readByte();
            SaveDataVersions.EnsureSupported(fileNamePath, content.SaveDataTreesVersion, NewestSaveDataVersion);

            if (content.SaveDataTreesVersion >= 7)
            {
                ReadTreesList(river, content);
                river.closeRiver();
                return content;
            }

            content.TreeRegions = new List<TreeRegionData>();

            for (byte i = 0; i < Regions.WORLD_SIZE; i++)
            {
                for (byte j = 0; j < Regions.WORLD_SIZE; j++)
                {
                    TreeRegionData region = new()
                    {
                        RegionX = i,
                        RegionY = j
                    };

                    region.Count = river.readUInt16();

                    region.Trees = new List<TreeData>();

                    for (ushort k = 0; k < region.Count; k++)
                    {
                        TreeData treeData = new();

                        treeData.AssetId = river.readUInt16();
                        if (content.SaveDataTreesVersion < 6)
                        {
                            treeData.Guid = Guid.Empty;
                        } else
                        {
                            treeData.Guid = river.readGUID();
                        }
                        
                        treeData.Position = river.readSingleVector3();
                        treeData.IsGenerated = river.readBoolean();
                        
                        region.Trees.Add(treeData);
                    }

                    content.TreeRegions.Add(region);
                }
            }
            river.closeRiver();

            return content;
        }
    }
}
