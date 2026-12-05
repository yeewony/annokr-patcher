using System.Collections.Generic;
using System.IO;
using System.Text;
using AnnoKR.Core.Games.Anno1404;

namespace AnnoKR.Core.Games.Anno2205
{
    /// <summary>The Anno 2205 part of payload.zip (games/anno2205/, built from annokr-db/anno2205/data at compile time):
    /// data/texts.tsv (GUID → Korean), data/fonts/&lt;font&gt;.json + .alpha.png per game font, data/known_hashes.json.</summary>
    public class Payload2205
    {
        public const string ZipFolder = "games/anno2205/";

        public int Version;
        public Dictionary<string, string> Texts;
        public Dictionary<string, FontPackMeta> FontMeta = new Dictionary<string, FontPackMeta>();
        public Dictionary<string, byte[]> FontAlpha = new Dictionary<string, byte[]>();
        public List<KnownEdition> KnownEditions;

        public static Payload2205 FromFiles(Dictionary<string, byte[]> files, int version)
        {
            byte[] Need(string name)
            {
                if (!files.TryGetValue(name, out var b)) throw new InvalidDataException("payload: missing " + ZipFolder + name);
                return b;
            }

            var p = new Payload2205 { Version = version };
            p.Texts = Tsv.Parse(Encoding.UTF8.GetString(Need("data/texts.tsv")));
            foreach (var f in Patch2205.Fonts)
            {
                p.FontMeta[f] = Json.Read<FontPackMeta>(Need("data/fonts/" + f + ".json"));
                p.FontAlpha[f] = Need("data/fonts/" + f + ".alpha.png");
            }
            p.KnownEditions = Json.Read<KnownHashesFile>(Need("data/known_hashes.json")).Editions ?? new List<KnownEdition>();
            return p;
        }
    }
}
