using System;
using System.Linq;
using AnnoKR.Core.Games;
using AnnoKR.Core.Locate;
using AnnoKR.Core.Update;

namespace AnnoKR.Core.Ui
{
    public enum Dot { Installed, UpdateAvailable, NotInstalled, NoGame, Pending, Problem }

    public enum GameAction { Install, Update, Reinstall, Uninstall, Recover, CleanLeftovers, PickFolder, OpenSite, DownloadData, Overwrite }

    /// <summary>What the main screen shows for one game (design 5.5). No UI framework types.</summary>
    public sealed class GameView
    {
        public Dot Dot;
        public string StateText;
        /// <summary>One sentence under the buttons.</summary>
        public string Hint;
        /// <summary>Smaller second line, or null.</summary>
        public string HintSub;
        public GameAction? Primary;
        public GameAction? Secondary;

        public string PrimaryLabel => Primary.HasValue ? StatusPresenter.Label(Primary.Value) : null;
        public string SecondaryLabel => Secondary.HasValue ? StatusPresenter.Label(Secondary.Value) : null;
    }

    public static class StatusPresenter
    {
        public static string Label(GameAction a)
        {
            switch (a)
            {
                case GameAction.Install: return "설치";
                case GameAction.Update: return "업데이트";
                case GameAction.Reinstall: return "다시 설치";
                case GameAction.Uninstall: return "제거";
                case GameAction.Recover: return "복구";
                case GameAction.CleanLeftovers: return "남은 파일 정리";
                case GameAction.PickFolder: return "폴더 선택";
                case GameAction.OpenSite: return "진행 상황 보기";
                case GameAction.DownloadData: return "번역 업데이트";
                case GameAction.Overwrite: return "그래도 설치";
                default: throw new ArgumentOutOfRangeException("a");
            }
        }

        /// <summary>What to show right after an action finished: <paramref name="after"/> is the view of the new state.
        /// Install/Update/Reinstall put a done sentence before the installed hint; Uninstall/Recover and CleanLeftovers
        /// replace the hint (the not-installed hint talks about a backup that no longer exists).</summary>
        public static GameView Finished(GameAction a, GameView after)
        {
            if (after == null) throw new ArgumentNullException("after");
            var v = new GameView
            {
                Dot = after.Dot,
                StateText = after.StateText,
                Primary = after.Primary,
                Secondary = after.Secondary,
                Hint = after.Hint,
                HintSub = after.HintSub,
            };
            switch (a)
            {
                case GameAction.Install:
                case GameAction.Reinstall:
                case GameAction.Overwrite:
                    v.Hint = "설치를 마쳤습니다. " + after.Hint;
                    break;
                case GameAction.Update:
                    v.Hint = "업데이트를 마쳤습니다. " + after.Hint;
                    break;
                case GameAction.Uninstall:
                case GameAction.Recover:
                    v.Hint = "제거를 마쳤습니다. 게임 파일이 원래대로 돌아왔습니다.";
                    v.HintSub = null;
                    break;
                case GameAction.CleanLeftovers:
                    v.Hint = "남은 파일을 정리했습니다.";
                    v.HintSub = null;
                    break;
                case GameAction.DownloadData:
                    v.Hint = "새 번역을 받았습니다. " + after.Hint;
                    break;
            }
            return v;
        }

