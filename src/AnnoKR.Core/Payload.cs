using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace AnnoKR.Core
{
    [DataContract]
    public class KnownEdition
    {
        [DataMember(Name = "name")] public string Name;
        [DataMember(Name = "files")] public Dictionary<string, string> Files;
    }

    [DataContract]
    class KnownHashesFile
    {
        [DataMember(Name = "editions")] public List<KnownEdition> Editions = null;
    }

    /// <summary>Everything the patcher ships, read from payload.zip (built from the public repo at compile time):
    /// data/loca/&lt;RDA entry&gt;.tsv, data/he/texts_ko.json, data/known_hashes.json, fonts/, native/version.dll,
    /// assets/anno1404_logo.png.</summary>
    public class Payload
    {
        public int Version;
        public Dictionary<string, Dictionary<string, string>> Loca = new Dictionary<string, Dictionary<string, string>>();
        public Dictionary<string, string> HeTexts;
        public byte[] Font, FontLicense, VersionDll, Logo;
        public List<KnownEdition> KnownEditions;

        public const string ResourceName = "payload.zip";

        internal static readonly DataContractJsonSerializerSettings JsonSettings =
            new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true };

        internal static T ReadJson<T>(byte[] data)
        {
            using (var ms = new MemoryStream(data))
                return (T)new DataContractJsonSerializer(typeof(T), JsonSettings).ReadObject(ms);
        }

        public static Payload Load(Stream zip, int version)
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

            byte[] Need(string name)
            {
                if (!files.TryGetValue(name, out var b)) throw new InvalidDataException("payload: missing " + name);
                return b;
            }

            var p = new Payload { Version = version };
            foreach (var kv in files.Where(f => f.Key.StartsWith("data/loca/") && f.Key.EndsWith(".tsv")))
            {
                var entry = kv.Key.Substring("data/loca/".Length, kv.Key.Length - "data/loca/".Length - ".tsv".Length);
                p.Loca[entry] = Tsv.Parse(Encoding.UTF8.GetString(kv.Value));
            }
            p.Font = Need("fonts/GowunDodum-Regular.ttf");
            p.FontLicense = Need("fonts/GowunDodum-OFL.txt");
            p.VersionDll = Need("native/version.dll");
            p.Logo = Need("assets/anno1404_logo.png");
            p.HeTexts = ReadJson<Dictionary<string, string>>(Need("data/he/texts_ko.json"));
            p.KnownEditions = ReadJson<KnownHashesFile>(Need("data/known_hashes.json")).Editions ?? new List<KnownEdition>();
            return p;
        }

        /// <summary>Payload embedded in the running exe; version from the PatchVersion assembly metadata.</summary>
        public static Payload FromEmbedded()
        {
            var asm = Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();
            var s = asm.GetManifestResourceStream(ResourceName) ?? throw new InvalidDataException("payload.zip resource missing");
            var meta = asm.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "PatchVersion");
            int.TryParse(meta?.Value, out int v);
            using (s) return Load(s, v);
        }
    }
}
