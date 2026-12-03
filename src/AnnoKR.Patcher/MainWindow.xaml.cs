using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using AnnoKR.Core;
using AnnoKR.Core.Games.Anno1404;
using AnnoKR.Core.Locate;

namespace AnnoKR.Patcher
{
    public class StepItem
    {
        public string Text { get; set; }
        public Brush Brush { get; set; }
    }

    public partial class MainWindow : Window
    {
        const string RepoUrl = "https://github.com/yeewony/anno1404kr";
        const string StoreUrl = "https://www.ubisoft.com/ko-kr/games/anno-1404-history-edition";
        static readonly Brush Done = new SolidColorBrush(Color.FromRgb(0x8F, 0xBF, 0x7A)),
                              Active = new SolidColorBrush(Color.FromRgb(0xD8, 0xD0, 0xC0)),
                              Waiting = new SolidColorBrush(Color.FromRgb(0x6F, 0x68, 0x5C));

        readonly Payload1404 payload;
        readonly Anno1404Module module;
        string game;
        bool busy;
        readonly ObservableCollection<StepItem> steps = new ObservableCollection<StepItem>();
        string[] stepNames;
        Status status;
        string operation = "설치";

        public MainWindow()
        {
            InitializeComponent();
            payload = PatcherPayload.FromEmbedded().Anno1404;
            module = payload == null ? null : new Anno1404Module(payload);
            VersionText.Text = payload == null ? "" : "v" + payload.Version;
#if !DEVBUILD
            MoreButton.Visibility = Visibility.Collapsed;   // dry run is a development-build tool
#endif
            StepList.ItemsSource = steps;
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.StreamSource = new MemoryStream(payload.Logo);
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                Logo.Source = bmp;
            }
            catch (Exception) { Logo.Visibility = Visibility.Collapsed; }
            game = module == null ? null : GameLocator.Find(module, new WinLocatorEnv()).FirstOrDefault()?.Dir;
            SafeRefresh();
        }

        void SafeRefresh(bool justInstalled = false)
        {
            try { Refresh(justInstalled); }
            catch (Exception ex) { operation = "상태 확인"; ShowError(ex); }
        }

        static bool GameRunning() =>
            Process.GetProcessesByName("Anno1404Addon").Any() || Process.GetProcessesByName("Anno1404").Any();

        Installer MakeInstaller() => new Installer(game, module, GameRunning, PatcherPayload.PatcherVersion);

        void ShowPanel(UIElement panel)
        {
            foreach (var p in new UIElement[] { InfoPanel, WorkPanel, ErrorPanel })
                p.Visibility = p == panel ? Visibility.Visible : Visibility.Collapsed;
            Dlss5Toggle.Visibility = panel == InfoPanel ? Visibility.Visible : Visibility.Hidden;
        }

        void Notice(string title, string body)
        {
            NoticeBox.Visibility = title == null ? Visibility.Collapsed : Visibility.Visible;
            NoticeTitle.Text = title ?? "";
            NoticeBody.Text = body ?? "";
        }

        void SetState(string text, string color)
        {
            StateText.Text = text;
            StateDot.Fill = (Brush)new BrushConverter().ConvertFromString(color);
        }

