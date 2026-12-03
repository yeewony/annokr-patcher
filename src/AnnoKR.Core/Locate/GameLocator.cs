using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using AnnoKR.Core.Games;

namespace AnnoKR.Core.Locate
{
    public sealed class Candidate
    {
        public string Dir;
        /// <summary>"Ubisoft Connect" | "Steam" | "프로그램 목록" | "직접 선택"</summary>
        public string Source;
        /// <summary>Module's notice when the folder is the game but not a supported edition; null for usable folders.</summary>
        public string Unsupported;
    }

    /// <summary>Finds a game's install folders (design 5.2a): remembered folder, Ubisoft Connect, Steam, Uninstall list.</summary>
    public static class GameLocator
    {
        public const string SourceUbisoft = "Ubisoft Connect", SourceSteam = "Steam", SourceUninstall = "프로그램 목록", SourcePicked = "직접 선택";
        public const string UbisoftInstallsKey = @"SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs";
        public const string UbisoftLauncherKey = @"SOFTWARE\WOW6432Node\Ubisoft\Launcher";
        public const string SteamKey = @"SOFTWARE\WOW6432Node\Valve\Steam";
        public static readonly string[] UninstallKeys = {
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
            @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" };

        /// <summary>Valid install folders of the game (plus unsupported editions with a reason), deduplicated, best first.</summary>
        public static IReadOnlyList<Candidate> Find(IGameModule m, ILocatorEnv env)
        {
            var result = new List<Candidate>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var raw in Raw(m, env))
            {
                var dir = Normalize(raw.Item1);
                if (dir == null || !seen.Add(dir)) continue;
                string unsupported = null;
                if (!m.IsValidGameDir(dir))
                {
                    try { unsupported = m.UnsupportedEdition(dir); } catch (Exception) { }
                    if (unsupported == null) continue;
                }
                result.Add(new Candidate { Dir = dir, Source = raw.Item2, Unsupported = unsupported });
            }
            return result;
        }

        static IEnumerable<Tuple<string, string>> Raw(IGameModule m, ILocatorEnv env)
        {
            var settings = PatcherSettings.Load(env);
            if (settings.PickedDirs.TryGetValue(m.Id, out var picked) && !string.IsNullOrWhiteSpace(picked))
                yield return Tuple.Create(picked, SourcePicked);

            // Ubisoft Connect: the known install ID, then every install (an unknown ID still holds the folder).
            if (m.UbisoftInstallId != null)
                yield return Tuple.Create(env.RegGetString(UbisoftInstallsKey + "\\" + m.UbisoftInstallId, "InstallDir"), SourceUbisoft);
            foreach (var id in env.RegSubKeys(UbisoftInstallsKey))
                yield return Tuple.Create(env.RegGetString(UbisoftInstallsKey + "\\" + id, "InstallDir"), SourceUbisoft);

            // Ubisoft's own games folder, from the launcher's install dir and from settings.yaml.
            var gamesRoots = new List<string>();
            var launcher = env.RegGetString(UbisoftLauncherKey, "InstallDir");
            if (!string.IsNullOrWhiteSpace(launcher)) gamesRoots.Add(Path.Combine(Normalize(launcher) ?? launcher, "games"));
            var yaml = YamlGamesPath(env.ReadText(Path.Combine(env.LocalAppData, "Ubisoft Game Launcher", "settings.yaml")));
            if (yaml != null) gamesRoots.Add(yaml);
            foreach (var root in gamesRoots)
                foreach (var d in env.SubDirs(root))
                    yield return Tuple.Create(d, SourceUbisoft);

            // Steam: the known app's manifest, then any Anno-named folder under common.
            var libs = SteamLibraryRoots(env);
            foreach (var lib in libs)
            {
                var common = Path.Combine(lib, "steamapps", "common");
                if (m.SteamAppId != null)
                {
                    var acf = Path.Combine(lib, "steamapps", "appmanifest_" + m.SteamAppId + ".acf");
                    if (env.FileExists(acf))
                    {
                        var name = AcfInstallDir(env.ReadText(acf));
                        if (!string.IsNullOrWhiteSpace(name)) yield return Tuple.Create(Path.Combine(common, name), SourceSteam);
                    }
                }
            }
            foreach (var lib in libs)
                foreach (var d in env.SubDirs(Path.Combine(lib, "steamapps", "common")))
                    if (Path.GetFileName(d).IndexOf("Anno", StringComparison.OrdinalIgnoreCase) >= 0)
                        yield return Tuple.Create(d, SourceSteam);

            // Uninstall list (64/32-bit), entries with "Anno" in the display name.
            foreach (var u in UninstallKeys)
                foreach (var sub in env.RegSubKeys(u))
                {
                    var display = env.RegGetString(u + "\\" + sub, "DisplayName");
                    if (display != null && display.IndexOf("Anno", StringComparison.OrdinalIgnoreCase) >= 0)
                        yield return Tuple.Create(env.RegGetString(u + "\\" + sub, "InstallLocation"), SourceUninstall);
                }
        }

