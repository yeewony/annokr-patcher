using System;
using System.Collections.Generic;

namespace AnnoKR.Core.Games
{
    /// <summary>Everything the installer needs to know about one game (design 5.2). The installer itself holds no
    /// game-specific names; it backs up and replaces <see cref="TargetFiles"/> and copies <see cref="AddedFiles"/>.</summary>
    public interface IGameModule
    {
        /// <summary>"anno1404"</summary>
        string Id { get; }
        /// <summary>"Anno 1404"</summary>
        string Title { get; }
        /// <summary>"HISTORY EDITION"</summary>
        string EditionLabel { get; }
        /// <summary>False while the game's translation is not ready to install.</summary>
        bool Ready { get; }
        /// <summary>Relative to the game root.</summary>
        string RequiredExe { get; }
        int? SteamAppId { get; }
        int? UbisoftInstallId { get; }
        /// <summary>Without extension.</summary>
        string[] ProcessNames { get; }
        /// <summary>Relative paths backed up and replaced (empty when not Ready).</summary>
        string[] TargetFiles { get; }
        /// <summary>RequiredExe and all TargetFiles exist.</summary>
        bool IsValidGameDir(string dir);
        /// <summary>FileVersion of RequiredExe, or null.</summary>
        string GameVersion(string dir);
        /// <summary>0 when not Ready.</summary>
        int DataVersion { get; }
        IReadOnlyList<AddedFile> AddedFiles { get; }
        /// <summary>The added file whose name other mods may also use (1404: version.dll), or null.
        /// Its RelPath must be one of AddedFiles; the installer matches them by path, not by object.</summary>
        AddedFile ProxyDll { get; }
        bool IsOurProxyDll(string path);
        /// <summary>Full paths of files our added files create at run time, deleted on uninstall.</summary>
        IEnumerable<string> Byproducts(string root);
        IReadOnlyList<KnownEdition> KnownEditions { get; }
        /// <param name="inputRoot">Folder holding the original TargetFiles (the game folder, or the backup folder once installed).</param>
        /// <param name="gameRoot">The game folder, for files the patch only reads (never changes, never backed up).</param>
        BuildStats Build(string inputRoot, string gameRoot, string outputRoot, IProgress<string> progress);
        /// <summary>Re-read the outputs and check them. Throws InvalidDataException.</summary>
        void Verify(string outputRoot);
        /// <param name="only">TargetFiles entries to check; null = all</param>
        List<string> FindTraces(string root, ICollection<string> only = null);
        /// <summary>TargetFiles entries whose game file is not original but an original copy (matching KnownEditions)
        /// sits elsewhere in the folder, e.g. the .bak files another Korean patch left: {rel path: full path of the copy}.
        /// Installing backs up the copy instead of the game file.</summary>
        IReadOnlyDictionary<string, string> OriginalCopies(string root);
        /// <summary>Notice text when the game matches but the patch does not fit this edition, else null.</summary>
        string UnsupportedEdition(string dir);
        /// <summary>File names of other editions' exes that UnsupportedEdition recognizes. The folder dialog accepts
        /// them too, so picking such a folder shows that notice.</summary>
        string[] OtherEditionExes { get; }
    }
}
