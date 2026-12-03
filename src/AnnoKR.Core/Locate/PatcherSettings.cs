using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace AnnoKR.Core.Locate
{
    /// <summary>%LOCALAPPDATA%\AnnoKR\settings.json — folders the user picked by hand, per game ID.</summary>
    [DataContract]
    public sealed class PatcherSettings
    {
        [DataMember(Name = "pickedDirs", Order = 1)] public Dictionary<string, string> PickedDirs = new Dictionary<string, string>();

        public static string PathIn(string localAppData) => Path.Combine(localAppData, "AnnoKR", "settings.json");

        /// <summary>Never throws: missing or corrupt settings give an empty object.</summary>
        public static PatcherSettings Load(ILocatorEnv env)
        {
            try
            {
                var text = env.ReadText(PathIn(env.LocalAppData));
                if (string.IsNullOrWhiteSpace(text)) return new PatcherSettings();
                var s = Json.Read<PatcherSettings>(Encoding.UTF8.GetBytes(text));
                if (s == null) return new PatcherSettings();
                if (s.PickedDirs == null) s.PickedDirs = new Dictionary<string, string>();
                return s;
            }
            catch (Exception) { return new PatcherSettings(); }
        }

        public void Save(string localAppData)
        {
            var path = PathIn(localAppData);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var tmp = path + ".tmp";
            using (var f = File.Create(tmp))
            using (var w = JsonReaderWriterFactory.CreateJsonWriter(f, Encoding.UTF8, true, true))
                new DataContractJsonSerializer(typeof(PatcherSettings), Json.Settings).WriteObject(w, this);
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }
    }
}
