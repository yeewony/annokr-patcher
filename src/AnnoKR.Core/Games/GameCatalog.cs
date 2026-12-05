using System;
using System.Collections.Generic;
using System.Linq;
using AnnoKR.Core.Games.Anno1404;
using AnnoKR.Core.Games.Anno2070;
using AnnoKR.Core.Games.Anno2205;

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
                p.Anno2070 != null
                    ? (IGameModule)new Anno2070Module(p.Anno2070)
                    : new PendingModule("anno2070", "Anno 2070", "", "Anno5.exe", 48240, null, new[] { "Anno5" }),
                p.Anno2205 != null
                    ? (IGameModule)new Anno2205Module(p.Anno2205)
                    : new PendingModule("anno2205", "Anno 2205", "", @"Bin\Win64\Anno2205.exe", 375910, 1253, new[] { "Anno2205", "Anno2205_plus" }),
            };
        }

        // Store pages checked 2026-12-06. Ubisoft links are the region-neutral product ids (store.ubisoft.com sends
        // each visitor to their own region's page); 2070 is sold there as the Complete Edition.
        static readonly Dictionary<string, StoreLink[]> stores = new Dictionary<string, StoreLink[]>
        {
            { "anno1404", new[] {
                new StoreLink(StoreLink.Steam, "https://store.steampowered.com/app/1281630/"),
                new StoreLink(StoreLink.Ubisoft, "https://store.ubisoft.com/5e29c6565cdf9a03ec037ae7.html"),
                new StoreLink(StoreLink.Epic, "https://store.epicgames.com/p/anno-1404") } },
            { "anno2070", new[] {
                new StoreLink(StoreLink.Steam, "https://store.steampowered.com/app/48240/"),
                new StoreLink(StoreLink.Ubisoft, "https://store.ubisoft.com/56c4947888a7e300458b456c.html"),
                new StoreLink(StoreLink.Epic, "https://store.epicgames.com/p/anno-2070") } },
            { "anno2205", new[] {
                new StoreLink(StoreLink.Steam, "https://store.steampowered.com/app/375910/"),
                new StoreLink(StoreLink.Ubisoft, "https://store.ubisoft.com/56c4947888a7e300458b4570.html"),
                new StoreLink(StoreLink.Epic, "https://store.epicgames.com/p/anno-2205") } },
        };

        /// <summary>Stores that sell the game, in tile order (Steam, Ubisoft, Epic); empty for an unknown id.</summary>
        public static IReadOnlyList<StoreLink> Stores(string id) =>
            id != null && stores.TryGetValue(id, out var s) ? s : new StoreLink[0];

        /// <summary>The game shown first: <paramref name="select"/> (development builds), else the first ready game
        /// whose folder was found, else Anno 1404.</summary>
        public static IGameModule InitialGame(IReadOnlyList<IGameModule> modules, Func<IGameModule, bool> folderFound, string select)
        {
            return modules.FirstOrDefault(m => m.Id == select)
                   ?? modules.FirstOrDefault(m => m.Ready && folderFound(m))
                   ?? modules.FirstOrDefault(m => m.Id == "anno1404")
                   ?? modules.FirstOrDefault();
        }
    }
}
