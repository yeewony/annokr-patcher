using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;

namespace AnnoKR.Core.Update
{
    /// <summary>One game's translation data in the latest annokr-db release (manifest.json "games" entry).</summary>
    [DataContract]
    public sealed class DataRelease
    {
        /// <summary>Data version (the data/version.txt inside the zip).</summary>
        [DataMember(Name = "version")] public int Version;
        /// <summary>Lowest game DLL version (<see cref="DllVersions"/>) this data needs; 0 = no DLL needed.</summary>
        [DataMember(Name = "min_dll")] public int MinDll;
        /// <summary>Asset name of the zip in the same release ("anno2070-data.zip").</summary>
        [DataMember(Name = "file")] public string File;
        [DataMember(Name = "sha256")] public string Sha256;
        [DataMember(Name = "size")] public long Size;
    }

    /// <summary>Newest patcher build, for a notice only (the patcher itself is downloaded from the site).</summary>
    [DataContract]
    public sealed class PatcherRelease
    {
        [DataMember(Name = "version")] public int Version;
    }

    /// <summary>manifest.json of an annokr-db release:
    /// {"schema": 1, "games": {"anno2070": {"version": 2, "min_dll": 1, "file": "anno2070-data.zip", "sha256": "…", "size": n}, …},
    ///  "patcher": {"version": 1}}   ("patcher" may be left out).</summary>
    [DataContract]
    public sealed class DataManifest
    {
        public const int Schema1 = 1;
        public const string FileName = "manifest.json";
        /// <summary>Largest zip the patcher downloads.</summary>
        public const long MaxZipSize = 256L * 1024 * 1024;

        [DataMember(Name = "schema")] public int Schema;
        [DataMember(Name = "games")] public Dictionary<string, DataRelease> Games;
        [DataMember(Name = "patcher")] public PatcherRelease Patcher;

        static readonly Regex AssetName = new Regex(@"^[A-Za-z0-9][A-Za-z0-9._-]*\.zip$", RegexOptions.CultureInvariant);
        static readonly Regex Sha = new Regex("^[0-9a-f]{64}$", RegexOptions.CultureInvariant);

        /// <summary>Throws InvalidDataException for an unknown schema or an entry that is not usable.</summary>
        public static DataManifest Parse(byte[] json)
        {
            DataManifest m;
            try { m = Json.Read<DataManifest>(json); }
            catch (SerializationException ex) { throw new InvalidDataException("manifest.json을 읽지 못했습니다", ex); }
            if (m == null || m.Schema != Schema1) throw new InvalidDataException("manifest.json 형식(schema)이 이 패처와 맞지 않습니다");
            m.Games = m.Games ?? new Dictionary<string, DataRelease>();
            foreach (var kv in m.Games)
            {
                var r = kv.Value;
                if (r == null || r.Version < 1 || r.MinDll < 0 || r.File == null || !AssetName.IsMatch(r.File)
                    || r.Sha256 == null || !Sha.IsMatch(r.Sha256.ToLowerInvariant()) || r.Size <= 0 || r.Size > MaxZipSize)
                    throw new InvalidDataException("manifest.json의 " + kv.Key + " 항목이 올바르지 않습니다");
                r.Sha256 = r.Sha256.ToLowerInvariant();
            }
            return m;
        }
    }

    /// <summary>Version of each game's DLL built into this patcher (native/). Raise it when the DLL gains something
    /// translation data may rely on; a release whose min_dll is higher needs a new patcher.</summary>
    public static class DllVersions
    {
        static readonly Dictionary<string, int> versions = new Dictionary<string, int>
        {
            { "anno1404", 1 }, { "anno2070", 1 }, { "anno2205", 0 },
        };

        public static int Of(string id) => id != null && versions.TryGetValue(id, out var v) ? v : 0;
    }
}
