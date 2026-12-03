using System.Collections.Generic;

namespace AnnoKR.Core.Locate
{
    /// <summary>The machine as the game locator sees it (registry, files). Replaced by a fake in tests.</summary>
    public interface ILocatorEnv
    {
        /// <summary>HKLM value (64- or 32-bit view), or null.</summary>
        string RegGetString(string hklmPath, string name);
        /// <summary>HKLM sub key names (both views), or empty.</summary>
        IEnumerable<string> RegSubKeys(string hklmPath);
        /// <summary>File text, or null when missing or unreadable.</summary>
        string ReadText(string path);
        bool FileExists(string path);
        /// <summary>Full paths of the sub folders, or empty.</summary>
        IEnumerable<string> SubDirs(string dir);
        string LocalAppData { get; }
    }
}