        void Refresh(bool justInstalled = false)
        {
            ShowPanel(InfoPanel);
            HeadTitle.Text = justInstalled ? "설치 완료" : "Anno 1404 한글패치";
            HeadSub.Text = "History Edition";
            Notice(null, null);
            InstallButton.Content = "설치";
            UninstallButton.Content = "제거";
            status = null;
            if (module == null || !module.IsValidGameDir(game))
            {
                GamePath.Text = game ?? "찾지 못함 — [변경]으로 게임 폴더를 지정하세요";
                GameVersion.Text = "-";
                SetState("게임 폴더 없음", "#8A8273");
                InstallButton.IsEnabled = MoreButton.IsEnabled = UninstallButton.IsEnabled = false;
                return;
            }
            GamePath.Text = game;
            var st = status = MakeInstaller().Detect();
            GameVersion.Text = (st.GameVersion ?? "알 수 없음") + (game.IndexOf("steamapps", StringComparison.OrdinalIgnoreCase) >= 0 ? " · Steam" : " · Ubisoft Connect");
            MoreButton.IsEnabled = true;
            switch (st.State)
            {
                case InstallState.NotInstalled:
                    SetState("설치 안 됨", "#8A8273");
                    InstallButton.IsEnabled = true; UninstallButton.IsEnabled = false;
                    break;
                case InstallState.Installed when st.InstalledVersion < payload.Version:
                    SetState("새 버전 (v" + st.InstalledVersion + " → v" + payload.Version + ")", "#D9A441");
                    InstallButton.Content = "업데이트";
                    InstallButton.IsEnabled = UninstallButton.IsEnabled = true;
                    Notice("[업데이트]를 누르면 새 버전으로 바뀝니다.",
                           "원본 백업은 그대로 두고 패치 파일만 다시 만듭니다. 바뀐 내용은 GitHub의 CHANGELOG.md에 있습니다.");
                    break;
                case InstallState.Installed:
                    SetState("설치됨 (v" + st.InstalledVersion + ")", "#7FBF6A");
                    InstallButton.Content = "다시 설치";
                    InstallButton.IsEnabled = UninstallButton.IsEnabled = true;
                    Notice("게임 언어를 English로 설정하세요.",
                           "한글은 영어 자리에 들어갑니다. 다른 언어로 실행하면 바뀌지 않습니다.\n" +
                           "Ubisoft Connect: 게임 속성의 언어 설정 / Steam: 게임 속성 → 언어");
                    break;
                case InstallState.UpdateDetected:
                    SetState("게임 업데이트 감지", "#D9A441");
                    InstallButton.Content = "다시 설치";
                    InstallButton.IsEnabled = UninstallButton.IsEnabled = true;
                    Notice("게임 파일이 바뀌었습니다.", "게임 업데이트나 파일 검사로 바뀐 파일: " + string.Join(", ", st.Problems) +
                           "\n[다시 설치]하면 바뀐 파일을 새 원본으로 보관하고 다시 패치합니다.");
                    break;
                case InstallState.Interrupted:
                    SetState("설치가 중간에 멈춤", "#E0604A");
                    InstallButton.Content = "다시 설치";
                    UninstallButton.Content = "복구";
                    InstallButton.IsEnabled = UninstallButton.IsEnabled = true;
                    Notice("지난 설치가 끝나지 않았습니다.",
                           "원본은 _annokr_backup에 안전하게 있습니다. [복구]를 누르면 원래 게임 파일로 되돌리고, [다시 설치]를 누르면 설치를 처음부터 다시 합니다.");
                    break;
                case InstallState.NewerInstalled:
                    SetState("새 한글패치 설치됨 (v" + st.InstalledVersion + ")", "#D9A441");
                    InstallButton.IsEnabled = false; UninstallButton.IsEnabled = true;
                    Notice("이 패처보다 새 한글패치가 설치되어 있습니다.", "사이트에서 최신 패처를 받으세요. [제거]는 이 패처로도 할 수 있습니다.");
                    break;
                case InstallState.OtherGame:
                    SetState("다른 게임의 설치 기록", "#E0604A");
                    InstallButton.IsEnabled = UninstallButton.IsEnabled = false;
                    Notice("이 폴더에 다른 게임의 한글패치 설치 기록이 있습니다.", string.Join("\n", st.Problems));
                    break;
                default:
                    SetState("원본이 아님", "#E0604A");
                    InstallButton.IsEnabled = false;
                    UninstallButton.Content = "정리";
                    UninstallButton.IsEnabled = st.HasOurLeftovers;
                    var onlyLeftovers = st.HasOurLeftovers && st.Problems.Count == 1;
                    Notice(onlyLeftovers ? "한글패치 파일이 설치 기록 없이 남아 있습니다." : "이미 다른 패치가 적용된 파일이 있습니다.",
                           (onlyLeftovers ? "[정리]를 누르면 남은 version.dll과 korean_fonts를 지웁니다. 그다음 설치할 수 있습니다."
                                          : "Ubisoft Connect/Steam의 '파일 확인(검사)'으로 원본을 복구한 뒤 다시 실행하세요." +
                                            (st.HasOurLeftovers ? " 남은 한글패치 파일은 [정리]로 지울 수 있습니다." : "")) +
                           "\n" + string.Join("\n", st.Problems.Take(4)));
                    break;
            }
        }