        /// <summary>The view with newer translation data offered (from the latest annokr-db release). Only for a found,
        /// patchable game (not installed, installed, or installed older); other states are returned as they are.</summary>
        public static GameView WithOffer(GameView v, DataOffer offer)
        {
            if (v == null) throw new ArgumentNullException("v");
            if (offer == null) return v;
            bool notInstalled = v.Primary == GameAction.Install;
            bool installed = v.Primary == GameAction.Reinstall || v.Primary == GameAction.Update;
            if (!notInstalled && !installed) return v;
            if (v.Dot != Dot.NotInstalled && v.Dot != Dot.Installed && v.Dot != Dot.UpdateAvailable) return v;
            if (offer.NeedsNewPatcher)
                return new GameView
                {
                    Dot = v.Dot, StateText = v.StateText, Primary = v.Primary, Secondary = v.Secondary, Hint = v.Hint,
                    HintSub = "새 번역(v" + offer.Version + ")이 나왔지만 이 패처로는 받을 수 없습니다. 사이트에서 새 패처를 받아 주세요.",
                };
            return new GameView
            {
                Dot = Dot.UpdateAvailable,
                StateText = v.StateText,
                Hint = "새 번역(v" + offer.Version + ")이 나왔습니다. [번역 업데이트]를 누르면 받아 옵니다.",
                HintSub = installed ? "받은 뒤 [업데이트]로 게임에 적용합니다. 원본 백업은 그대로 둡니다."
                                    : "받은 뒤 [설치]를 누르면 새 번역으로 설치합니다.",
                Primary = GameAction.DownloadData,
                Secondary = installed ? GameAction.Uninstall : GameAction.Install,
            };
        }

        /// <param name="gameDir">null when the game was not found.</param>
        /// <param name="st">null when gameDir is null.</param>
        public static GameView Present(IGameModule m, string gameDir, Status st)
        {
            if (m == null) throw new ArgumentNullException("m");
            if (!m.Ready)
                return new GameView
                {
                    Dot = Dot.Pending,
                    StateText = "번역 진행 중",
                    Hint = "아직 번역 중입니다. 끝나면 패처 업데이트로 추가됩니다.",
                    Primary = GameAction.OpenSite,
                };
            if (gameDir == null)
                return new GameView
                {
                    Dot = Dot.NoGame,
                    StateText = "이 PC에서 찾지 못함",
                    Hint = "게임을 자동으로 찾지 못했습니다. 설치된 폴더를 직접 골라 주세요.",
                    Primary = GameAction.PickFolder,
                };
            if (st == null) throw new ArgumentNullException("st");
            return FromStatus(m, st);
        }

        /// <summary>Same as Present, but a candidate folder that is the game in an unsupported edition shows that notice.</summary>
        public static GameView Present(IGameModule m, Candidate candidate, Status st)
        {
            if (m == null) throw new ArgumentNullException("m");
            if (m.Ready && candidate != null && candidate.Unsupported != null)
                return new GameView
                {
                    Dot = Dot.Problem,
                    StateText = candidate.Unsupported,
                    Hint = m.Id == "anno1404"
                        ? "이 폴더는 1404 원판입니다. 한글패치는 History Edition에서만 동작합니다."
                        : "이 폴더는 한글패치를 지원하는 판본이 아닙니다. 지원하는 판본이 설치된 폴더를 골라 주세요.",
                    Primary = GameAction.PickFolder,
                };
            return Present(m, candidate == null ? null : candidate.Dir, st);
        }

