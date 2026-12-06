using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using AnnoKR.Core.Games;

namespace AnnoKR.Core
{
    public enum InstallState
    {
        NotInstalled, Installed, UpdateDetected, Abnormal, Interrupted,
        /// <summary>A newer data version than this patcher carries is installed. Only uninstall is allowed.</summary>
        NewerInstalled,
        /// <summary>The install record belongs to another game. Nothing is allowed.</summary>
        OtherGame,
    }

    public class Status
    {
        public InstallState State;
        public int? InstalledVersion;
        public string GameVersion;
        /// <summary>Abnormal: patch traces. UpdateDetected: relative paths of the files the game replaced.</summary>
        public List<string> Problems = new List<string>();
        /// <summary>Our added files are present without an install record.</summary>
        public bool HasOurLeftovers;
        /// <summary>NotInstalled: target files that will be installed from an original copy (IGameModule.OriginalCopies).</summary>
        public List<string> OriginalCopies = new List<string>();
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

        readonly string root;
        readonly IGameModule module;
        readonly Func<bool> isGameRunning;

        /// <summary>Patcher build number, written to the manifest's patcher field on install (0 = development build).</summary>
        public int PatcherVersion { get; }

        /// <summary>Test hook: called with the relative path just before each target file is replaced.</summary>
        internal Action<string> BeforeReplaceHook = null;
        /// <summary>Test hook: called just before the post-install check.</summary>
        internal Action BeforeVerifyHook = null;

        public const string StepVerify = "설치 확인";

        public Installer(string gameRoot, IGameModule module, Func<bool> isGameRunning, int patcherVersion = 0)
        {
            root = gameRoot;
            this.module = module;
            this.isGameRunning = isGameRunning;
            PatcherVersion = patcherVersion;
        }

        const string OtherGameMessage = "다른 게임의 설치 기록입니다.";

        string BackupDir => Path.Combine(root, BackupDirName);
        string ManifestPath => Path.Combine(BackupDir, "manifest.json");
        string P(string rel) => Path.Combine(root, rel);
        string[] Targets => module.TargetFiles;
        /// <summary>Backup of another mod's DLL that had the proxy DLL's name.</summary>
        string ForeignDllBackupPath => Path.Combine(BackupDir, module.ProxyDll.RelPath + ".foreign");
        IEnumerable<AddedFile> NonProxyAdded =>
            module.AddedFiles.Where(a => !string.Equals(a.RelPath, module.ProxyDll?.RelPath, StringComparison.OrdinalIgnoreCase));
        bool IsOurProxyDll() => module.ProxyDll != null && module.IsOurProxyDll(P(module.ProxyDll.RelPath));

        public static string Sha256(string path)
        {
            using (var s = File.OpenRead(path))
            using (var h = SHA256.Create())
                return BitConverter.ToString(h.ComputeHash(s)).Replace("-", "").ToLowerInvariant();
        }

        public Status Detect()
        {
            // A game that is not ready has nothing of ours installed; do not read its folder at all.
            if (!module.Ready) return new Status { State = InstallState.NotInstalled };
            var st = new Status { GameVersion = module.GameVersion(root) };
            if (File.Exists(ManifestPath))
            {
                var m = Manifest.Load(ManifestPath);
                st.InstalledVersion = m.Version;
                if (m.GameOrDefault != module.Id)
                {
                    st.State = InstallState.OtherGame;
                    st.Problems.Add(OtherGameMessage + " (" + m.GameOrDefault + ")");
                    return st;
                }
                if (m.InProgress)
                {
                    st.State = InstallState.Interrupted;
                    st.Problems.Add("설치가 중간에 멈췄습니다. [복구]로 원본을 되돌릴 수 있습니다.");
                    return st;
                }
                if (m.Version > module.DataVersion)
                {
                    st.State = InstallState.NewerInstalled;
                    return st;
                }
                st.Problems = Targets.Where(r => !File.Exists(P(r)) || !m.OutputSha256.TryGetValue(r, out var h) || Sha256(P(r)) != h).ToList();
                st.State = st.Problems.Count == 0 ? InstallState.Installed : InstallState.UpdateDetected;
                return st;
            }
            var copies = module.OriginalCopies(root);
            st.OriginalCopies = copies.Keys.ToList();
            st.Problems = module.FindTraces(root, copies.Count == 0 ? null : Targets.Where(r => !copies.ContainsKey(r)).ToList());
            st.HasOurLeftovers = IsOurProxyDll() || NonProxyAdded.Any(a => File.Exists(P(a.RelPath)));
            if (st.HasOurLeftovers) st.Problems.Add("한글패치 파일(" + LeftoverNames() + ")이 설치 기록 없이 남아 있음");
            st.State = st.Problems.Count == 0 ? InstallState.NotInstalled : InstallState.Abnormal;
            return st;
        }

