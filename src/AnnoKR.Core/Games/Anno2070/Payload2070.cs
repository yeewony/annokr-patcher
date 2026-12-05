using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using AnnoKR.Core.Games.Anno1404;

namespace AnnoKR.Core.Games.Anno2070
{
    /// <summary>The Anno 2070 part of payload.zip (games/anno2070/, built from annokr-db/anno2070/data and native/out at
    /// compile time): data/loca/eng/txt/&lt;file&gt;.tsv, data/fonts/annokr_{head,body,text}.ttf, data/known_hashes.json,
    /// native/version.dll.</summary>
    public class Payload2070
    {
        public const string ZipFolder = "games/anno2070/";
        const string LocaDir = "data/loca/eng/txt/";
        public static readonly string[] FontFiles = { "annokr_head.ttf", "annokr_body.ttf", "annokr_text.ttf" };

        public int Version;
        /// <summary>file below data/loca/eng/txt/ ("interface.txt", "addon/credits.txt") → key → Korean</summary>
        public Dictionary<string, Dictionary<string, string>> Loca = new Dictionary<string, Dictionary<string, string>>();
        public Dictionary<string, byte[]> Fonts = new Dictionary<string, byte[]>();
        public byte[] VersionDll;
        public List<KnownEdition> KnownEditions;

        public static Payload2070 FromFiles(Dictionary<string, byte[]> files, int version)
        {
            byte[] Need(string name)
            {
                if (!files.TryGetValue(name, out var b)) throw new InvalidDataException("payload: missing " + ZipFolder + name);
                return b;
            }

            var p = new Payload2070 { Version = version };
            foreach (var kv in files.Where(f => f.Key.StartsWith(LocaDir) && f.Key.EndsWith(".tsv")).OrderBy(f => f.Key, System.StringComparer.Ordinal))
                p.Loca[kv.Key.Substring(LocaDir.Length, kv.Key.Length - LocaDir.Length - ".tsv".Length)] = Tsv.Parse(Encoding.UTF8.GetString(kv.Value));
            foreach (var f in FontFiles) p.Fonts[f] = Need("data/fonts/" + f);
            p.VersionDll = Need("native/version.dll");
            p.KnownEditions = Json.Read<KnownHashesFile>(Need("data/known_hashes.json")).Editions ?? new List<KnownEdition>();
            return p;
        }
    }
}
