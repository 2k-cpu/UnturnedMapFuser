using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using System.Collections.Generic;
using UnturnedMapFuser.Models;
using UnturnedMapFuser.Models.Configs;

namespace UnturnedMapFuser
{
    public class Config
    {
        public List<CopyMapConfig> Maps { get; set; } = new();

        public OutputMapConfig OutputMap { get; set; }

        /// <summary>Optional settings that are not set are left out</summary>
        public string ToJson()
        {
            JsonSerializerSettings settings = new() { Formatting = Formatting.Indented, NullValueHandling = NullValueHandling.Ignore };
            settings.Converters.Add(new StringEnumConverter());
            return JsonConvert.SerializeObject(this, settings);
        }

        public static Config CreateDefault()
        {
            const string mapsPath = @"C:\Program Files (x86)\Steam\steamapps\common\Unturned\Maps\";

            return new Config()
            {
                Maps =
                {
                    new CopyMapConfig() { Path = mapsPath + "PEI", StartCoordinate = new Coordinate() { X = 1, Y = 0 } },
                    new CopyMapConfig() { Path = mapsPath + "Washington", StartCoordinate = new Coordinate() { X = 0, Y = 2 } },
                    new CopyMapConfig() { Path = mapsPath + "Yukon", StartCoordinate = new Coordinate() { X = 2, Y = 2 } }
                },
                OutputMap = new OutputMapConfig() { Path = mapsPath + "MergedMaps" }
            };
        }
    }
}
