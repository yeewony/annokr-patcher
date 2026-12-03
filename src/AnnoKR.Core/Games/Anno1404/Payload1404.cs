using System.Collections.Generic;
using System.IO;
using System.Linq;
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

    /// <summary>Everything the patcher ships, read from the games/anno1404/ part of payload.zip (built from the public repo at compile time):
    /// data/loca/&lt;RDA entry&gt;.tsv, data/he/texts_ko.json, data/known_hashes.json, fonts/, native/version.dll,
    /// assets/anno1404_logo.png (optional).</summary>
    public class Payload1404
    {
        public int Version;
        public Dictionary<string, Dictionary<string, string>> Loca = new Dictionary<string, Dictionary<string, string>>();
        public Dictionary<string, string> HeTexts;
        public byte[] Font, FontLicense, VersionDll, Logo;
        public List<KnownEdition> KnownEditions;

        /// <summary>Folder of this game inside the patcher's payload.zip.</summary>
        public const string ZipFolder = "games/anno1404/";

        /// <summary>Builds the payload from the zip's files; keys are paths relative to <see cref="ZipFolder"/>.</summary>
        public static Payload1404 FromFiles(Dictionary<string, byte[]> files, int version)
        {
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
    }
}