        /// <summary>The proxy DLL name, then the top folder (or name) of each other added file.</summary>
        string LeftoverNames() =>
            string.Join(", ", (module.ProxyDll != null ? new[] { module.ProxyDll.RelPath } : new string[0])
                .Concat(NonProxyAdded.Select(a => a.RelPath.Split('\\')[0]).Distinct()));

        /// <summary>Delete our added files and their byproducts left behind without an install record.</summary>
        public void RemoveLeftovers()
        {
            if (isGameRunning()) throw new GameRunningException();
            if (File.Exists(ManifestPath)) throw new InvalidOperationException("설치 기록이 있습니다. [제거]를 사용하세요.");
            if (IsOurProxyDll()) { var dll = P(module.ProxyDll.RelPath); Unprotect(dll); File.Delete(dll); }
            DeleteAddedFiles();
        }

        /// <summary>Delete the added files other than the proxy DLL, then the byproducts, then folders left empty.</summary>
        void DeleteAddedFiles()
        {
            foreach (var a in NonProxyAdded) TryDelete(P(a.RelPath));
            foreach (var f in module.Byproducts(root)) TryDelete(f);
            DeleteEmptyAddedDirs();
        }

        void DeleteEmptyAddedDirs()
        {
            foreach (var d in NonProxyAdded.Select(a => Path.GetDirectoryName(a.RelPath)).Where(d => d.Length > 0)
                                           .Distinct().OrderByDescending(d => d.Length))
                TryDeleteEmptyDir(P(d));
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

        const string NotReadyMessage = "이 게임의 한글패치는 아직 준비 중입니다.";

        /// <param name="overwrite">Install over game files that are not a known original (another Korean patch, another
        /// game version): they are backed up as they are, so uninstalling brings them back.</param>
        public void Install(IProgress<string> progress, bool acceptForeignDll, bool overwrite = false)
        {
            if (!module.Ready) throw new NotSupportedException(NotReadyMessage);
            if (isGameRunning()) throw new GameRunningException();
            var st = Detect();
            if (st.State == InstallState.Abnormal && !overwrite) throw new NotOriginalException(st.Problems);
            if (st.State == InstallState.OtherGame) throw new InvalidOperationException(OtherGameMessage);
            // A newer install, finished or interrupted, must not be rebuilt with older data. [복구] (Uninstall) stays allowed.
            if (st.State == InstallState.NewerInstalled || (st.State == InstallState.Interrupted && st.InstalledVersion > module.DataVersion))
                throw new InvalidOperationException("이 패처보다 새 한글패치(v" + st.InstalledVersion + ")가 설치되어 있습니다. 사이트에서 최신 패처를 받으세요.");

            bool fresh = st.State == InstallState.NotInstalled || st.State == InstallState.Abnormal;
            // Originals kept elsewhere stand in for patched game files; with overwrite the game files are taken as they are.
            var copies = fresh && !overwrite ? module.OriginalCopies(root) : new Dictionary<string, string>();
            Manifest old = fresh ? null : Manifest.Load(ManifestPath);
            var m = fresh ? new Manifest() : Manifest.Load(ManifestPath);
            var dll = module.ProxyDll != null ? P(module.ProxyDll.RelPath) : null;
            bool foreign = dll != null && File.Exists(dll) && !IsOurProxyDll();
            if (foreign && !acceptForeignDll) throw new ForeignVersionDllException();

            if (st.State == InstallState.UpdateDetected)
            {
                var traces = module.FindTraces(root, st.Problems);
                if (traces.Count > 0 && !overwrite) throw new NotOriginalException(traces);
            }
            if (!fresh)
                foreach (var rel in Targets.Where(r => !(st.State == InstallState.UpdateDetected && st.Problems.Contains(r))))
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
                var toBackup = fresh ? Targets.ToList() : st.State == InstallState.UpdateDetected ? st.Problems : new List<string>();
                foreach (var rel in toBackup)
                {
                    var b = Path.Combine(BackupDir, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(b));
                    if (!fresh && File.Exists(b)) { var o = b + ".old"; Unprotect(b); File.Copy(b, o, true); rebacked[rel] = o; }
                    if (File.Exists(b)) Unprotect(b);
                    File.Copy(copies.TryGetValue(rel, out var orig) ? orig : P(rel), b, true);
                    Unprotect(b);
                    m.OriginalSha256[rel] = Sha256(b);
                }
                if (foreign)
                {
                    var fb = ForeignDllBackupPath;
                    if (!fresh && m.ForeignVersionDllBackedUp && File.Exists(fb))
                    {
                        // Another mod replaced our DLL after install. The first mod's DLL stays the one put back on
                        // uninstall; this one is kept next to it as <proxy>.annokr-old, so neither is lost.
                        if (Sha256(dll) != Sha256(fb)) File.Copy(dll, FreeOldPath(), false);
                    }
                    else
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(fb));
                        if (File.Exists(fb)) Unprotect(fb);
                        File.Copy(dll, fb, true);
                        m.ForeignVersionDllBackedUp = true;
                    }
                }

