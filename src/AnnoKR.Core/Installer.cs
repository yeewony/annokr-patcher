using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace AnnoKR.Core
{
    public enum InstallState { NotInstalled, Installed, UpdateDetected, Abnormal, Interrupted }

    public class Status
    {
        public InstallState State;
        public int? InstalledVersion;
        public string GameVersion;
        /// <summary>Abnormal: patch traces. UpdateDetected: relative paths of the files the game replaced.</summary>
        public List<string> Problems = new List<string>();
        /// <summary>Our version.dll / korean_fonts are present without an install record.</summary>
        public bool HasOurLeftovers;
    }

    public class DryRunResult
    {
        public bool Ok;
        public string Report;
    }

    public class GameRunningException : Exception
    {
        public GameRunningException() : base("게임이 실행 중입니다. 게임을 종료한 뒤 다시 시도하세요.") { }
    }

    public class ForeignVersionDllException : Exception
    {
        public ForeignVersionDllException() : base("게임 폴더에 다른 모드의 version.dll이 있습니다.") { }
    }

    public class RollbackFailedException : Exception
    {
        public RollbackFailedException(Exception inner)
            : base("설치가 실패했고 원래대로 되돌리지도 못했습니다. 원본 백업은 게임 폴더의 _annokr_backup에 남아 있습니다. 게임을 종료하고 이 창을 다시 연 뒤 [복구]를 누르세요.", inner) { }
    }

    public class NotOriginalException : Exception
    {
        public List<string> Traces;
        public NotOriginalException(List<string> traces)
            : base("게임 파일이 원본이 아닙니다(이미 다른 패치가 적용됨). 게임 파일 검사로 원본을 복구한 뒤 다시 실행하세요.") { Traces = traces; }
    }

    /// <summary>Install / uninstall / dry run for one game folder (design 5.2).</summary>
    public class Installer
    {
        public const string BackupDirName = "_annokr_backup", TempDirName = "_annokr_tmp";
        public const string ForeignDllBackup = "version.dll.foreign", OurDllProduct = "AnnoKR Hook";
        static readonly string[] Added = { "version.dll", @"korean_fonts\GowunDodum-Regular.ttf", @"korean_fonts\GowunDodum-OFL.txt" };

        readonly string root;
        readonly Payload payload;
        readonly Func<bool> isGameRunning;

        /// <summary>Test hook: called with the relative path just before each target file is replaced.</summary>
        internal Action<string> BeforeReplaceHook = null;
        /// <summary>Test hook: called just before the post-install check.</summary>
        internal Action BeforeVerifyHook = null;

        public const string StepVerify = "설치 확인";

        public Installer(string gameRoot, Payload p, Func<bool> isGameRunning)
        {
            root = gameRoot;
            payload = p;
            this.isGameRunning = isGameRunning;
        }

        string BackupDir => Path.Combine(root, BackupDirName);
        string ManifestPath => Path.Combine(BackupDir, "manifest.json");
        string P(string rel) => Path.Combine(root, rel);

        public static string Sha256(string path)
        {
            using (var s = File.OpenRead(path))
            using (var h = SHA256.Create())
                return BitConverter.ToString(h.ComputeHash(s)).Replace("-", "").ToLowerInvariant();
        }

        public static bool IsOurDll(string path, byte[] shipped)
        {
            if (!File.Exists(path)) return false;
            try
            {
                if (FileVersionInfo.GetVersionInfo(path).ProductName == OurDllProduct) return true;
            }
            catch (Exception) { }
            return shipped != null && File.ReadAllBytes(path).SequenceEqual(shipped);
        }

        string GameVersion()
        {
            try { return FileVersionInfo.GetVersionInfo(P("Anno1404Addon.exe")).FileVersion; }
            catch (Exception) { return null; }
        }

        public Status Detect()
        {
            var st = new Status { GameVersion = GameVersion() };
            if (File.Exists(ManifestPath))
            {
                var m = Manifest.Load(ManifestPath);
                st.InstalledVersion = m.Version;
                if (m.InProgress)
                {
                    st.State = InstallState.Interrupted;
                    st.Problems.Add("설치가 중간에 멈췄습니다. [복구]로 원본을 되돌릴 수 있습니다.");
                    return st;
                }
                st.Problems = GameFiles.Relative.Where(r => !File.Exists(P(r)) || !m.OutputSha256.TryGetValue(r, out var h) || Sha256(P(r)) != h).ToList();
                st.State = st.Problems.Count == 0 ? InstallState.Installed : InstallState.UpdateDetected;
                return st;
            }
            st.Problems = PatchTraces.Find(GameFiles.In(root));
            st.HasOurLeftovers = IsOurDll(P("version.dll"), payload.VersionDll) || File.Exists(P(Added[1]));
            if (st.HasOurLeftovers) st.Problems.Add("한글패치 파일(version.dll, korean_fonts)이 설치 기록 없이 남아 있음");
            st.State = st.Problems.Count == 0 ? InstallState.NotInstalled : InstallState.Abnormal;
            return st;
        }

        /// <summary>Delete our version.dll / korean_fonts / logs left behind without an install record.</summary>
        public void RemoveLeftovers()
        {
            if (isGameRunning()) throw new GameRunningException();
            if (File.Exists(ManifestPath)) throw new InvalidOperationException("설치 기록이 있습니다. [제거]를 사용하세요.");
            if (IsOurDll(P("version.dll"), payload.VersionDll)) { Unprotect(P("version.dll")); File.Delete(P("version.dll")); }
            DeleteAddedFonts();
        }

        void DeleteAddedFonts()
        {
            TryDelete(P(Added[1])); TryDelete(P(Added[2])); TryDelete(P(@"korean_fonts\warm_fonts.bin"));
            TryDeleteEmptyDir(P("korean_fonts"));
            foreach (var log in Directory.GetFiles(root, "annokr_hook_*.log")) TryDelete(log);
        }

        /// <summary>Copy src over dst (clearing read-only on dst first) and confirm the content hash.</summary>
        static bool RestoreChecked(string src, string dst, string sha)
        {
            try
            {
                if (File.Exists(dst)) Unprotect(dst);
                File.Copy(src, dst, true);
                return sha == null || Sha256(dst) == sha;
            }
            catch (Exception) { return false; }
        }

        public void Install(IProgress<string> progress, bool acceptForeignDll)
        {
            if (isGameRunning()) throw new GameRunningException();
            var st = Detect();
            if (st.State == InstallState.Abnormal) throw new NotOriginalException(st.Problems);

            bool fresh = st.State == InstallState.NotInstalled;
            Manifest old = fresh ? null : Manifest.Load(ManifestPath);
            var m = fresh ? new Manifest() : Manifest.Load(ManifestPath);
            var dll = P("version.dll");
            bool foreign = File.Exists(dll) && !IsOurDll(dll, payload.VersionDll);
            if (foreign && !acceptForeignDll) throw new ForeignVersionDllException();

            if (st.State == InstallState.UpdateDetected)
            {
                var traces = PatchTraces.Find(GameFiles.In(root), st.Problems);
                if (traces.Count > 0) throw new NotOriginalException(traces);
            }
            if (!fresh)
                foreach (var rel in GameFiles.Relative.Where(r => !(st.State == InstallState.UpdateDetected && st.Problems.Contains(r))))
                    if (!File.Exists(Path.Combine(BackupDir, rel)) || Sha256(Path.Combine(BackupDir, rel)) != m.OriginalSha256[rel])
                        throw new InvalidDataException("백업 파일이 손상되었습니다: " + rel + ". 게임 파일 검사로 원본을 복구한 뒤 다시 실행하세요.");

            var tmp = Path.Combine(root, TempDirName);
            var replaced = new List<string>();
            var prevSha = new Dictionary<string, string>();
            var rebacked = new Dictionary<string, string>();   // update: rel -> previous backup copy
            bool keepTemp = false;
            try
            {
                progress?.Report("원본 백업");
                Directory.CreateDirectory(BackupDir);
                var toBackup = fresh ? GameFiles.Relative.ToList() : st.State == InstallState.UpdateDetected ? st.Problems : new List<string>();
                foreach (var rel in toBackup)
                {
                    var b = Path.Combine(BackupDir, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(b));
                    if (!fresh && File.Exists(b)) { var o = b + ".old"; Unprotect(b); File.Copy(b, o, true); rebacked[rel] = o; }
                    if (File.Exists(b)) Unprotect(b);
                    File.Copy(P(rel), b, true);
                    Unprotect(b);
                    m.OriginalSha256[rel] = Sha256(b);
                }
                if (foreign)
                {
                    var fb = Path.Combine(BackupDir, ForeignDllBackup);
                    if (File.Exists(fb)) Unprotect(fb);
                    File.Copy(dll, fb, true);
                    m.ForeignVersionDllBackedUp = true;
                }

                progress?.Report("패치 파일 만들기");
                if (Directory.Exists(tmp)) DeleteDir(tmp);
                var outFiles = GameFiles.In(tmp);
                PatchBuilder.Build(GameFiles.In(BackupDir), outFiles, payload, progress);
                PatchBuilder.Verify(outFiles, payload);

                progress?.Report("게임 파일 교체");
                m.InProgress = true;
                m.Version = payload.Version;
                m.Save(ManifestPath);
                foreach (var rel in GameFiles.Relative)
                {
                    BeforeReplaceHook?.Invoke(rel);
                    if (!fresh)
                    {
                        var prev = Path.Combine(tmp, "prev", rel);
                        Directory.CreateDirectory(Path.GetDirectoryName(prev));
                        File.Copy(P(rel), prev, true);
                        Unprotect(prev);
                        prevSha[rel] = Sha256(prev);
                    }
                    replaced.Add(rel);
                    Unprotect(P(rel));
                    File.Copy(Path.Combine(tmp, rel), P(rel), true);
                    m.OutputSha256[rel] = Sha256(P(rel));
                }

                progress?.Report("글꼴·보조 파일 복사");
                Directory.CreateDirectory(P("korean_fonts"));
                if (File.Exists(dll)) Unprotect(dll);
                File.WriteAllBytes(dll, payload.VersionDll);
                File.WriteAllBytes(P(Added[1]), payload.Font);
                File.WriteAllBytes(P(Added[2]), payload.FontLicense);
                m.AddedFiles = Added.ToList();

                progress?.Report(StepVerify);
                BeforeVerifyHook?.Invoke();
                foreach (var rel in GameFiles.Relative)
                    if (Sha256(P(rel)) != m.OutputSha256[rel])
                        throw new InvalidDataException("설치 확인 실패: " + rel + " 내용이 예상과 다릅니다.");
                if (!File.ReadAllBytes(dll).SequenceEqual(payload.VersionDll) || !File.ReadAllBytes(P(Added[1])).SequenceEqual(payload.Font))
                    throw new InvalidDataException("설치 확인 실패: version.dll 또는 글꼴 파일이 다릅니다.");
                m.InstalledUtc = DateTime.UtcNow.ToString("o");
                m.InProgress = false;
                m.Save(ManifestPath);
            }
            catch (Exception ex)
            {
                // Put back what was there before, and only discard backups once that is confirmed.
                bool ok = true;
                foreach (var rel in replaced)
                    ok &= fresh ? RestoreChecked(Path.Combine(BackupDir, rel), P(rel), m.OriginalSha256[rel])
                                : RestoreChecked(Path.Combine(tmp, "prev", rel), P(rel), prevSha.TryGetValue(rel, out var ps) ? ps : null);
                if (!ok)
                {
                    keepTemp = true;
                    try { m.InProgress = true; m.Save(ManifestPath); } catch (Exception) { }
                    throw new RollbackFailedException(ex);
                }
                foreach (var kv in rebacked) TryCopy(kv.Value, Path.Combine(BackupDir, kv.Key));
                if (fresh)
                {
                    if (m.ForeignVersionDllBackedUp) TryCopy(Path.Combine(BackupDir, ForeignDllBackup), dll);
                    else if (IsOurDll(dll, payload.VersionDll)) TryDelete(dll);
                    TryDelete(P(Added[1])); TryDelete(P(Added[2])); TryDeleteEmptyDir(P("korean_fonts"));
                    TryDeleteDir(BackupDir);
                }
                else
                {
                    try { old.Save(ManifestPath); } catch (Exception) { }
                }
                throw;
            }
            finally
            {
                if (!keepTemp) TryDeleteDir(tmp);
                foreach (var o in rebacked.Values) TryDelete(o);
            }
        }

        /// <summary>Restore originals and remove our files. Also the recovery path after an interrupted install.
        /// A file the game replaced since install (hash differs from our output, no patch traces) is left as is.</summary>
        public void Uninstall(IProgress<string> progress)
        {
            if (isGameRunning()) throw new GameRunningException();
            if (!File.Exists(ManifestPath)) throw new InvalidOperationException("한글패치가 설치되어 있지 않습니다.");
            var m = Manifest.Load(ManifestPath);
            progress?.Report("백업 확인");
            foreach (var rel in GameFiles.Relative)
                if (!File.Exists(Path.Combine(BackupDir, rel)) || Sha256(Path.Combine(BackupDir, rel)) != m.OriginalSha256[rel])
                    throw new InvalidDataException("백업 파일이 손상되었습니다: " + rel + ". 게임 파일 검사로 원본을 복구하세요.");
            var keep = new HashSet<string>();
            if (!m.InProgress)
            {
                var changed = GameFiles.Relative.Where(r => File.Exists(P(r)) && (!m.OutputSha256.TryGetValue(r, out var h) || Sha256(P(r)) != h)).ToList();
                if (changed.Count > 0)
                {
                    var traces = PatchTraces.Find(GameFiles.In(root), changed);
                    foreach (var r in changed.Where(r => !traces.Any(t => t.StartsWith(r + ":")))) keep.Add(r);
                }
            }
            progress?.Report("원본 복원");
            var failed = GameFiles.Relative.Where(r => !keep.Contains(r))
                                           .Where(r => !RestoreChecked(Path.Combine(BackupDir, r), P(r), m.OriginalSha256[r])).ToList();
            if (failed.Count > 0)
                throw new IOException("원본으로 되돌리지 못한 파일: " + string.Join(", ", failed) + ". 게임을 종료하고 다시 시도하세요(백업은 그대로 있습니다).");
            progress?.Report("추가 파일 삭제");
            var dll = P("version.dll");
            if (m.ForeignVersionDllBackedUp)
            {
                if (!File.Exists(dll) || IsOurDll(dll, payload.VersionDll)) RestoreChecked(Path.Combine(BackupDir, ForeignDllBackup), dll, null);
            }
            else if (IsOurDll(dll, payload.VersionDll)) { Unprotect(dll); File.Delete(dll); }
            DeleteAddedFonts();
            TryDeleteDir(Path.Combine(root, TempDirName));
            DeleteDir(BackupDir);
        }

        public DryRunResult DryRun(string outDir, IProgress<string> progress)
        {
            Directory.CreateDirectory(outDir);
            bool installed = File.Exists(ManifestPath);
            var input = GameFiles.In(installed ? BackupDir : root);
            var sha = GameFiles.Relative.Where(r => File.Exists(Path.Combine(input.Root, r)))
                                        .ToDictionary(r => r, r => Sha256(Path.Combine(input.Root, r)));
            var edition = payload.KnownEditions.FirstOrDefault(ed => GameFiles.Relative.All(r =>
                sha.TryGetValue(r, out var h) && ed.Files.TryGetValue(r.Replace('\\', '/'), out var k) && k == h));
            progress?.Report("원본 판정");
            var traces = PatchTraces.Find(input);
            BuildStats stats = null;
            if (traces.Count == 0)
            {
                var outFiles = GameFiles.In(outDir);
                stats = PatchBuilder.Build(input, outFiles, payload, progress);
                PatchBuilder.Verify(outFiles, payload);
            }
            var report = DryRunReport.Render(root, payload.Version, stats, sha, edition, Added, traces);
            File.WriteAllText(Path.Combine(outDir, "report.txt"), report, new System.Text.UTF8Encoding(true));
            return new DryRunResult { Ok = traces.Count == 0, Report = report };
        }

        static void Unprotect(string path) => File.SetAttributes(path, FileAttributes.Normal);

        static void DeleteDir(string dir)
        {
            foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories)) Unprotect(f);
            Directory.Delete(dir, true);
        }

        static void TryCopy(string src, string dst) { try { if (File.Exists(src)) File.Copy(src, dst, true); } catch (Exception) { } }
        static void TryDelete(string f) { try { if (File.Exists(f)) { Unprotect(f); File.Delete(f); } } catch (Exception) { } }
        static void TryDeleteDir(string d) { try { if (Directory.Exists(d)) DeleteDir(d); } catch (Exception) { } }
        static void TryDeleteEmptyDir(string d) { try { if (Directory.Exists(d) && !Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d); } catch (Exception) { } }
    }
}
