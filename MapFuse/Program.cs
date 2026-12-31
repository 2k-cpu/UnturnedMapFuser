using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Serilog;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MapFuse.Helpers;
using MapFuse.Services;

namespace MapFuse
{
    public static class Program
    {
        private const string Usage = @"MapFuse merges multiple Unturned maps into one.

Usage: MapFuse [config.json] [options]

  config.json    Path of the config, config.json in the current directory by default.
                 An example is created if it does not exist

Options:
  --check        Check the config and show the layout without merging
  --debug-json   Write everything that was read and saved to JSON files in the debug directory
  --help         Show this help";

        public static int Main(string[] args)
        {
            if (args.Contains("--help") || args.Contains("-h"))
            {
                Console.WriteLine(Usage);
                return 0;
            }

            Log.Logger = new LoggerConfiguration()
                .WriteTo.Console(outputTemplate: "[{Level:u3}] {Message:lj}{NewLine}{Exception}")
                .WriteTo.File("log.txt")
                .CreateLogger();

            int exitCode;
            try
            {
                exitCode = Run(args) ? 0 : 1;
            }
            catch (Exception e)
            {
                Log.Error(e, "The merge failed");
                exitCode = 1;
            }

            Log.CloseAndFlush();

            // Keep the window open when the program was started with a double click
            if (OperatingSystem.IsWindows() && args.Length == 0 && !Console.IsInputRedirected)
            {
                Console.WriteLine("Press any key to exit...");
                Console.ReadKey();
            }

            return exitCode;
        }

        private static bool Run(string[] args)
        {
            Log.Information($"MapFuse {typeof(Program).Assembly.GetName().Version.ToString(3)}");

            string[] unknownOptions = args.Where(x => x.StartsWith("--") && x != "--check" && x != "--debug-json").ToArray();
            string[] paths = args.Where(x => !x.StartsWith("--")).ToArray();
            if (unknownOptions.Length > 0 || paths.Length > 1)
            {
                Log.Error($"Unknown arguments: {string.Join(' ', unknownOptions.Concat(paths.Skip(1)))}");
                Console.WriteLine(Usage);
                return false;
            }

            DebugOutput.IsEnabled = args.Contains("--debug-json");
            string configPath = paths.FirstOrDefault() ?? "config.json";

            if (!File.Exists(configPath))
            {
                JsonSerializerSettings settings = new() { Formatting = Formatting.Indented, NullValueHandling = NullValueHandling.Ignore };
                settings.Converters.Add(new StringEnumConverter());
                File.WriteAllText(configPath, JsonConvert.SerializeObject(Config.CreateDefault(), settings));
                Log.Information($"Created an example config in {Path.GetFullPath(configPath)}. Edit it and run MapFuse again");
                return true;
            }

            Config config;
            try
            {
                config = JsonConvert.DeserializeObject<Config>(File.ReadAllText(configPath));
            }
            catch (JsonException e)
            {
                Log.Error($"{configPath} is not valid: {e.Message}. Paths need double backslashes, like C:\\\\Maps\\\\PEI");
                return false;
            }

            List<string> errors = ConfigResolver.Resolve(config);
            if (errors.Count > 0)
            {
                foreach (string error in errors)
                {
                    Log.Error(error);
                }
                return false;
            }

            string layout = ConfigResolver.DrawLayout(config, out List<(string, string)> overlaps);
            Log.Information($"Layout of the {config.OutputMap.Size} output map:{Environment.NewLine}{layout}");
            foreach ((string first, string second) in overlaps)
            {
                Log.Warning($"{first} and {second} overlap. Terrain will be from {second}, but objects will be from both");
            }

            if (args.Contains("--check"))
            {
                Log.Information("The config is fine");
                return true;
            }

            MapMerger.Merge(config, "backups");
            Log.Information($"Merged {config.Maps.Count} maps into {config.OutputMap.Path}. Open it in the Unturned editor to finish it");
            return true;
        }
    }
}
