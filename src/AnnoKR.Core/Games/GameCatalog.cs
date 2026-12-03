using System.Collections.Generic;
using AnnoKR.Core.Games.Anno1404;

namespace AnnoKR.Core.Games
{
    /// <summary>The games the patcher lists, in display order.</summary>
    public static class GameCatalog
    {
        public static IReadOnlyList<IGameModule> All(PatcherPayload p)
        {
            IGameModule m1404 = p.Anno1404 != null
                ? (IGameModule)new Anno1404Module(p.Anno1404)
                : new PendingModule("anno1404", "Anno 1404", "HISTORY EDITION", "Anno1404Addon.exe", 1281630, 16232, new[] { "Anno1404Addon", "Anno1404" });
            return new[]
            {
                m1404,
                new PendingModule("anno2070", "Anno 2070", "", "Anno5.exe", 48240, null, new[] { "Anno5" }),
                new PendingModule("anno2205", "Anno 2205", "", @"Bin\Win64\Anno2205.exe", 375910, 1253, new[] { "Anno2205", "Anno2205_plus" }),
            };
        }
    }
}
