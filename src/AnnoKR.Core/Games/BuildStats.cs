using System.Collections.Generic;

namespace AnnoKR.Core.Games
{
    public class BuildStats
    {
        public int LocaFiles, KeysApplied, KeysMissingInOriginal, HeLines, Fonts;
        public List<string> Warnings = new List<string>();
    }
}
