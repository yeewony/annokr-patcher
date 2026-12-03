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
        [DataMember(Name = "originalSha256", Order = 3)] public Dictionary<string, string> OriginalSha256 = new Dictionary<string, string>();
        [DataMember(Name = "outputSha256", Order = 4)] public Dictionary<string, string> OutputSha256 = new Dictionary<string, string>();
        [DataMember(Name = "addedFiles", Order = 5)] public List<string> AddedFiles = new List<string>();
        [DataMember(Name = "foreignVersionDllBackedUp", Order = 6)] public bool ForeignVersionDllBackedUp;
        /// <summary>True from just before the first game file is replaced until the install finishes.</summary>
        [DataMember(Name = "inProgress", Order = 7)] public bool InProgress;

        public void Save(string path)
        {
            var tmp = path + ".tmp";
            using (var f = File.Create(tmp))
            using (var w = JsonReaderWriterFactory.CreateJsonWriter(f, System.Text.Encoding.UTF8, true, true))
                new DataContractJsonSerializer(typeof(Manifest), Payload.JsonSettings).WriteObject(w, this);
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        public static Manifest Load(string path) => Payload.ReadJson<Manifest>(File.ReadAllBytes(path));
    }
}
