using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace UnturnedMapFuser.App
{
    /// <summary>Layouts saved by the user. Each one is a config in the layouts folder</summary>
    public class LayoutStore
    {
        private const string Extension = ".json";

        private readonly string directory;

        public LayoutStore(string directory)
        {
            this.directory = directory;
        }

        /// <summary>Names of the layouts, the last saved one first</summary>
        public List<string> GetNames()
        {
            return !Directory.Exists(directory) ? new() : new DirectoryInfo(directory).EnumerateFiles("*" + Extension)
                .OrderByDescending(x => x.LastWriteTimeUtc).Select(x => Path.GetFileNameWithoutExtension(x.Name)).ToList();
        }

        public void Save(string name, Config config)
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(GetPath(name), config.ToJson());
        }

        /// <summary>Returns null if there is no such layout, or if it can't be read</summary>
        public AppLayout Read(string name) => ReadConfig(GetPath(name));

        public void Delete(string name) => File.Delete(GetPath(name));

        public static AppLayout ReadConfig(string path)
        {
            try
            {
                Config config = File.Exists(path) ? JsonConvert.DeserializeObject<Config>(File.ReadAllText(path)) : null;
                return config?.Maps == null ? null : AppLayout.FromConfig(config);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        /// <summary>True if the name can be used for a file or a folder, and can't lead outside of the one it belongs to</summary>
        public static bool IsValidName(string name)
        {
            return !string.IsNullOrEmpty(name) && name.Length <= 60 && name == name.Trim() && !name.EndsWith('.')
                && name.IndexOfAny("<>:\"/\\|?*".ToCharArray()) < 0 && !name.Any(char.IsControl);
        }

        private string GetPath(string name)
        {
            return IsValidName(name) ? Path.Combine(directory, name + Extension) : throw new ArgumentException("Give the layout a name without special characters");
        }
    }
}
