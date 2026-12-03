using System.Collections.Generic;

namespace AnnoKR.Core.Games
{
    public class BuildStats
    {
        public int LocaFiles, KeysApplied, KeysMissingInOriginal, HeLines;
        public List<string> Warnings = new List<string>();
    }
}