        void StartSteps(string title, params string[] names)
        {
            busy = true;
            CloseButton.IsEnabled = false;
            HeadTitle.Text = title;
            HeadSub.Text = "창을 닫거나 게임을 켜지 마세요";
            stepNames = names;
            steps.Clear();
            foreach (var n in names) steps.Add(new StepItem { Text = "○ " + n, Brush = Waiting });
            FlowShift.BeginAnimation(TranslateTransform.XProperty,
                new DoubleAnimation(-140, 440, TimeSpan.FromSeconds(1.6)) { RepeatBehavior = RepeatBehavior.Forever });
            ShowPanel(WorkPanel);
            Mark(0);
        }

        void Mark(int active)
        {
            for (int i = 0; i < stepNames.Length; i++)
                steps[i] = i < active ? new StepItem { Text = "✓ " + stepNames[i], Brush = Done }
                         : i == active ? new StepItem { Text = "● " + stepNames[i], Brush = Active }
                         : new StepItem { Text = "○ " + stepNames[i], Brush = Waiting };
        }

        static int InstallStep(string msg)
        {
            switch (msg)
            {
                case "원본 백업": return 1;
                case @"maindata\eng0.rda": case @"addon\eng0.rda":
                case @"ahe\a4he0.rda": case @"ahe\file.db": case "게임 파일 교체": return 2;
                case "글꼴·보조 파일 복사": return 3;
                case Installer.StepVerify: return 4;
                default: return -1;
            }
        }

        async Task Run(Action<IProgress<string>> work, Func<string, int> map, Action done)
        {
            var progress = new Progress<string>(m => { int i = map(m); if (i >= 0) Mark(i); });
            try
            {
                await Task.Run(() => work(progress));
                Mark(stepNames.Length);
                FlowShift.BeginAnimation(TranslateTransform.XProperty, null);
                busy = false;
                CloseButton.IsEnabled = true;
                done();
            }
            catch (Exception ex)
            {
                FlowShift.BeginAnimation(TranslateTransform.XProperty, null);
                busy = false;
                CloseButton.IsEnabled = true;
                ShowError(ex);
            }
        }

        void ShowError(Exception ex)
        {
            HeadTitle.Text = "문제가 생겼습니다";
            HeadSub.Text = ex is RollbackFailedException ? "원본 백업은 _annokr_backup에 남아 있습니다"
                         : operation == "설치" ? "게임 파일은 설치 전 상태로 되돌려 두었습니다"
                         : operation == "제거" ? "백업은 그대로 있습니다. 게임을 끄고 다시 시도하세요"
                         : "게임 파일은 바꾸지 않았습니다";
            AdminButton.Visibility = ex is UnauthorizedAccessException ? Visibility.Visible : Visibility.Collapsed;
            ErrorText.Text = ex is UnauthorizedAccessException ? "게임 폴더에 쓸 권한이 없습니다."
                           : ex is NotOriginalException no ? no.Message + "\n" + string.Join("\n", no.Traces.Take(4))
                           : ex.Message;
            ErrorDetail.Text = ex.ToString();
            ShowPanel(ErrorPanel);
        }

        async void Install_Click(object sender, RoutedEventArgs e) => await Install(false);

        async Task Install(bool acceptForeign)
        {
            if (busy || game == null) return;
            if (GameRunning()) { ShowError(new GameRunningException()); return; }
            var dll = Path.Combine(game, "version.dll");
            if (!acceptForeign && File.Exists(dll) && !module.IsOurProxyDll(dll))
            {
                var r = MessageBox.Show(this, "게임 폴더에 다른 모드의 version.dll이 있습니다.\n설치하면 그 모드가 꺼지고, 제거할 때 되돌립니다.\n\n계속할까요?",
                                        "Anno 1404 한글패치", MessageBoxButton.OKCancel, MessageBoxImage.Warning);
                if (r != MessageBoxResult.OK) return;
                acceptForeign = true;
            }
            var inst = MakeInstaller();
            operation = "설치";
            StartSteps("설치하는 중…", "원본 파일 확인", "원본 백업 (_annokr_backup)", "번역 적용 (eng0.rda, a4he0.rda)",
                       "글꼴·DLL 복사 (version.dll, 고운돋움)", "설치 확인");
            bool accept = acceptForeign;
            await Run(p => inst.Install(p, accept), InstallStep, () => SafeRefresh(true));
        }

