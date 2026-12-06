using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace AnnoKR.Core.Update
{
    /// <summary>Downloaded translation data on this PC: &lt;root&gt;\&lt;id&gt;\v&lt;version&gt;\ (the files of the annokr-db
    /// &lt;id&gt;/data folder) plus a marker written last, so a folder without it (cut off half way) is never used.
    /// Default root %LOCALAPPDATA%\AnnoKR\data.</summary>
    public sealed class DataStore
    {
        public const string Marker = ".annokr-complete";
        /// <summary>Largest total size of the files in one zip.</summary>
        public const long MaxUnpackedSize = 512L * 1024 * 1024;

        public readonly string Root;

        public DataStore(string root) { Root = root; }

        public static string DefaultRoot =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AnnoKR", "data");

        public string Dir(string id, int version) =>
            Path.Combine(Root, id, "v" + version.ToString(CultureInfo.InvariantCulture));

        /// <summary>Files of a release zip, keys relative to the data folder ("version.txt", "loca/…"). A zip whose
        /// entries all sit in one top folder "data/" is read below it. Refuses unsafe paths and program files.</summary>
        public static Dictionary<string, byte[]> ReadZip(byte[] zip)
        {
            var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            long total = 0;
            try
            {
                using (var z = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read))
                    foreach (var e in z.Entries)
                    {
                        var name = e.FullName.Replace('\\', '/');
                        if (name.EndsWith("/")) continue;   // folder
                        CheckName(name);
                        if (PatcherPayload.IsProgram(name)) throw new InvalidDataException("번역 데이터에 실행 파일이 있습니다: " + name);
                        total += e.Length;
                        if (e.Length < 0 || total > MaxUnpackedSize) throw new InvalidDataException("번역 데이터가 너무 큽니다");
                        using (var s = e.Open())
                        using (var ms = new MemoryStream())
                        {
                            s.CopyTo(ms);
                            if (ms.Length != e.Length) throw new InvalidDataException("압축을 풀지 못했습니다: " + name);
                            if (files.ContainsKey(name)) throw new InvalidDataException("같은 파일이 두 번 있습니다: " + name);
                            files[name] = ms.ToArray();
                        }
                    }
            }
            catch (InvalidDataException) { throw; }
            catch (Exception ex) when (ex is IOException || ex is ArgumentException || ex is NotSupportedException)
            {
                throw new InvalidDataException("번역 데이터 zip을 읽지 못했습니다", ex);
            }
            if (files.Count > 0 && files.Keys.All(k => k.StartsWith("data/", StringComparison.Ordinal)))
                files = files.ToDictionary(kv => kv.Key.Substring("data/".Length), kv => kv.Value, StringComparer.Ordinal);
            if (!files.ContainsKey("version.txt")) throw new InvalidDataException("번역 데이터에 version.txt가 없습니다");
            return files;
        }

        static void CheckName(string name)
        {
            if (name.Length == 0 || name.StartsWith("/") || name.Contains(":") || name.IndexOfAny(Path.GetInvalidPathChars()) >= 0
                || name.Split('/').Any(p => p.Length == 0 || p == "." || p == ".." || p.EndsWith(".") || p.EndsWith(" ")))
                throw new InvalidDataException("번역 데이터에 잘못된 경로가 있습니다: " + name);
        }

        /// <summary>The data version written in version.txt.</summary>
        public static int VersionOf(IDictionary<string, byte[]> files)
        {
            if (!files.TryGetValue("version.txt", out var b) ||
                !int.TryParse(Encoding.ASCII.GetString(b).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int v))
                throw new InvalidDataException("version.txt가 숫자가 아닙니다");
            return v;
        }

        /// <summary>Writes the files to a new folder, then moves it into place (an older copy of the same version is
        /// replaced). <paramref name="minDll"/> is kept in the marker so an older patcher does not use it.</summary>
        public void Save(string id, int version, int minDll, IDictionary<string, byte[]> files)
        {
            var parent = Path.Combine(Root, id);
            Directory.CreateDirectory(parent);
            var tmp = Path.Combine(parent, ".tmp-" + Guid.NewGuid().ToString("N"));
            foreach (var kv in files)
            {
                var path = Path.Combine(tmp, kv.Key.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, kv.Value);
            }
            File.WriteAllText(Path.Combine(tmp, Marker), "min_dll " + minDll.ToString(CultureInfo.InvariantCulture) + "\n", Encoding.ASCII);
            var dir = Dir(id, version);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.Move(tmp, dir);
        }

        /// <summary>Complete versions of a game on this PC, newest first, with the min_dll each needs.</summary>
        public List<(int version, int minDll)> Versions(string id)
        {
            var res = new List<(int, int)>();
            var parent = Path.Combine(Root, id);
            if (!Directory.Exists(parent)) return res;
            foreach (var d in Directory.GetDirectories(parent))
            {
                var name = Path.GetFileName(d);
                if (!name.StartsWith("v") || !int.TryParse(name.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out int v)) continue;
                var marker = Path.Combine(d, Marker);
                if (!File.Exists(marker)) continue;
                var text = File.ReadAllText(marker).Trim();
                if (!text.StartsWith("min_dll ") || !int.TryParse(text.Substring(8), NumberStyles.None, CultureInfo.InvariantCulture, out int minDll)) continue;
                res.Add((v, minDll));
            }
            return res.OrderByDescending(x => x.Item1).ToList();
        }

        /// <summary>Files of a saved version, keys relative to its folder (the marker left out).</summary>
        public Dictionary<string, byte[]> Load(string id, int version)
        {
            var dir = Dir(id, version);
            var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
            {
                var rel = f.Substring(dir.Length + 1).Replace(Path.DirectorySeparatorChar, '/');
                if (rel == Marker) continue;
                files[rel] = File.ReadAllBytes(f);
            }
            return files;
        }
    }
}
