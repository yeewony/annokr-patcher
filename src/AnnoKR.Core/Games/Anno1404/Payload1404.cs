using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;
using AnnoKR.Core.Games;

namespace AnnoKR.Core.Games.Anno1404
{
    [DataContract]
    class KnownHashesFile
    {
        [DataMember(Name = "editions")] public List<KnownEdition> Editions = null;
    }

    /// <summary>Everything the patcher ships, read from payload.zip (built from the public repo at compile time):
    /// data/loca/&lt;RDA entry&gt;.tsv, data/he/texts_ko.json, data/known_hashes.json, fonts/, native/version.dll,
    /// assets/anno1404_logo.png (optional).</summary>
    public class Payload1404
    {
        public int Version;
        public Dictionary<string, Dictionary<string, string>> Loca = new Dictionary<string, Dictionary<string, string>>();
        public Dictionary<string, string> HeTexts;
        public byte[] Font, FontLicense, VersionDll, Logo;
        public List<KnownEdition> KnownEditions;

        public const string ResourceName = "payload.zip";

        public static Payload1404 Load(Stream zip, int version)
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

            var p = new Payload1404 { Version = version };
            foreach (var kv in files.Where(f => f.Key.StartsWith("data/loca/") && f.Key.EndsWith(".tsv")))
            {
                var entry = kv.Key.Substring("data/loca/".Length, kv.Key.Length - "data/loca/".Length - ".tsv".Length);
                p.Loca[entry] = Tsv.Parse(Encoding.UTF8.GetString(kv.Value));
            }
            p.Font = Need("fonts/GowunDodum-Regular.ttf");
            p.FontLicense = Need("fonts/GowunDodum-OFL.txt");
            p.VersionDll = Need("native/version.dll");
            p.Logo = files.TryGetValue("assets/anno1404_logo.png", out var logo) ? logo : null;
            p.HeTexts = Json.Read<Dictionary<string, string>>(Need("data/he/texts_ko.json"));
            p.KnownEditions = Json.Read<KnownHashesFile>(Need("data/known_hashes.json")).Editions ?? new List<KnownEdition>();
            return p;
        }

        /// <summary>Payload embedded in the running exe; version from the PatchVersion assembly metadata.</summary>
        public static Payload1404 FromEmbedded()
        {
            var asm = Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();
            var s = asm.GetManifestResourceStream(ResourceName) ?? throw new InvalidDataException("payload.zip resource missing");
            var meta = asm.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "PatchVersion");
            int.TryParse(meta?.Value, out int v);
            using (s) return Load(s, v);
        }
    }
}
