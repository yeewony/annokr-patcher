using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace AnnoKR.Core.Games.Anno1404
{
    /// <summary>Anno 1404 History Edition: four language/overlay files rewritten, plus version.dll and the Korean font.</summary>
    public sealed class Anno1404Module : IGameModule
    {
        public const string OurDllProduct = "AnnoKR Hook";
        const string FontDir = "korean_fonts";

        readonly Payload1404 payload;
        readonly AddedFile[] added;

        public Anno1404Module(Payload1404 data)
        {
            payload = data;
            // Order matters: it is written to the manifest's addedFiles as before.
            added = new[]
            {
                new AddedFile { RelPath = "version.dll", Bytes = data.VersionDll },
                new AddedFile { RelPath = FontDir + @"\GowunDodum-Regular.ttf", Bytes = data.Font },
                new AddedFile { RelPath = FontDir + @"\GowunDodum-OFL.txt", Bytes = data.FontLicense },
            };
        }

        public string Id => "anno1404";
        public string Title => "Anno 1404";
        public string EditionLabel => "HISTORY EDITION";
        public bool Ready => true;
        public string RequiredExe => "Anno1404Addon.exe";
        public int? SteamAppId => 1281630;
        public int? UbisoftInstallId => 16232;
        public string[] ProcessNames => new[] { "Anno1404Addon", "Anno1404" };
        public string[] TargetFiles => GameFiles.Relative.ToArray();
        public int DataVersion => payload.Version;
        public IReadOnlyList<AddedFile> AddedFiles => added;
        public AddedFile ProxyDll => added[0];
        public IReadOnlyList<KnownEdition> KnownEditions => payload.KnownEditions;

        public bool IsValidGameDir(string dir) =>
            !string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, RequiredExe))
            && TargetFiles.All(r => File.Exists(Path.Combine(dir, r)));

        public string GameVersion(string dir)
        {
            try { return FileVersionInfo.GetVersionInfo(Path.Combine(dir, RequiredExe)).FileVersion; }
            catch (Exception) { return null; }
        }

        public bool IsOurProxyDll(string path)
        {
            if (!File.Exists(path)) return false;
            try
            {
                if (FileVersionInfo.GetVersionInfo(path).ProductName == OurDllProduct) return true;
            }
            catch (Exception) { }
            return payload.VersionDll != null && File.ReadAllBytes(path).SequenceEqual(payload.VersionDll);
        }

        /// <summary>The DLL's glyph cache and logs.</summary>
        public IEnumerable<string> Byproducts(string root) =>
            new[] { Path.Combine(root, FontDir, "warm_fonts.bin") }.Concat(Directory.GetFiles(root, "annokr_hook_*.log"));

        public BuildStats Build(string inputRoot, string gameRoot, string outputRoot, IProgress<string> progress) =>
            PatchBuilder.Build(GameFiles.In(inputRoot), GameFiles.In(outputRoot), payload, progress);

        public void Verify(string outputRoot) => PatchBuilder.Verify(GameFiles.In(outputRoot), payload);

        public List<string> FindTraces(string root, ICollection<string> only = null) => PatchTraces.Find(GameFiles.In(root), only);
        public IReadOnlyDictionary<string, string> OriginalCopies(string root) => new Dictionary<string, string>();

        const string OriginalExe = "Anno4.exe";
        public string[] OtherEditionExes => new[] { OriginalExe };

        /// <summary>Anno 1404 original (Anno4.exe, no Anno1404Addon.exe) is not the History Edition this patch is made for.</summary>
        public string UnsupportedEdition(string dir)
        {
            try
            {
                if (File.Exists(Path.Combine(dir, OriginalExe)) && !File.Exists(Path.Combine(dir, RequiredExe)))
                    return "History Edition만 지원합니다.";
            }
            catch (Exception) { }
            return null;
        }
    }
}
