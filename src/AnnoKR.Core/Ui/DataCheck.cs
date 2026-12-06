using System.Collections.Generic;
using System.Linq;
using AnnoKR.Core.Games;
using AnnoKR.Core.Update;

namespace AnnoKR.Core.Ui
{
    public enum DataCheckKind { Checking, Latest, Update, NeedPatcher, Offline }

    /// <summary>The one-line patch data check on the home screen (translation data in this patcher vs the latest release).</summary>
    public static class DataCheck
    {
        public const string CheckingText = "패치 데이터 확인 중…";

        /// <summary>"1404 v2 · 2070 v1 · 2205 v1" for the games this patcher can install.</summary>
        public static string Versions(IEnumerable<IGameModule> modules) =>
            string.Join(" · ", modules.Where(m => m.Ready).Select(m => Year(m.Id) + " v" + m.DataVersion));

        static string Year(string id) => id.StartsWith("anno") ? id.Substring(4) : id;

        /// <summary>Result line. <paramref name="reached"/> false = no answer (offline, timeout); reached with no manifest
        /// (no release yet) counts as up to date.</summary>
        public static (string Text, DataCheckKind Kind) Result(IReadOnlyList<IGameModule> modules, bool reached, DataManifest m)
        {
            var versions = Versions(modules);
            if (!reached)
                return ("최신 번역을 확인하지 못했습니다. 들어 있는 번역(" + versions + ")으로 설치할 수 있습니다.", DataCheckKind.Offline);
            var offers = modules.Where(x => x.Ready).Select(x => DataUpdates.Offer(m, x.Id, x.DataVersion)).Where(o => o != null).ToList();
            var get = offers.Where(o => !o.NeedsNewPatcher).ToList();
            if (get.Count > 0)
                return ("새 번역이 있습니다: " + string.Join(" · ", get.Select(o => Year(o.GameId) + " v" + o.Version))
                        + ". 게임을 골라 [번역 업데이트]를 누르세요.", DataCheckKind.Update);
            if (offers.Count > 0)
                return ("새 번역(" + string.Join(" · ", offers.Select(o => Year(o.GameId) + " v" + o.Version))
                        + ")은 새 패처가 필요합니다. 배포 사이트에서 받아 주세요.", DataCheckKind.NeedPatcher);
            return ("번역 데이터가 최신입니다 (" + versions + ")", DataCheckKind.Latest);
        }
    }
}
