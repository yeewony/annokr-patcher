using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using AnnoKR.Core.Games.Anno1404;

namespace AnnoKR.Core
{
    /// <summary>The whole payload.zip embedded in the exe: one folder per game (games/&lt;id&gt;/...), each with its own
    /// version.txt (the data version of that game's translation).</summary>
    public class PatcherPayload
    {
        public const string ResourceName = "payload.zip";

        /// <summary>null when the zip has no games/anno1404/ folder.</summary>
        public Payload1404 Anno1404;

        public static PatcherPayload Load(Stream zip)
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

            var result = new PatcherPayload();
            var sub = SubFolder(files, Payload1404.ZipFolder);
            if (sub.Count > 0)
            {
                if (!sub.TryGetValue("version.txt", out var v) ||
                    !int.TryParse(Encoding.ASCII.GetString(v).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int version))
                    throw new InvalidDataException("payload: " + Payload1404.ZipFolder + "version.txt missing or not a number");
                result.Anno1404 = Payload1404.FromFiles(sub, version);
            }
            return result;
        }

        static Dictionary<string, byte[]> SubFolder(Dictionary<string, byte[]> files, string prefix) =>
            files.Where(f => f.Key.StartsWith(prefix)).ToDictionary(f => f.Key.Substring(prefix.Length), f => f.Value);

        /// <summary>Payload embedded in the running exe.</summary>
        public static PatcherPayload FromEmbedded()
        {
            using (var s = Host().GetManifestResourceStream(ResourceName) ?? throw new InvalidDataException("payload.zip resource missing"))
                return Load(s);
        }

        static Assembly Host() => Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();

        /// <summary>Patcher build number (build argument PatcherVersion; 0 = development build).</summary>
        public static int PatcherVersion
        {
            get
            {
                var meta = Host().GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "PatcherVersion");
                int.TryParse(meta?.Value, out int v);
                return v;
            }
        }
    }
}
