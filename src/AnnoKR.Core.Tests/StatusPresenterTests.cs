using AnnoKR.Core.Games;
using AnnoKR.Core.Games.Anno1404;
using AnnoKR.Core.Locate;
using AnnoKR.Core.Ui;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AnnoKR.Core.Tests
{
    [TestClass]
    public class StatusPresenterTests
    {
        const string Dir = @"E:\Anno 1404";

        static IGameModule Ready(int version)
        {
            var p = TestPayload.Mini();
            p.Version = version;
            return new Anno1404Module(p);
        }

        static IGameModule Pending() => GameCatalog.All(new PatcherPayload())[1];

        static Status St(InstallState s, int? v = null) => new Status { State = s, InstalledVersion = v };

        [TestMethod]
        public void Present_Pending_OpenSiteOnly()
        {
            var v = StatusPresenter.Present(Pending(), Dir, null);
            Assert.AreEqual(Dot.Pending, v.Dot);
            Assert.AreEqual("번역 진행 중", v.StateText);
            Assert.AreEqual("아직 번역 중입니다. 끝나면 패처 업데이트로 추가됩니다.", v.Hint);
            Assert.AreEqual(GameAction.OpenSite, v.Primary);
            Assert.IsNull(v.Secondary);
            Assert.AreEqual("진행 상황 보기", v.PrimaryLabel);
            Assert.IsNull(v.SecondaryLabel);
        }

        [TestMethod]
        public void Present_NoGame_PickFolder()
        {
            var v = StatusPresenter.Present(Ready(2), (string)null, null);
            Assert.AreEqual(Dot.NoGame, v.Dot);
            Assert.AreEqual("이 PC에서 찾지 못함", v.StateText);
            Assert.AreEqual(GameAction.PickFolder, v.Primary);
            Assert.AreEqual("폴더 선택", v.PrimaryLabel);
        }

        [TestMethod]
        public void Present_NotInstalled_Install()
        {
            var v = StatusPresenter.Present(Ready(2), Dir, St(InstallState.NotInstalled));
            Assert.AreEqual(Dot.NotInstalled, v.Dot);
            Assert.AreEqual("설치 안 됨", v.StateText);
            Assert.AreEqual(GameAction.Install, v.Primary);
            Assert.IsNull(v.Secondary);
        }

        [TestMethod]
        public void Present_InstalledOlder_UpdateAndUninstall()
        {
            var v = StatusPresenter.Present(Ready(2), Dir, St(InstallState.Installed, 1));
            Assert.AreEqual(Dot.UpdateAvailable, v.Dot);
            Assert.AreEqual("새 버전 (v1 → v2)", v.StateText);
            Assert.AreEqual("v2에서 바뀐 내용은 사이트 소식란에 있습니다.", v.Hint);
            Assert.AreEqual(GameAction.Update, v.Primary);
            Assert.AreEqual(GameAction.Uninstall, v.Secondary);
            Assert.AreEqual("업데이트", v.PrimaryLabel);
            Assert.AreEqual("제거", v.SecondaryLabel);
        }

        [TestMethod]
        public void Present_InstalledSame_ReinstallAndUninstall()
        {
            var v = StatusPresenter.Present(Ready(2), Dir, St(InstallState.Installed, 2));
            Assert.AreEqual(Dot.Installed, v.Dot);
            Assert.AreEqual("설치됨 (v2)", v.StateText);
            Assert.AreEqual(GameAction.Reinstall, v.Primary);
            Assert.AreEqual(GameAction.Uninstall, v.Secondary);
        }

        [TestMethod]
        public void Present_NewerInstalled_OnlyUninstall()
        {
            var v = StatusPresenter.Present(Ready(2), Dir, St(InstallState.NewerInstalled, 3));
            Assert.AreEqual("새 한글패치 설치됨 (v3)", v.StateText);
            Assert.AreEqual("이 패처보다 새 버전(v3)이 설치되어 있습니다. 사이트에서 최신 패처를 받아 주세요.", v.Hint);
            Assert.IsNull(v.Primary);
            Assert.AreEqual(GameAction.Uninstall, v.Secondary);
        }

        [TestMethod]
        public void Present_UpdateDetected_ReinstallListsFiles()
        {
            var st = St(InstallState.UpdateDetected, 2);
            st.Problems.Add(@"maindata\eng0.rda");
            var v = StatusPresenter.Present(Ready(2), Dir, st);
            Assert.AreEqual("게임 업데이트 감지", v.StateText);
            StringAssert.Contains(v.Hint, @"maindata\eng0.rda");
            Assert.AreEqual(GameAction.Reinstall, v.Primary);
            Assert.AreEqual(GameAction.Uninstall, v.Secondary);
        }

        [TestMethod]
        public void Present_Interrupted_Recover()
        {
            var v = StatusPresenter.Present(Ready(2), Dir, St(InstallState.Interrupted));
            Assert.AreEqual(Dot.Problem, v.Dot);
            Assert.AreEqual("설치가 중간에 멈춤", v.StateText);
            Assert.AreEqual(GameAction.Recover, v.Primary);
            Assert.AreEqual("복구", v.PrimaryLabel);
            Assert.AreEqual(GameAction.Reinstall, v.Secondary);
        }

        [TestMethod]
        public void Present_InterruptedNewer_RecoverOnly()
        {
            var v = StatusPresenter.Present(Ready(2), Dir, St(InstallState.Interrupted, 3));
            Assert.AreEqual(GameAction.Recover, v.Primary);
            Assert.IsNull(v.Secondary);
            Assert.IsFalse(v.HintSub.Contains("처음부터"));
        }

        [TestMethod]
        public void Present_Unsupported_1404UsesOriginalEditionHint()
        {
            var c = new Candidate { Dir = Dir, Unsupported = "x" };
            Assert.AreEqual("이 폴더는 1404 원판입니다. 한글패치는 History Edition에서만 동작합니다.",
                StatusPresenter.Present(Ready(2), c, null).Hint);
        }

        [TestMethod]
        public void Present_Abnormal_OffersOverwrite()
        {
            var st = St(InstallState.Abnormal);
            st.Problems.Add("maindata\\eng0.rda");
            var v = StatusPresenter.Present(Ready(2), Dir, st);
            Assert.AreEqual(Dot.Problem, v.Dot);
            Assert.AreEqual("원본이 아님", v.StateText);
            Assert.AreEqual(GameAction.Overwrite, v.Primary);
            Assert.AreEqual("그래도 설치", v.PrimaryLabel);
            Assert.IsNull(v.Secondary);
            StringAssert.Contains(v.HintSub, "maindata");
        }

        [TestMethod]
        public void Present_Leftovers_Clean()
        {
            var st = St(InstallState.Abnormal);
            st.HasOurLeftovers = true;
            st.Problems.Add("한글패치 파일(version.dll)이 설치 기록 없이 남아 있음");
            var v = StatusPresenter.Present(Ready(2), Dir, st);
            Assert.AreEqual("한글패치 파일이 설치 기록 없이 남아 있습니다.", v.Hint);
            Assert.AreEqual(GameAction.CleanLeftovers, v.Primary);
            Assert.AreEqual("남은 파일 정리", v.PrimaryLabel);
        }

        [TestMethod]
        public void Present_LeftoversAndTraces_CleanOrOverwrite()
        {
            var st = St(InstallState.Abnormal);
            st.HasOurLeftovers = true;
            st.Problems.Add("eng0: 문장에 한글이 있음");
            st.Problems.Add("한글패치 파일(version.dll)이 설치 기록 없이 남아 있음");
            var v = StatusPresenter.Present(Ready(2), Dir, st);
            Assert.AreEqual(GameAction.CleanLeftovers, v.Primary);
            Assert.AreEqual(GameAction.Overwrite, v.Secondary);
        }

        [TestMethod]
        public void Present_NotInstalled_FromOriginalCopies_Says()
        {
            var st = St(InstallState.NotInstalled);
            Assert.IsNull(StatusPresenter.Present(Ready(2), Dir, st).HintSub);
            st.OriginalCopies.Add("maindata/eng4.rda");
            var v = StatusPresenter.Present(Ready(2), Dir, st);
            Assert.AreEqual(GameAction.Install, v.Primary);
            StringAssert.Contains(v.HintSub, ".bak");
        }

        [TestMethod]
        public void Present_OtherGame_NoButtons()
        {
            var st = St(InstallState.OtherGame);
            st.Problems.Add("anno2070");
            var v = StatusPresenter.Present(Ready(2), Dir, st);
            Assert.AreEqual(Dot.Problem, v.Dot);
            Assert.IsNull(v.Primary);
            Assert.IsNull(v.Secondary);
        }

        [TestMethod]
        public void Present_Unsupported_PickFolder()
        {
            var c = new Candidate { Dir = Dir, Source = "프로그램 목록", Unsupported = "History Edition만 지원합니다" };
            var v = StatusPresenter.Present(Ready(2), c, null);
            Assert.AreEqual(Dot.Problem, v.Dot);
            Assert.AreEqual("History Edition만 지원합니다", v.StateText);
            Assert.AreEqual(GameAction.PickFolder, v.Primary);
        }

        [TestMethod]
        public void Present_SupportedCandidate_UsesStatus()
        {
            var c = new Candidate { Dir = Dir, Source = "Steam" };
            var v = StatusPresenter.Present(Ready(2), c, St(InstallState.NotInstalled));
            Assert.AreEqual(GameAction.Install, v.Primary);
        }

        static GameView InstalledView() => StatusPresenter.Present(Ready(2), Dir, St(InstallState.Installed, 2));

        [TestMethod]
        public void Finished_Install_PrefixesInstalledHint()
        {
            var before = InstalledView();
            var v = StatusPresenter.Finished(GameAction.Install, before);
            Assert.AreEqual("설치를 마쳤습니다. " + before.Hint, v.Hint);
            Assert.AreEqual(before.HintSub, v.HintSub);
            Assert.AreEqual(before.StateText, v.StateText);
            Assert.AreEqual(before.Primary, v.Primary);
            Assert.AreEqual("업데이트를 마쳤습니다. " + before.Hint, StatusPresenter.Finished(GameAction.Update, before).Hint);
            Assert.AreEqual("설치를 마쳤습니다. " + before.Hint, StatusPresenter.Finished(GameAction.Reinstall, before).Hint);
        }

        [TestMethod]
        public void Finished_UninstallAndRecover_ReplaceHint()
        {
            var after = StatusPresenter.Present(Ready(2), Dir, St(InstallState.NotInstalled));
            foreach (var a in new[] { GameAction.Uninstall, GameAction.Recover })
            {
                var v = StatusPresenter.Finished(a, after);
                Assert.AreEqual("제거를 마쳤습니다. 게임 파일이 원래대로 돌아왔습니다.", v.Hint);
                Assert.IsNull(v.HintSub);
                Assert.AreEqual(after.StateText, v.StateText);
                Assert.AreEqual(GameAction.Install, v.Primary);
            }
        }

        [TestMethod]
        public void Finished_CleanLeftovers_OnlyThatSentence()
        {
            var after = StatusPresenter.Present(Ready(2), Dir, St(InstallState.NotInstalled));
            var v = StatusPresenter.Finished(GameAction.CleanLeftovers, after);
            Assert.AreEqual("남은 파일을 정리했습니다.", v.Hint);
            Assert.IsNull(v.HintSub);
        }
    }
}
