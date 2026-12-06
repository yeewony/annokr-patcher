using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using AnnoKR.Core.Games.Anno1404;
using AnnoKR.Core.Games.Anno2070;
using AnnoKR.Core.Games.Anno2205;

namespace AnnoKR.Core
{
    /// <summary>The whole payload.zip embedded in the exe: one folder per game (games/&lt;id&gt;/...), each with its own
    /// version.txt (the data version of that game's translation).</summary>
    public class PatcherPayload
    {
        public const string ResourceName = "payload.zip";

        /// <summary>null when the zip has no games/anno1404/ folder.</summary>
        public Payload1404 Anno1404;
        /// <summary>null when the zip has no games/anno2070/ folder.</summary>
        public Payload2070 Anno2070;
        /// <summary>null when the zip has no games/anno2205/ folder.</summary>
        public Payload2205 Anno2205;

        /// <summary>Each game's files as they were read (keys relative to games/&lt;id&gt;/), so one game's data can be
        /// swapped for downloaded data while its code (native/) stays the embedded one.</summary>
        readonly Dictionary<string, Dictionary<string, byte[]>> parts = new Dictionary<string, Dictionary<string, byte[]>>();

        public static readonly string[] GameIds = { "anno1404", "anno2070", "anno2205" };

        public static PatcherPayload Load(Stream zip)
        {
            var files = new Dictionary<string, byte[]>();
            using (var z = new ZipArchive(zip, ZipArchiveMode.Read, true))
                foreach (var e in z.Entries.Where(e => e.Length > 0 || !e.FullName.EndsWith("/")))
                    using (var s = e.Open())
                    using (var ms = new MemoryStream())
                    {
                        s.CopyTo(ms);
                        files[e.FullName.Replace('\\', '/')] = ms.ToArray();
                    }

            var result = new PatcherPayload();
            foreach (var id in GameIds)
            {
                var sub = SubFolder(files, "games/" + id + "/");
                if (sub.Count > 0) result.SetGame(id, sub);
            }
            return result;
        }

        void SetGame(string id, Dictionary<string, byte[]> sub)
        {
            var folder = "games/" + id + "/";
            int v = ReadVersion(sub, folder);
            switch (id)
            {
                case "anno1404": Anno1404 = Payload1404.FromFiles(sub, v); break;
                case "anno2070": Anno2070 = Payload2070.FromFiles(sub, v); break;
                case "anno2205": Anno2205 = Payload2205.FromFiles(sub, v); break;
                default: throw new ArgumentException("unknown game " + id);
            }
            parts[id] = sub;
        }

        /// <summary>Translation data version of a game in this payload; 0 when the game is not in it.</summary>
        public int DataVersion(string id) =>
            parts.TryGetValue(id, out var sub) ? ReadVersion(sub, "games/" + id + "/") : 0;

        /// <summary>A copy of this payload whose <paramref name="id"/> part uses <paramref name="data"/> (the files of an
        /// annokr-db &lt;id&gt;/data folder, keys relative to it, version.txt included) instead of the embedded data.
        /// Everything outside data/ (native/version.dll) stays the embedded one; files that are programs are refused.
        /// 1404 keeps its font in fonts/ (data/fonts/* of the download go there). Throws InvalidDataException when
        /// the data does not load.</summary>
        public PatcherPayload WithData(string id, IDictionary<string, byte[]> data)
        {
            if (!parts.TryGetValue(id, out var embedded)) throw new InvalidDataException(id + ": 내장 데이터가 없습니다");
            var sub = embedded.Where(kv => !kv.Key.StartsWith("data/") && kv.Key != "version.txt")
                              .ToDictionary(kv => kv.Key, kv => kv.Value);
            foreach (var kv in data)
            {
                if (IsProgram(kv.Key)) throw new InvalidDataException("번역 데이터에 실행 파일이 있습니다: " + kv.Key);
                var key = kv.Key == "version.txt" ? kv.Key
                        : id == "anno1404" && kv.Key.StartsWith("fonts/") ? kv.Key
                        : "data/" + kv.Key;
                sub[key] = kv.Value;
            }
            var copy = new PatcherPayload();
            foreach (var kv in parts) if (kv.Key != id) copy.SetGame(kv.Key, kv.Value);
            copy.SetGame(id, sub);
            return copy;
        }

        static readonly string[] ProgramExtensions = { ".dll", ".exe", ".asi", ".sys", ".bat", ".cmd", ".ps1", ".vbs", ".js", ".scr", ".com", ".msi" };

        /// <summary>A file name whose extension Windows (or a game) would run or load as code.</summary>
        public static bool IsProgram(string name) =>
            ProgramExtensions.Any(x => name.EndsWith(x, StringComparison.OrdinalIgnoreCase));

        static int ReadVersion(Dictionary<string, byte[]> sub, string folder)
        {
            if (!sub.TryGetValue("version.txt", out var v) ||
                !int.TryParse(Encoding.ASCII.GetString(v).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int version))
                throw new InvalidDataException("payload: " + folder + "version.txt missing or not a number");
            return version;
        }

        static Dictionary<string, byte[]> SubFolder(Dictionary<string, byte[]> files, string prefix) =>
            files.Where(f => f.Key.StartsWith(prefix)).ToDictionary(f => f.Key.Substring(prefix.Length), f => f.Value);

        /// <summary>Payload embedded in the running exe.</summary>
        public static PatcherPayload FromEmbedded()
        {
            using (var s = Host().GetManifestResourceStream(ResourceName) ?? throw new InvalidDataException("payload.zip resource missing"))
                return Load(s);
        }

        static Assembly Host() => Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();

        /// <summary>Patcher build number (build argument PatcherVersion; 0 = development build).</summary>
        public static int PatcherVersion
        {
            get
            {
                var meta = Host().GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "PatcherVersion");
                int.TryParse(meta?.Value, out int v);
                return v;
            }
        }
    }
}