        async void Uninstall_Click(object sender, RoutedEventArgs e)
        {
            if (busy || game == null) return;
            var inst = MakeInstaller();
            if (status != null && status.State == InstallState.Abnormal && status.HasOurLeftovers)
            {
                operation = "정리";
                StartSteps("정리하는 중…", "남은 한글패치 파일 삭제");
                await Run(p => inst.RemoveLeftovers(), m => -1, () => SafeRefresh());
                return;
            }
            operation = "제거";
            StartSteps(status != null && status.State == InstallState.Interrupted ? "복구하는 중…" : "제거하는 중…",
                       "백업 확인", "원본 복원", "추가 파일 삭제");
            await Run(p => inst.Uninstall(p),
                      m => m == "백업 확인" ? 0 : m == "원본 복원" ? 1 : m == "추가 파일 삭제" ? 2 : -1,
                      () => { SafeRefresh(); HeadTitle.Text = "제거 완료"; });
        }

        void More_Click(object sender, RoutedEventArgs e)
        {
            MoreButton.ContextMenu.PlacementTarget = MoreButton;
            MoreButton.ContextMenu.IsOpen = true;
        }

        async void DryRun_Click(object sender, RoutedEventArgs e)
        {
            if (busy || game == null) return;
            var outDir = Path.Combine(Path.GetTempPath(), "AnnoKR-dryrun-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            var inst = MakeInstaller();
            operation = "시험 실행";
            StartSteps("시험 실행 중…", "원본 판정", "패치 파일 만들기(임시 폴더)", "보고서 쓰기");
            HeadSub.Text = "게임 파일은 바꾸지 않습니다";
            await Run(p => inst.DryRun(outDir, p),
                      m => m == "원본 판정" ? 0 : InstallStep(m) >= 2 ? 1 : -1,
                      () =>
                      {
                          SafeRefresh();
                          HeadTitle.Text = "시험 실행 완료";
                          Notice("보고서를 만들었습니다.", outDir + "\\report.txt\n문제 제보 때 이 파일을 첨부해 주세요.");
                          try { Process.Start("explorer.exe", "\"" + outDir + "\""); } catch (Exception) { }
                      });
        }

        void Change_Click(object sender, RoutedEventArgs e)
        {
            if (module == null) return;
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Anno1404Addon.exe를 선택하세요",
                Filter = "Anno 1404 History Edition|Anno1404Addon.exe",
                CheckFileExists = true,
            };
            if (game != null && Directory.Exists(game)) dlg.InitialDirectory = game;
            if (dlg.ShowDialog(this) != true) return;
            var env = new WinLocatorEnv();
            var dir = GameLocator.ResolvePicked(module, Path.GetDirectoryName(dlg.FileName), env);
            if (dir == null)
            {
                MessageBox.Show(this, "이 폴더에는 패치할 파일(maindata, addon, ahe)이 없습니다.", "Anno 1404 한글패치");
                return;
            }
            game = dir;
            try
            {
                var settings = PatcherSettings.Load(env);
                settings.PickedDirs[module.Id] = dir;
                settings.Save(env.LocalAppData);
            }
            catch (Exception) { }   // remembering the folder is a convenience only
            SafeRefresh();
        }

        void Back_Click(object sender, RoutedEventArgs e) => SafeRefresh();

        void Admin_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName) { UseShellExecute = true, Verb = "runas" });
                Application.Current.Shutdown();
            }
            catch (Exception) { }
        }

        void Logo_Click(object sender, RoutedEventArgs e)
        {
            try { Process.Start(new ProcessStartInfo(StoreUrl) { UseShellExecute = true }); } catch (Exception) { }
        }

        void GitHub_Click(object sender, RoutedEventArgs e)
        {
            try { Process.Start(new ProcessStartInfo(RepoUrl) { UseShellExecute = true }); } catch (Exception) { }
        }

        void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

        void Close_Click(object sender, RoutedEventArgs e)
        {
            if (!busy) Close();
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (busy) e.Cancel = true;
            base.OnClosing(e);
        }
    }
}
