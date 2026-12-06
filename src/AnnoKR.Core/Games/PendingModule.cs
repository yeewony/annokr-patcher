using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace AnnoKR.Core.Games
{
    /// <summary>A game whose translation is not ready yet. It can be found and listed, never installed.</summary>
    public class PendingModule : IGameModule
    {
        public PendingModule(string id, string title, string editionLabel, string requiredExe,
                             int? steamAppId, int? ubisoftId, string[] processNames)
        {
            Id = id;
            Title = title;
            EditionLabel = editionLabel;
            RequiredExe = requiredExe;
            SteamAppId = steamAppId;
            UbisoftInstallId = ubisoftId;
            ProcessNames = processNames;
        }

        public string Id { get; }
        public string Title { get; }
        public string EditionLabel { get; }
        public bool Ready => false;
        public string RequiredExe { get; }
        public int? SteamAppId { get; }
        public int? UbisoftInstallId { get; }
        public string[] ProcessNames { get; }
        public string[] TargetFiles => new string[0];
        public int DataVersion => 0;
        public IReadOnlyList<AddedFile> AddedFiles => new AddedFile[0];
        public AddedFile ProxyDll => null;
        public string[] OtherEditionExes => new string[0];
        public IReadOnlyList<KnownEdition> KnownEditions => new KnownEdition[0];

        public bool IsValidGameDir(string dir) =>
            !string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, RequiredExe));

        public string GameVersion(string dir)
        {
            try { return FileVersionInfo.GetVersionInfo(Path.Combine(dir, RequiredExe)).FileVersion; }
            catch (Exception) { return null; }
        }

        public bool IsOurProxyDll(string path) => false;
        public IEnumerable<string> Byproducts(string root) => new string[0];

        public BuildStats Build(string inputRoot, string gameRoot, string outputRoot, IProgress<string> progress) =>
            throw new NotSupportedException(Title + " 한글패치는 준비 중입니다.");

        public void Verify(string outputRoot) =>
            throw new NotSupportedException(Title + " 한글패치는 준비 중입니다.");

        public List<string> FindTraces(string root, ICollection<string> only = null) => new List<string>();
        public IReadOnlyDictionary<string, string> OriginalCopies(string root) => new Dictionary<string, string>();

        public string UnsupportedEdition(string dir) => null;
    }
}
