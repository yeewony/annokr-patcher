using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.Serialization;

namespace AnnoKR.Core.Update
{
    /// <summary>Where release files come from: the latest annokr-db GitHub release, or (development builds) a folder.</summary>
    public interface IDataSource
    {
        /// <summary>The bytes of one release file ("manifest.json", "anno2070-data.zip"), at most <paramref name="maxBytes"/>.</summary>
        byte[] Get(string name, long maxBytes);
    }

    /// <summary>A folder holding manifest.json and the zips (for testing a release before it is published).</summary>
    public sealed class FolderSource : IDataSource
    {
        readonly string dir;
        public FolderSource(string dir) { this.dir = dir; }

        public byte[] Get(string name, long maxBytes)
        {
            var path = Path.Combine(dir, Path.GetFileName(name));
            if (new FileInfo(path).Length > maxBytes) throw new InvalidDataException(name + "이(가) 너무 큽니다");
            return File.ReadAllBytes(path);
        }
    }

    /// <summary>The latest release of github.com/yeewony/annokr-db, through the public API (no sign-in, no token).</summary>
    public sealed class GitHubReleaseSource : IDataSource
    {
        public const string LatestApi = "https://api.github.com/repos/yeewony/annokr-db/releases/latest";
        /// <summary>Only files of this repository's releases are downloaded.</summary>
        public const string DownloadPrefix = "https://github.com/yeewony/annokr-db/releases/download/";
        const string UserAgent = "AnnoKR-Patcher";

        [DataContract]
        sealed class Release
        {
            [DataMember(Name = "assets")] public List<Asset> Assets = null;
        }

        [DataContract]
        sealed class Asset
        {
            [DataMember(Name = "name")] public string Name = null;
            [DataMember(Name = "browser_download_url")] public string Url = null;
        }

        readonly int timeoutMs;
        Dictionary<string, string> assets;

        public GitHubReleaseSource(int timeoutMs = 15000) { this.timeoutMs = timeoutMs; }

        public byte[] Get(string name, long maxBytes)
        {
            if (assets == null)
            {
                var release = Json.Read<Release>(Download(LatestApi, 1024 * 1024, "application/vnd.github+json"));
                assets = (release?.Assets ?? new List<Asset>())
                    .Where(a => a?.Name != null && a.Url != null && a.Url.StartsWith(DownloadPrefix, StringComparison.Ordinal))
                    .GroupBy(a => a.Name).ToDictionary(g => g.Key, g => g.First().Url);
            }
            if (!assets.TryGetValue(name, out var url)) throw new InvalidDataException("최신 릴리즈에 " + name + "이(가) 없습니다");
            return Download(url, maxBytes, "application/octet-stream");
        }

        byte[] Download(string url, long maxBytes, string accept)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = UserAgent;
            req.Accept = accept;
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.AllowAutoRedirect = true;
            using (var resp = (HttpWebResponse)req.GetResponse())
            {
                if (!resp.ResponseUri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("https가 아닌 주소로 옮겨졌습니다");
                if (resp.ContentLength > maxBytes) throw new InvalidDataException("받을 파일이 너무 큽니다");
                using (var s = resp.GetResponseStream())
                using (var ms = new MemoryStream())
                {
                    var buf = new byte[81920];
                    int n;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0)
                    {
                        if (ms.Length + n > maxBytes) throw new InvalidDataException("받을 파일이 너무 큽니다");
                        ms.Write(buf, 0, n);
                    }
                    return ms.ToArray();
                }
            }
        }
    }
}
