using System.Collections.Generic;
using System.IO;
using System.Text;
using AnnoKR.Core.Games;
using AnnoKR.Core.Games.Anno1404;

namespace AnnoKR.Core.Tests
{
    internal static class TestPayload
    {
        /// <summary>Payload equivalent to fixtures/mini_payload + the fake font fixtures_gen.py used.</summary>
        internal static Payload1404 Mini()
        {
            var dir = Path.Combine(Fixtures.Dir, "mini_payload");
            var p = new Payload1404
            {
                Version = 1,
                Font = Encoding.ASCII.GetBytes("GOWUNFONT"),
                FontLicense = Encoding.ASCII.GetBytes("OFL"),
                VersionDll = new byte[] { 0x4D, 0x5A, 1 },
                Logo = new byte[0],
                KnownEditions = new List<KnownEdition>(),
                HeTexts = Json.Read<Dictionary<string, string>>(File.ReadAllBytes(Path.Combine(dir, "data", "he", "texts_ko.json"))),
            };
            var loca = Path.Combine(dir, "data", "loca");
            foreach (var f in Directory.GetFiles(loca, "*.tsv", SearchOption.AllDirectories))
            {
                var rel = f.Substring(loca.Length + 1).Replace('\\', '/');
                p.Loca[rel.Substring(0, rel.Length - 4)] = Tsv.Parse(File.ReadAllText(f, Encoding.UTF8));
            }
            return p;
        }
    }
}
