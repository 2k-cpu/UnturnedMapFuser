using Newtonsoft.Json;
using System.IO;

namespace UnturnedMapFuser.Helpers
{
    /// <summary>Writes everything that was read and saved to JSON files, when enabled with --debug-json</summary>
    public static class DebugOutput
    {
        private const string DirectoryName = "debug";

        public static bool IsEnabled { get; set; }

        public static void Write(string name, object content)
        {
            if (!IsEnabled)
            {
                return;
            }

            Directory.CreateDirectory(DirectoryName);
            File.WriteAllText(Path.Combine(DirectoryName, name + ".json"), JsonConvert.SerializeObject(content, Formatting.Indented));
        }
    }
}