        static List<string> SteamLibraryRoots(ILocatorEnv env)
        {
            var libs = new List<string>();
            var steam = Normalize(env.RegGetString(SteamKey, "InstallPath"));
            if (steam == null) return libs;
            libs.Add(steam);
            var vdf = env.ReadText(Path.Combine(steam, "steamapps", "libraryfolders.vdf"));
            if (vdf != null)
                foreach (var l in SteamLibraries(vdf))
                {
                    var n = Normalize(l);
                    if (n != null && !libs.Contains(n, StringComparer.OrdinalIgnoreCase)) libs.Add(n);
                }
            return libs;
        }

        /// <summary>The value of the first "game_installation_path:" line, or null. No YAML parser needed for this one line.</summary>
        static string YamlGamesPath(string yaml)
        {
            if (yaml == null) return null;
            foreach (var line in yaml.Split('\n'))
            {
                var t = line.Trim();
                if (!t.StartsWith("game_installation_path:", StringComparison.Ordinal)) continue;
                var v = t.Substring("game_installation_path:".Length).Trim().Trim('"', '\'');
                return v.Length == 0 ? null : v;
            }
            return null;
        }

        /// <summary>Full path with backslashes and no trailing one, or null when empty or malformed.</summary>
        internal static string Normalize(string p)
        {
            if (string.IsNullOrWhiteSpace(p)) return null;
            try
            {
                var full = Path.GetFullPath(p.Trim().Replace('/', '\\'));
                return full.Length > 3 ? full.TrimEnd('\\') : full;
            }
            catch (Exception) { return null; }
        }

        /// <summary>The game root for a folder the user picked: itself, 1-2 levels up (Bin\Win64), then 1 level down. Null if none fits.</summary>
        public static string ResolvePicked(IGameModule m, string picked, ILocatorEnv env)
        {
            var dir = Normalize(picked);
            if (dir == null) return null;
            if (m.IsValidGameDir(dir)) return dir;
            var up = dir;
            for (var i = 0; i < 2; i++)
            {
                up = Path.GetDirectoryName(up);
                if (string.IsNullOrEmpty(up)) break;
                if (m.IsValidGameDir(up)) return up;
            }
            return env.SubDirs(dir).FirstOrDefault(m.IsValidGameDir);
        }

        public static IEnumerable<string> SteamLibraries(string vdfText) =>
            Regex.Matches(vdfText, "\"path\"\\s*\"((?:[^\"\\\\]|\\\\.)*)\"").Cast<Match>()
                 .Select(m => Regex.Replace(m.Groups[1].Value, @"\\(.)", "$1")).ToList();

        /// <summary>The "installdir" value of a Steam appmanifest, or null.</summary>
        public static string AcfInstallDir(string acfText)
        {
            if (acfText == null) return null;
            var m = Regex.Match(acfText, "\"installdir\"\\s*\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.IgnoreCase);
            return m.Success ? Regex.Replace(m.Groups[1].Value, @"\\(.)", "$1") : null;
        }
    }
}
