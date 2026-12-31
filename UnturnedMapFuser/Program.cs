using Newtonsoft.Json;
using Serilog;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using UnturnedMapFuser.App;
using UnturnedMapFuser.Helpers;
using UnturnedMapFuser.Services;

namespace UnturnedMapFuser
{
    public static class Program
    {
        private const string Usage = @"UnturnedMapFuser merges multiple Unturned maps into one.

Run it without arguments to open the app in your browser.

To merge from the command line:

  UnturnedMapFuser <config.json> [--check] [--debug-json]

  config.json    Path of the config. An example is created if it does not exist
  --check        Check the config and show the layout without merging
  --debug-json   Write everything that was read and saved to JSON files in the debug directory

Options of the app:

  --game <path>  Folder of Unturned, found automatically by default
  --no-browser   Only print the address of the app";

        public static int Main(string[] args)
        {
            if (args.Contains("--help") || args.Contains("-h"))
            {
                Console.WriteLine(Usage);
                return 0;
            }

            MergeJob job = new();
            Log.Logger = new LoggerConfiguration()
                .WriteTo.Sink(job)
                .WriteTo.Console(outputTemplate: "[{Level:u3}] {Message:lj}{NewLine}{Exception}")
                .WriteTo.File("log.txt")
                .CreateLogger();

            int exitCode;
            try
            {
                exitCode = (IsAppMode(args) ? RunApp(args, job) : RunCommandLine(args)) ? 0 : 1;
            }
            catch (Exception e)
            {
                Log.Error(e, "UnturnedMapFuser stopped because of an error");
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

        private static bool IsAppMode(string[] args) => args.Length == 0 || args[0] == "--game" || args[0] == "--no-browser";

        private static bool RunApp(string[] args, MergeJob job)
        {
            int gameIndex = Array.IndexOf(args, "--game");
            MapLibrary library = new(gameIndex >= 0 ? args.ElementAtOrDefault(gameIndex + 1) : null);
            Log.Information($"UnturnedMapFuser {typeof(Program).Assembly.GetName().Version.ToString(3)} found {library.Maps.Count} maps");

            AppServer server = new(library, job, "config.json");
            server.StartAsync().GetAwaiter().GetResult();

            Console.WriteLine();
            Console.WriteLine("UnturnedMapFuser is open in your browser. If it isn't, open this address:");
            Console.WriteLine(server.Url);
            Console.WriteLine();
            Console.WriteLine("Keep this window open while you use it. Close it when you are done.");

            if (!args.Contains("--no-browser"))
            {
                try
                {
                    Process.Start(new ProcessStartInfo(server.Url) { UseShellExecute = true });
                }
                catch (Exception e)
                {
                    Log.Warning($"Could not open the browser: {e.Message}");
                }
            }

            server.WaitForShutdownAsync().GetAwaiter().GetResult();
            return true;
        }

        private static bool RunCommandLine(string[] args)
        {
            Log.Information($"UnturnedMapFuser {typeof(Program).Assembly.GetName().Version.ToString(3)}");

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
                File.WriteAllText(configPath, Config.CreateDefault().ToJson());
                Log.Information($"Created an example config in {Path.GetFullPath(configPath)}. Edit it and run UnturnedMapFuser again");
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
