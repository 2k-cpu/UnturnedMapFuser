using System.Collections.Generic;
using MapFuse.Unturned.Unity;

namespace MapFuse.Models.Contents.Vehicles
{
    public class VehicleTableData
    {
        public Color Color { get; set; }
        public string Name { get; set; }
        public ushort TableId { get; set; }
        public byte TiersCount { get; set; }
        public List<VehicleTierData> Tiers { get; set; }
    }
}
