using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using AnnoKR.Core.Games.Anno1404;
using Microsoft.Win32;

namespace AnnoKR.Core
{
    public interface IRegistryReader
    {
        /// <summary>HKLM value (32- or 64-bit view), or null.</summary>
        string GetString(string hklmPath, string name);
        IEnumerable<string> SubKeys(string hklmPath);
    }

    public class WinRegistry : IRegistryReader
    {
        static IEnumerable<RegistryKey> Open(string path)
        {
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                RegistryKey k = null;
                try { k = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view).OpenSubKey(path); }
                catch (Exception) { }
                if (k != null) yield return k;
            }
        }

        public string GetString(string hklmPath, string name)
        {
            foreach (var k in Open(hklmPath))
                using (k)
                    if (k.GetValue(name) is string s && s.Length > 0) return s;
            return null;
        }

        public IEnumerable<string> SubKeys(string hklmPath)
        {
            var res = new List<string>();
            foreach (var k in Open(hklmPath))
                using (k) res.AddRange(k.GetSubKeyNames());
            return res.Distinct();
        }
    }

    /// <summary>Finds Anno 1404 History Edition installs (design 5.2): Ubisoft Connect, Uninstall entries, Steam.</summary>
    public static class GameLocator
    {
        public const string UbisoftKey = @"SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs\16232";
        public static readonly string[] UninstallKeys = {
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
            @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" };
        public const string SteamKey = @"SOFTWARE\WOW6432Node\Valve\Steam";
        public const string GameName = "Anno 1404 - History Edition";

        public static IEnumerable<string> Candidates(IRegistryReader reg, Func<string, string> readFile)
        {
            var raw = new List<string> { reg.GetString(UbisoftKey, "InstallDir") };
            foreach (var u in UninstallKeys)
                foreach (var sub in reg.SubKeys(u))
                    if (reg.GetString(u + "\\" + sub, "DisplayName") == GameName)
                        raw.Add(reg.GetString(u + "\\" + sub, "InstallLocation"));
            var steam = reg.GetString(SteamKey, "InstallPath");
            if (steam != null)
            {
                var libs = new List<string> { steam };
                var vdf = readFile(Path.Combine(Normalize(steam), @"steamapps\libraryfolders.vdf"));
                if (vdf != null) libs.AddRange(SteamLibraries(vdf));
                raw.AddRange(libs.Select(l => Path.Combine(Normalize(l), "steamapps", "common", GameName)));
            }
            return raw.Where(r => !string.IsNullOrWhiteSpace(r)).Select(Normalize)
                      .Distinct(StringComparer.OrdinalIgnoreCase).Where(IsValidGameDir).ToList();
        }

        public static IEnumerable<string> Candidates() =>
            Candidates(new WinRegistry(), p => { try { return File.Exists(p) ? File.ReadAllText(p) : null; } catch (Exception) { return null; } });

        static string Normalize(string p) => p.Trim().Replace('/', '\\').TrimEnd('\\');

        public static IEnumerable<string> SteamLibraries(string vdfText) =>
            Regex.Matches(vdfText, "\"path\"\\s*\"((?:[^\"\\\\]|\\\\.)*)\"").Cast<Match>()
                 .Select(m => Regex.Replace(m.Groups[1].Value, @"\\(.)", "$1")).ToList();

        public static bool IsValidGameDir(string dir) =>
            !string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, "Anno1404Addon.exe"))
            && GameFiles.Relative.All(r => File.Exists(Path.Combine(dir, r)));

        public static string GameVersion(string dir)
        {
            try { return FileVersionInfo.GetVersionInfo(Path.Combine(dir, "Anno1404Addon.exe")).FileVersion; }
            catch (Exception) { return null; }
        }
    }
}
