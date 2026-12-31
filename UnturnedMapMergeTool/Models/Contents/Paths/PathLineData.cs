using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace UnturnedMapMergeTool.Models.Contents.Paths
{
    public class PathLineData
    {
        public ushort Count { get; set; }
        public byte Material { get; set; }
        public bool NewLoop { get; set; }
        /// <summary>Added in paths version 6. Empty when the road uses a material from Roads.unity3d</summary>
        public Guid RoadAssetGuid { get; set; }

        public List<PathJointData> Joints { get; set; }
    }
}
