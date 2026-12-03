using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;

namespace AnnoKR.Core.Tests
{
    /// <summary>Paths and expected values produced by games/1404/tests/fixtures_gen.py.</summary>
    internal static class Fixtures
    {
        public static string Dir => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "fixtures");
        public static string Path20 => Path.Combine(Dir, "v20_small.rda");
        public static string Path22 => Path.Combine(Dir, "v22_small.rda");
        public static string Db22 => Path.Combine(Dir, "v22_file.db");

        public static string Json => File.ReadAllText(Path.Combine(Dir, "expected.json"), Encoding.UTF8);

        static Dictionary<string, string> All()
        {
            var settings = new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true };
            var ser = new DataContractJsonSerializer(typeof(Dictionary<string, string>), settings);
            using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(Json)))
                return (Dictionary<string, string>)ser.ReadObject(ms);
        }

        /// <summary>Files of one archive ("v20" / "v22"), in generation order.</summary>
        public static Dictionary<string, byte[]> Files(string section)
        {
            var res = new Dictionary<string, byte[]>();
            foreach (var kv in All())
                if (kv.Key.StartsWith(section + "|"))
                    res[kv.Key.Substring(section.Length + 1)] = Convert.FromBase64String(kv.Value);
            return res;
        }

        public static string Value(string key) => All()[key];

        public static byte[] Hex(string hex)
        {
            var b = new byte[hex.Length / 2];
            for (int i = 0; i < b.Length; i++) b[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
            return b;
        }

        public static string TempDir()
        {
            var d = Path.Combine(Path.GetTempPath(), "annokr-test-" + Guid.NewGuid().ToString("N").Substring(0, 8), "테스트 게임");
            Directory.CreateDirectory(d);
            return d;
        }
    }
}
