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
                try
                {
                    var dir = Normalize(raw.Item1);
                    if (dir == null || !seen.Add(dir)) continue;
                    string unsupported = null;
                    if (!m.IsValidGameDir(dir))
                    {
                        unsupported = m.UnsupportedEdition(dir);
                        if (unsupported == null) continue;
                    }
                    result.Add(new Candidate { Dir = dir, Source = raw.Item2, Unsupported = unsupported });
                }
                catch (Exception) { }   // a bad entry drops only itself
            }
            return result;
        }

        /// <summary>Runs one candidate source; whatever it yields before a failure is kept, a failure drops only the rest of that source.</summary>
        static void Guard(List<Tuple<string, string>> into, Func<IEnumerable<Tuple<string, string>>> source)
        {
            try { foreach (var t in source()) into.Add(t); }
            catch (Exception) { }
        }

        /// <summary>Joins paths; null when a part has characters Path.Combine rejects.</summary>
        static string SafeCombine(params string[] parts)
        {
            try { return Path.Combine(parts); }
            catch (Exception) { return null; }
        }

        static List<Tuple<string, string>> Raw(IGameModule m, ILocatorEnv env)
        {
            var all = new List<Tuple<string, string>>();
            Guard(all, () => Remembered(m, env));
            Guard(all, () => Ubisoft(m, env));
            Guard(all, () => UbisoftGamesFolders(env));
            Guard(all, () => SteamManifests(m, env));
            Guard(all, () => SteamCommon(env));
            Guard(all, () => UninstallList(env));
            return all;
        }

        static IEnumerable<Tuple<string, string>> Remembered(IGameModule m, ILocatorEnv env)
        {
            var settings = PatcherSettings.Load(env);
            if (settings.PickedDirs.TryGetValue(m.Id, out var picked) && !string.IsNullOrWhiteSpace(picked))
                yield return Tuple.Create(picked, SourcePicked);
        }

        // Ubisoft Connect: the known install ID, then every install (an unknown ID still holds the folder).
        static IEnumerable<Tuple<string, string>> Ubisoft(IGameModule m, ILocatorEnv env)
        {
            if (m.UbisoftInstallId != null)
                yield return Tuple.Create(env.RegGetString(UbisoftInstallsKey + "\\" + m.UbisoftInstallId, "InstallDir"), SourceUbisoft);
            foreach (var id in env.RegSubKeys(UbisoftInstallsKey))
                yield return Tuple.Create(env.RegGetString(UbisoftInstallsKey + "\\" + id, "InstallDir"), SourceUbisoft);
        }

        // Ubisoft's own games folder, from the launcher's install dir and from settings.yaml.
        static IEnumerable<Tuple<string, string>> UbisoftGamesFolders(ILocatorEnv env)
        {
            var roots = new List<string>();
            var launcher = Normalize(env.RegGetString(UbisoftLauncherKey, "InstallDir"));
            if (launcher != null) roots.Add(SafeCombine(launcher, "games"));
            var yaml = Normalize(YamlGamesPath(env.ReadText(SafeCombine(env.LocalAppData, "Ubisoft Game Launcher", "settings.yaml") ?? "")));
            if (yaml != null) roots.Add(yaml);
            foreach (var root in roots)
                if (root != null)
                    foreach (var d in env.SubDirs(root))
                        yield return Tuple.Create(d, SourceUbisoft);
        }

        // Steam: the known app's manifest.
        static IEnumerable<Tuple<string, string>> SteamManifests(IGameModule m, ILocatorEnv env)
        {
            if (m.SteamAppId == null) yield break;
            foreach (var lib in SteamLibraryRoots(env))
            {
                var acf = SafeCombine(lib, "steamapps", "appmanifest_" + m.SteamAppId + ".acf");
                if (acf == null || !env.FileExists(acf)) continue;
                var name = AcfInstallDir(env.ReadText(acf));
                var dir = string.IsNullOrWhiteSpace(name) ? null : SafeCombine(lib, "steamapps", "common", name);
                if (dir != null) yield return Tuple.Create(dir, SourceSteam);
            }
        }

        // Steam: any Anno-named folder under common.
        static IEnumerable<Tuple<string, string>> SteamCommon(ILocatorEnv env)
        {
            foreach (var lib in SteamLibraryRoots(env))
            {
                var common = SafeCombine(lib, "steamapps", "common");
                if (common == null) continue;
                foreach (var d in env.SubDirs(common))
                    if (Path.GetFileName(d).IndexOf("Anno", StringComparison.OrdinalIgnoreCase) >= 0)
                        yield return Tuple.Create(d, SourceSteam);
            }
        }

        // Uninstall list (64/32-bit), entries with "Anno" in the display name.
        static IEnumerable<Tuple<string, string>> UninstallList(ILocatorEnv env)
        {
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
            var vdf = env.ReadText(SafeCombine(steam, "steamapps", "libraryfolders.vdf") ?? "");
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

        /// <summary>OpenFileDialog filter for picking the game folder: the required exe and other editions' exes.</summary>
        public static string PickFilter(IGameModule m) =>
            m.Title + "|" + string.Join(";", new[] { Path.GetFileName(m.RequiredExe) }.Concat(m.OtherEditionExes));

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
