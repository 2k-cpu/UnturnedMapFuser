using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using UnturnedMapFuser.Models.Enums;
using UnturnedMapFuser.Unturned;

namespace UnturnedMapFuser.App
{
    public record MapInfo(string Name, string Path, EMapSize Size, bool IsWorkshop);

    /// <summary>Finds Unturned maps on this computer</summary>
    public class MapLibrary
    {
        private const string UnturnedAppId = "304930";

        /// <summary>Written to maps created by the tool, so it never replaces a map made by someone else</summary>
        public const string MarkerFileName = "UnturnedMapFuser.txt";

        /// <summary>The marker written while the tool was called MapFuse</summary>
        private const string OldMarkerFileName = "MapFuse.txt";

        public static bool IsCreatedByTool(string mapPath)
        {
            return File.Exists(System.IO.Path.Combine(mapPath, MarkerFileName)) || File.Exists(System.IO.Path.Combine(mapPath, OldMarkerFileName));
        }

        private readonly List<string> extraDirectories = new();

        /// <summary>The Maps folder of the game, where merged maps go. Null when the game was not found</summary>
        public string MapsDirectory { get; private set; }

        public List<MapInfo> Maps { get; private set; } = new();

        /// <param name="gameDirectory">Folder of the game, found automatically when null</param>
        public MapLibrary(string gameDirectory = null)
        {
            if (gameDirectory != null)
            {
                SetGameDirectory(gameDirectory);
            }
            else
            {
                List<string> libraries = GetSteamDirectories().SelectMany(GetLibraries).Distinct().ToList();
                string game = libraries.Select(x => Path.Combine(x, "steamapps", "common", "Unturned")).FirstOrDefault(x => Directory.Exists(Path.Combine(x, "Maps")));
                if (game != null)
                {
                    SetGameDirectory(game);
                }

                extraDirectories.AddRange(libraries.Select(x => Path.Combine(x, "steamapps", "workshop", "content", UnturnedAppId)));
            }

            Refresh();
        }

        /// <summary>
        /// Adds a folder picked by the user. It can be a map, a folder with maps, or the folder of the game.
        /// Returns the number of new maps
        /// </summary>
        public int AddDirectory(string directory)
        {
            directory = Path.GetFullPath(directory.Trim().Trim('"'));
            if (!Directory.Exists(directory))
            {
                throw new DirectoryNotFoundException($"The folder {directory} does not exist");
            }

            int previousCount = Maps.Count;
            string mapsDirectory = Path.Combine(directory, "Maps");
            if (Directory.Exists(mapsDirectory))
            {
                SetGameDirectory(directory);
            }
            else if (MapsDirectory == null && Path.GetFileName(directory).Equals("Maps", StringComparison.OrdinalIgnoreCase))
            {
                MapsDirectory = directory;
            }

            extraDirectories.Add(directory);
            Refresh();
            return Maps.Count - previousCount;
        }

        public void Refresh()
        {
            List<MapInfo> maps = new();
            if (MapsDirectory != null)
            {
                maps.AddRange(FindMaps(MapsDirectory, 1, false));
            }

            foreach (string directory in extraDirectories.Where(Directory.Exists))
            {
                // Workshop maps are in <item id>/<map name>
                maps.AddRange(FindMaps(directory, 2, directory.Contains(UnturnedAppId)));
            }

            Maps = maps.DistinctBy(x => x.Path).OrderBy(x => x.IsWorkshop).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>Reads paths of Steam libraries from the content of libraryfolders.vdf</summary>
        public static List<string> ParseLibraryFolders(string content)
        {
            return Regex.Matches(content, "\"path\"\\s+\"([^\"]+)\"").Select(x => x.Groups[1].Value.Replace(@"\\", @"\")).ToList();
        }

        private void SetGameDirectory(string gameDirectory)
        {
            MapsDirectory = Path.Combine(Path.GetFullPath(gameDirectory), "Maps");
        }

        private static IEnumerable<MapInfo> FindMaps(string directory, int depth, bool isWorkshop)
        {
            EMapSize? size = LevelFile.ReadSize(directory);
            if (size != null)
            {
                return new[] { new MapInfo(Path.GetFileName(directory), directory, size.Value, isWorkshop) };
            }

            if (depth == 0)
            {
                return Enumerable.Empty<MapInfo>();
            }

            EnumerationOptions options = new() { IgnoreInaccessible = true };
            return Directory.EnumerateDirectories(directory, "*", options).SelectMany(x => FindMaps(x, depth - 1, isWorkshop));
        }

        private static IEnumerable<string> GetSteamDirectories()
        {
            if (OperatingSystem.IsWindows())
            {
                if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) is string path)
                {
                    yield return Path.GetFullPath(path);
                }

                yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam");
            }
            else
            {
                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                yield return Path.Combine(home, ".steam", "steam");
                yield return Path.Combine(home, ".local", "share", "Steam");
                yield return Path.Combine(home, "Library", "Application Support", "Steam");
            }
        }

        private static IEnumerable<string> GetLibraries(string steamDirectory)
        {
            yield return steamDirectory;

            string libraries = Path.Combine(steamDirectory, "steamapps", "libraryfolders.vdf");
            if (File.Exists(libraries))
            {
                foreach (string library in ParseLibraryFolders(File.ReadAllText(libraries)))
                {
                    yield return library;
                }
            }
        }
    }
}
