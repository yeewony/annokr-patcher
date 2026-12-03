using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace AnnoKR.Core
{
    /// <summary>_annokr_backup\manifest.json — written last during install (its presence means "installed").</summary>
    [DataContract]
    public class Manifest
    {
        [DataMember(Name = "version", Order = 1)] public int Version;
        [DataMember(Name = "installedUtc", Order = 2)] public string InstalledUtc;
        [DataMember(Name = "originalSha256", Order = 3)] public Dictionary<string, string> OriginalSha256 = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        [DataMember(Name = "outputSha256", Order = 4)] public Dictionary<string, string> OutputSha256 = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        [DataMember(Name = "addedFiles", Order = 5)] public List<string> AddedFiles = new List<string>();
        [DataMember(Name = "foreignVersionDllBackedUp", Order = 6)] public bool ForeignVersionDllBackedUp;
        /// <summary>True from just before the first game file is replaced until the install finishes.</summary>
        [DataMember(Name = "inProgress", Order = 7)] public bool InProgress;
        /// <summary>Game ID (anno1404, anno2070, anno2205). Absent in v1/v2 installer manifests, which were all Anno 1404.</summary>
        [DataMember(Name = "game", Order = 8, EmitDefaultValue = false)] public string Game;
        /// <summary>Patcher build that wrote this manifest (absent in v1/v2 installer manifests).</summary>
        [DataMember(Name = "patcher", Order = 9, EmitDefaultValue = false)] public int? Patcher;

        public string GameOrDefault => Game ?? "anno1404";

        public void Save(string path)
        {
            var tmp = path + ".tmp";
            using (var f = File.Create(tmp))
            using (var w = JsonReaderWriterFactory.CreateJsonWriter(f, System.Text.Encoding.UTF8, true, true))
                new DataContractJsonSerializer(typeof(Manifest), Json.Settings).WriteObject(w, this);
            // Replace in one step so a crash never leaves the folder without a manifest.
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }

        /// <summary>Paths in the hash tables are looked up case-insensitively (Windows paths).</summary>
        public static Manifest Load(string path)
        {
            var m = Json.Read<Manifest>(File.ReadAllBytes(path));
            m.OriginalSha256 = IgnoreCase(m.OriginalSha256);
            m.OutputSha256 = IgnoreCase(m.OutputSha256);
            if (m.AddedFiles == null) m.AddedFiles = new List<string>();
            return m;
        }

        static Dictionary<string, string> IgnoreCase(Dictionary<string, string> d)
        {
            var r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (d != null) foreach (var kv in d) r[kv.Key] = kv.Value;
            return r;
        }
    }
}
