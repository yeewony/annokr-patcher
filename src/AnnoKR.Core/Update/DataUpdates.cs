using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace AnnoKR.Core.Update
{
    /// <summary>Newer translation data offered for one game.</summary>
    public sealed class DataOffer
    {
        public string GameId;
        public DataRelease Release;
        /// <summary>The data needs a newer game DLL than this patcher has: show "새 패처가 필요합니다" instead of downloading.</summary>
        public bool NeedsNewPatcher;
        public int Version => Release.Version;
    }

    /// <summary>Decisions of the translation update (AGENTS.md "번역 업데이트 방식"): only data is downloaded, never code;
    /// anything that fails leaves the embedded (or earlier downloaded) data in use.</summary>
    public static class DataUpdates
    {
        /// <summary>The release's data for <paramref name="id"/> when it is newer than <paramref name="currentVersion"/>; else null.</summary>
        public static DataOffer Offer(DataManifest m, string id, int currentVersion)
        {
            if (m?.Games == null || currentVersion <= 0 || !m.Games.TryGetValue(id, out var r) || r.Version <= currentVersion) return null;
            return new DataOffer { GameId = id, Release = r, NeedsNewPatcher = r.MinDll > DllVersions.Of(id) };
        }

        /// <summary>A newer patcher build exists (never for development builds, version 0).</summary>
        public static bool PatcherOutdated(DataManifest m, int patcherVersion) =>
            patcherVersion > 0 && m?.Patcher != null && m.Patcher.Version > patcherVersion;

        public static string Sha256Hex(byte[] data)
        {
            using (var sha = SHA256.Create())
                return string.Concat(sha.ComputeHash(data).Select(b => b.ToString("x2")));
        }

        /// <summary>Checks a downloaded zip against the manifest, unpacks it and checks that it loads; returns its files.
        /// Throws InvalidDataException.</summary>
        public static Dictionary<string, byte[]> Accept(byte[] zip, DataRelease r, PatcherPayload payload, string id, out PatcherPayload updated)
        {
            if (zip.LongLength != r.Size) throw new InvalidDataException("받은 파일 크기가 목록과 다릅니다");
            if (Sha256Hex(zip) != r.Sha256) throw new InvalidDataException("받은 파일의 SHA256이 목록과 다릅니다");
            var files = DataStore.ReadZip(zip);
            if (DataStore.VersionOf(files) != r.Version) throw new InvalidDataException("받은 번역의 버전이 목록과 다릅니다");
            updated = payload.WithData(id, files);
            return files;
        }

        /// <summary>The payload with each game's newest saved data that is newer than the embedded one, loads, and fits
        /// this patcher's DLL. Saved versions that fail are skipped.</summary>
        public static PatcherPayload UseSaved(PatcherPayload payload, DataStore store)
        {
            foreach (var id in PatcherPayload.GameIds)
            {
                int current = payload.DataVersion(id);
                if (current == 0) continue;
                List<(int version, int minDll)> versions;
                try { versions = store.Versions(id); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { continue; }
                foreach (var (v, minDll) in versions)
                {
                    if (v <= current) break;
                    if (minDll > DllVersions.Of(id)) continue;
                    try
                    {
                        var files = store.Load(id, v);
                        if (DataStore.VersionOf(files) != v) continue;
                        payload = payload.WithData(id, files);
                        break;
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException
                                               || ex is System.Runtime.Serialization.SerializationException || ex is FormatException)
                    {
                        // broken copy: keep looking at older ones
                    }
                }
            }
            return payload;
        }
    }
}