        static GameView FromStatus(IGameModule m, Status st)
        {
            var problems = string.Join(", ", st.Problems);
            switch (st.State)
            {
                case InstallState.NotInstalled:
                    return new GameView
                    {
                        Dot = Dot.NotInstalled,
                        StateText = "설치 안 됨",
                        Hint = "원본은 게임 폴더의 _annokr_backup에 보관되고, 제거하면 그대로 돌아옵니다.",
                        HintSub = st.OriginalCopies.Count > 0
                            ? "다른 한글패치가 남겨 둔 원본 백업(.bak)으로 설치합니다. 제거하면 원래 게임 파일로 돌아갑니다."
                            : null,
                        Primary = GameAction.Install,
                    };
                case InstallState.Installed when (st.InstalledVersion ?? 0) < m.DataVersion:
                    return new GameView
                    {
                        Dot = Dot.UpdateAvailable,
                        StateText = "새 버전 (v" + st.InstalledVersion + " → v" + m.DataVersion + ")",
                        Hint = "v" + m.DataVersion + "에서 바뀐 내용은 사이트 소식란에 있습니다.",
                        HintSub = "원본 백업은 그대로 두고 패치 파일만 다시 만듭니다.",
                        Primary = GameAction.Update,
                        Secondary = GameAction.Uninstall,
                    };
                case InstallState.Installed:
                    return new GameView
                    {
                        Dot = Dot.Installed,
                        StateText = "설치됨 (v" + st.InstalledVersion + ")",
                        Hint = "게임 언어를 English로 두고 실행하면 한글이 나옵니다.",
                        HintSub = "언어 설정: Ubisoft Connect는 게임 속성, Steam은 속성 → 언어",
                        Primary = GameAction.Reinstall,
                        Secondary = GameAction.Uninstall,
                    };
                case InstallState.UpdateDetected:
                    return new GameView
                    {
                        Dot = Dot.UpdateAvailable,
                        StateText = "게임 업데이트 감지",
                        Hint = "게임 업데이트로 파일이 바뀌었습니다(" + problems + "). 다시 설치하면 바뀐 파일을 기준으로 패치합니다.",
                        Primary = GameAction.Reinstall,
                        Secondary = GameAction.Uninstall,
                    };
                case InstallState.Interrupted:
                    var canReinstall = (st.InstalledVersion ?? 0) <= m.DataVersion;
                    return new GameView
                    {
                        Dot = Dot.Problem,
                        StateText = "설치가 중간에 멈춤",
                        Hint = "지난 설치가 끝나지 않았습니다.",
                        HintSub = "원본은 _annokr_backup에 안전하게 있습니다. 복구하면 원래 게임 파일로 되돌립니다."
                            + (canReinstall ? " 다시 설치하면 처음부터 다시 합니다." : " 더 새 패처로 시작한 설치라 이 패처로는 다시 설치할 수 없습니다."),
                        Primary = GameAction.Recover,
                        Secondary = canReinstall ? GameAction.Reinstall : (GameAction?)null,
                    };
                case InstallState.NewerInstalled:
                    return new GameView
                    {
                        Dot = Dot.UpdateAvailable,
                        StateText = "새 한글패치 설치됨 (v" + st.InstalledVersion + ")",
                        Hint = "이 패처보다 새 버전(v" + st.InstalledVersion + ")이 설치되어 있습니다. 사이트에서 최신 패처를 받아 주세요.",
                        Secondary = GameAction.Uninstall,
                    };
                case InstallState.OtherGame:
                    return new GameView
                    {
                        Dot = Dot.Problem,
                        StateText = "다른 게임의 설치 기록",
                        Hint = "이 폴더에 다른 게임의 한글패치 설치 기록이 있습니다.",
                        HintSub = st.Problems.Count > 0 ? string.Join("\n", st.Problems) : null,
                    };
                default:
                    return Abnormal(st);
            }
        }

        static GameView Abnormal(Status st)
        {
            var onlyLeftovers = st.HasOurLeftovers && st.Problems.Count <= 1;
            var view = new GameView
            {
                Dot = Dot.Problem,
                StateText = "원본이 아님",
                Primary = st.HasOurLeftovers ? GameAction.CleanLeftovers : GameAction.Overwrite,
            };
            if (onlyLeftovers)
            {
                view.Hint = "한글패치 파일이 설치 기록 없이 남아 있습니다.";
                view.HintSub = "남은 파일을 정리하면 그다음 설치할 수 있습니다.";
            }
            else
            {
                view.Hint = "게임 파일이 한글패치가 아는 원본과 다릅니다(다른 한글패치나 다른 게임 버전). [그래도 설치]로 덮어쓸 수 있고, 제거하면 지금 상태로 돌아옵니다.";
                if (st.HasOurLeftovers) view.Secondary = GameAction.Overwrite;
                var traces = string.Join("\n", st.Problems.Take(4));
                view.HintSub = st.HasOurLeftovers
                    ? "남은 한글패치 파일은 [남은 파일 정리]로 지울 수 있습니다.\n" + traces
                    : (traces.Length > 0 ? traces : null);
            }
            return view;
        }
    }
}