                progress?.Report("패치 파일 만들기");
                if (Directory.Exists(tmp)) DeleteDir(tmp);
                module.Build(BackupDir, root, tmp, progress);
                module.Verify(tmp);

                progress?.Report("게임 파일 교체");
                m.InProgress = true;
                m.Version = module.DataVersion;
                m.Game = module.Id;
                m.Patcher = PatcherVersion;
                m.Save(ManifestPath);
                foreach (var rel in Targets)
                {
                    BeforeReplaceHook?.Invoke(rel);
                    if (!fresh || copies.ContainsKey(rel))
                    {
                        // The backup is not what the game folder held: keep that, to put back if the install fails.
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
                foreach (var a in module.AddedFiles)
                {
                    var f = P(a.RelPath);
                    Directory.CreateDirectory(Path.GetDirectoryName(f));
                    if (File.Exists(f)) Unprotect(f);
                    File.WriteAllBytes(f, a.Bytes);
                }
                m.AddedFiles = module.AddedFiles.Select(a => a.RelPath).ToList();

                progress?.Report(StepVerify);
                BeforeVerifyHook?.Invoke();
                foreach (var rel in Targets)
                    if (Sha256(P(rel)) != m.OutputSha256[rel])
                        throw new InvalidDataException("설치 확인 실패: " + rel + " 내용이 예상과 다릅니다.");
                foreach (var a in module.AddedFiles)
                    if (!File.ReadAllBytes(P(a.RelPath)).SequenceEqual(a.Bytes))
                        throw new InvalidDataException("설치 확인 실패: " + a.RelPath + " 파일이 다릅니다.");
                m.InstalledUtc = DateTime.UtcNow.ToString("o");
                m.InProgress = false;
                m.Save(ManifestPath);
            }
            catch (Exception ex)
            {
                // Put back what was there before, and only discard backups once that is confirmed.
                bool ok = true;
                foreach (var rel in replaced)
                    ok &= fresh && !copies.ContainsKey(rel) ? RestoreChecked(Path.Combine(BackupDir, rel), P(rel), m.OriginalSha256[rel])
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
                    if (m.ForeignVersionDllBackedUp) TryCopy(ForeignDllBackupPath, dll);
                    else if (IsOurProxyDll()) TryDelete(dll);
                    foreach (var a in NonProxyAdded) TryDelete(P(a.RelPath));
                    DeleteEmptyAddedDirs();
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
        /// A file the game replaced since install (hash differs from our output, no patch traces) is left as is.
        /// Works from the manifest as well as this module, so an install by a newer patcher (more targets or added
        /// files) is undone completely before the backups are deleted.</summary>
        public void Uninstall(IProgress<string> progress)
        {
            if (!module.Ready) throw new NotSupportedException(NotReadyMessage);
            if (isGameRunning()) throw new GameRunningException();
            if (!File.Exists(ManifestPath)) throw new InvalidOperationException("한글패치가 설치되어 있지 않습니다.");
            var m = Manifest.Load(ManifestPath);
            if (m.GameOrDefault != module.Id) throw new InvalidOperationException(OtherGameMessage);
            var bad = m.OriginalSha256.Keys.Concat(m.OutputSha256.Keys).Concat(m.AddedFiles).FirstOrDefault(r => !IsInsideRoot(r));
            if (bad != null) throw new InvalidDataException("설치 기록이 손상되었습니다(게임 폴더 밖의 경로: " + bad + ").");
            var targets = Targets.Concat(m.OriginalSha256.Keys).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            // Manifest hash tables are case-insensitive (Manifest.Load).
            string Original(string rel) => m.OriginalSha256.TryGetValue(rel, out var h) ? h : null;
            progress?.Report("백업 확인");
            foreach (var rel in targets)
                if (!File.Exists(Path.Combine(BackupDir, rel)) || Original(rel) == null || Sha256(Path.Combine(BackupDir, rel)) != Original(rel))
                    throw new InvalidDataException("백업 파일이 손상되었습니다: " + rel + ". 게임 파일 검사로 원본을 복구하세요.");
            var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!m.InProgress)
            {
                // Only files this module knows can be judged "replaced by a game update" (FindTraces knows only those);
                // targets known only from a newer patcher's manifest are always restored from backup.
                var changed = Targets.Where(r => File.Exists(P(r)) && (!m.OutputSha256.TryGetValue(r, out var h) || Sha256(P(r)) != h)).ToList();
                if (changed.Count > 0)
                {
                    var traces = module.FindTraces(root, changed);
                    foreach (var r in changed.Where(r => !traces.Any(t => t.StartsWith(r + ":")))) keep.Add(r);
                }
            }
            progress?.Report("원본 복원");
            var failed = targets.Where(r => !keep.Contains(r))
                                .Where(r => !RestoreChecked(Path.Combine(BackupDir, r), P(r), Original(r))).ToList();
            if (failed.Count > 0)
                throw new IOException("원본으로 되돌리지 못한 파일: " + string.Join(", ", failed) + ". 게임을 종료하고 다시 시도하세요(백업은 그대로 있습니다).");
            progress?.Report("추가 파일 삭제");
            if (module.ProxyDll != null)
            {
                var dll = P(module.ProxyDll.RelPath);
                if (m.ForeignVersionDllBackedUp && File.Exists(ForeignDllBackupPath))
                    RestoreForeignDll(dll);
                else if (IsOurProxyDll()) { Unprotect(dll); File.Delete(dll); }
            }
            DeleteAddedFiles();
            // Files a newer patcher added that this module does not know (the proxy DLL was handled above).
            // A path that is also a restore target was just put back from backup and must stay.
            var known = module.AddedFiles.Select(a => a.RelPath).Concat(module.ProxyDll != null ? new[] { module.ProxyDll.RelPath } : new string[0])
                              .Concat(targets);
            var extra = m.AddedFiles.Where(r => !known.Contains(r, StringComparer.OrdinalIgnoreCase)).ToList();
            foreach (var r in extra) TryDelete(P(r));
            foreach (var d in extra.Select(Path.GetDirectoryName).Where(d => d.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(d => d.Length))
                TryDeleteEmptyDir(P(d));
            TryDeleteDir(Path.Combine(root, TempDirName));
            DeleteDir(BackupDir);
        }

        /// <summary>Put back the other mod's DLL backed up at install. If yet another DLL (not ours) has taken its place
        /// since, keep that one and move the backup next to it as "&lt;proxy&gt;.annokr-old". Throws, leaving the backup
        /// folder in place, if the backup could not be put back.</summary>
        void RestoreForeignDll(string dll)
        {
            if (!File.Exists(dll) || IsOurProxyDll())
            {
                if (!RestoreChecked(ForeignDllBackupPath, dll, Sha256(ForeignDllBackupPath)))
                    throw new IOException("다른 모드의 파일(" + module.ProxyDll.RelPath + ")을 되돌리지 못했습니다. 백업(" + BackupDirName + "\\"
                        + module.ProxyDll.RelPath + ".foreign)은 지우지 않고 그대로 두었습니다. 게임을 종료하고 다시 시도하세요.");
                return;
            }
            // Same file as the backup: an earlier uninstall already put it back (and stopped before removing the backup folder).
            if (Sha256(dll) == Sha256(ForeignDllBackupPath)) return;
            var old = FreeOldPath();
            try { File.Move(ForeignDllBackupPath, old); }
            catch (Exception ex)
            {
                throw new IOException("백업해 둔 다른 모드의 파일(" + module.ProxyDll.RelPath + ")을 게임 폴더로 옮기지 못했습니다. 백업("
                    + BackupDirName + "\\" + module.ProxyDll.RelPath + ".foreign)은 그대로 두었습니다. 게임을 종료하고 다시 시도하세요.", ex);
            }
        }

        /// <summary>First free "&lt;proxy&gt;.annokr-old", "…annokr-old2", … in the game folder.</summary>
        string FreeOldPath()
        {
            var old = P(module.ProxyDll.RelPath + ".annokr-old");
            for (int i = 2; File.Exists(old); i++) old = P(module.ProxyDll.RelPath + ".annokr-old" + i);
            return old;
        }

        /// <summary>A manifest path must be a plain relative path under the game folder.</summary>
        bool IsInsideRoot(string rel)
        {
            try
            {
                if (string.IsNullOrEmpty(rel) || Path.IsPathRooted(rel) || rel.Split('\\', '/').Any(s => s == "..")) return false;
                var full = Path.GetFullPath(Path.Combine(root, rel));
                return full.StartsWith(Path.GetFullPath(root).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception) { return false; }
        }

        /// <param name="source">Where the game folder was found (Candidate.Source), written at the top of the report.</param>
        public DryRunResult DryRun(string outDir, IProgress<string> progress, string source = null)
        {
            Directory.CreateDirectory(outDir);
            bool installed = File.Exists(ManifestPath);
            var input = installed ? BackupDir : root;
            var sha = Targets.Where(r => File.Exists(Path.Combine(input, r)))
                             .ToDictionary(r => r, r => Sha256(Path.Combine(input, r)));
            var edition = module.KnownEditions.FirstOrDefault(ed => Targets.All(r =>
                sha.TryGetValue(r, out var h) && ed.Files.TryGetValue(r.Replace('\\', '/'), out var k) && k == h));
            progress?.Report("원본 판정");
            var traces = module.FindTraces(input);
            BuildStats stats = null;
            if (traces.Count == 0)
            {
                stats = module.Build(input, root, outDir, progress);
                module.Verify(outDir);
            }
            var report = DryRunReport.Render(module.Title, root, source, module.DataVersion, stats, sha, edition,
                                             module.AddedFiles.Select(a => a.RelPath), traces);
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
