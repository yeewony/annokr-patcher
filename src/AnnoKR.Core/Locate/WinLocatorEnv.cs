using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace AnnoKR.Core.Locate
{
    /// <summary>The real machine. Every access swallows its exceptions.</summary>
    public sealed class WinLocatorEnv : ILocatorEnv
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

        public string RegGetString(string hklmPath, string name)
        {
            foreach (var k in Open(hklmPath))
                using (k)
                {
                    try { if (k.GetValue(name) is string s && s.Length > 0) return s; }
                    catch (Exception) { }
                }
            return null;
        }

        public IEnumerable<string> RegSubKeys(string hklmPath)
        {
            var res = new List<string>();
            foreach (var k in Open(hklmPath))
                using (k)
                {
                    try { res.AddRange(k.GetSubKeyNames()); }
                    catch (Exception) { }
                }
            return res.Distinct();
        }

        public string ReadText(string path)
        {
            try { return File.Exists(path) ? File.ReadAllText(path) : null; }
            catch (Exception) { return null; }
        }

        public bool FileExists(string path)
        {
            try { return File.Exists(path); }
            catch (Exception) { return false; }
        }

        public IEnumerable<string> SubDirs(string dir)
        {
            try { return Directory.Exists(dir) ? Directory.GetDirectories(dir) : new string[0]; }
            catch (Exception) { return new string[0]; }
        }

        public string LocalAppData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    }
}
