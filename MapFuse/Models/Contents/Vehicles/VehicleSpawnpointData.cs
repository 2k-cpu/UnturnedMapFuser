using System;
using System.Collections.Generic;
using MapFuse.Unturned.Unity;

namespace MapFuse.Models.Contents.Vehicles
{
    public class VehicleSpawnpointData
    {
        public byte Type { get; set; }
        public Vector3 Point { get; set; }
        public byte Angle { get; set; }
    }
}
