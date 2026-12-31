using System.Collections.Generic;
using UnturnedMapFuser.Models.Contents.Objects;

namespace UnturnedMapFuser.Models.Contents.Trees
{
    public class TreeRegionData
    {
        public ushort Count { get; set; }
        public byte RegionX { get; set; }
        public byte RegionY { get; set; }
        public List<TreeData> Trees { get; set; }
    }
}
