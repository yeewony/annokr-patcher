using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using AnnoKR.Core;
using AnnoKR.Core.Games;
using AnnoKR.Core.Locate;
using AnnoKR.Core.Ui;

namespace AnnoKR.Patcher
{
    public class StepItem
    {
        public string Text { get; set; }
        public Brush Brush { get; set; }
        public FontFamily Font { get; set; }
    }

    /// <summary>One game in the left list: where it was found, its state, and what the right side shows for it.</summary>
    public sealed class GameRow : INotifyPropertyChanged
    {
        public IGameModule Module;
        public List<Candidate> Candidates = new List<Candidate>();
        /// <summary>The folder the window works on; null when the game was not found.</summary>
        public Candidate Chosen;
        public GameView View;
        /// <summary>Set when reading the state failed; the right side shows the error.</summary>
        public Exception Error;

        public string Name => Module.Title;
        public ImageSource Icon { get; set; }
        public ImageSource IconGray { get; set; }
        /// <summary>Saturated icon blown up and blurred behind the row when it is selected (or hovered, faintly).</summary>
        public ImageSource IconArt { get; set; }
        /// <summary>Gradient over that art: this game's accent fading into the pane colour.</summary>
        public Brush ArtShade { get; set; }

        string stateLine;
        Brush dotBrush;
        public string StateLine { get => stateLine; set { stateLine = value; Changed("StateLine"); } }
        public Brush DotBrush { get => dotBrush; set { dotBrush = value; Changed("DotBrush"); } }

        public event PropertyChangedEventHandler PropertyChanged;
        void Changed(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public partial class MainWindow : Window
    {
        const string Caption = "아노 한글패치";

        static Brush Hex(string hex)
        {
            var b = (Brush)new BrushConverter().ConvertFromString(hex);
            b.Freeze();
            return b;
        }

        static Color HexColor(string hex) => (Color)ColorConverter.ConvertFromString(hex);

        static readonly Brush DotOk = Hex("#6CCB5F"), DotWarn = Hex("#FCE100"), DotBad = Hex("#FF99A4"),
                              DotOff = Hex("#5DFFFFFF"), DotPending = Hex("#7A9BB5");

        /// <summary>Store tile backgrounds (left to right) and logo heights, by <see cref="StoreLink"/> id.</summary>
        static readonly Dictionary<string, (string from, string to, double logoHeight, string name)> StoreLooks =
            new Dictionary<string, (string, string, double, string)>
            {
                { StoreLink.Steam, ("#1B2838", "#2A475E", 20.5, "Steam") },
                { StoreLink.Ubisoft, ("#0A5CE0", "#2B7FFF", 34, "Ubisoft Store") },
                { StoreLink.Epic, ("#202020", "#363636", 36, "Epic Games Store") },
            };

        /// <summary>Per-game palette (design 5.5): accent, text on accent, background tint.</summary>
        static readonly Dictionary<string, string[]> Palettes = new Dictionary<string, string[]>
        {
            { "anno1404", new[] { "#E4B65B", "#2A1A05", "#201010" } },
            { "anno2070", new[] { "#6CC9C3", "#0B2124", "#11232C" } },
            { "anno2205", new[] { "#8FD3F4", "#0B1A28", "#0F1C2B" } },
        };

        readonly ObservableCollection<GameRow> rows = new ObservableCollection<GameRow>();
        readonly ObservableCollection<StepItem> steps = new ObservableCollection<StepItem>();
        readonly WinLocatorEnv env = new WinLocatorEnv();
        readonly FontFamily uiFont, uiFontSemi;
        string[] stepNames;
        int activeStep;
        bool busy;
        string operation = "설치";

        GameRow Current => GameList.SelectedItem as GameRow;

        /// <param name="select">Game ID to select first (development builds, --select); null = automatic.</param>
        public MainWindow(string select = null)
        {
            InitializeComponent();
            uiFont = (FontFamily)FindResource("UiFont");
            uiFontSemi = (FontFamily)FindResource("UiFontSemi");
            StepList.ItemsSource = steps;

            var payload = PatcherPayload.FromEmbedded();
            VersionText.Text = "패처 v" + PatcherPayload.PatcherVersion + (payload.Anno1404 != null ? " · 1404 v" + payload.Anno1404.Version : "");

            foreach (var m in GameCatalog.All(payload))
            {
                var row = new GameRow { Module = m };
                row.Icon = LoadImage(m.Id, "icon.png");
                row.IconGray = Grey(row.Icon as BitmapSource);
                row.IconArt = Saturate(row.Icon as BitmapSource, 1.3);
                row.ArtShade = ArtShadeFor(m.Id);
                try { row.Candidates = GameLocator.Find(m, env).ToList(); }
                catch (Exception) { }   // not found = the "pick a folder" screen
                row.Chosen = row.Candidates.FirstOrDefault();
                Evaluate(row);
                rows.Add(row);
            }
            GameList.ItemsSource = rows;
            var first = GameCatalog.InitialGame(rows.Select(r => r.Module).ToList(),
                                                m => rows.First(r => r.Module == m).Chosen != null, select);
            GameList.SelectedItem = rows.FirstOrDefault(r => r.Module == first);
        }

        // ---- state ----

        static bool GameRunning(IGameModule m) => m.ProcessNames.Any(n => Process.GetProcessesByName(n).Length > 0);

        Installer MakeInstaller(GameRow row) =>
            new Installer(row.Chosen.Dir, row.Module, () => GameRunning(row.Module), PatcherPayload.PatcherVersion);

        /// <summary>Reads the game's install state and decides what the screen shows for it.</summary>
        void Evaluate(GameRow row)
        {
            row.Error = null;
            try
            {
                var c = row.Chosen;
                Status st = row.Module.Ready && c != null && c.Unsupported == null ? MakeInstaller(row).Detect() : null;
                row.View = StatusPresenter.Present(row.Module, c, st);
                row.StateLine = row.View.StateText;
                row.DotBrush = DotBrush(row.View.Dot);
            }
            catch (Exception ex)
            {
                row.Error = ex;
                row.View = null;
                row.StateLine = "상태 확인 실패";
                row.DotBrush = DotBad;
            }
        }

        static Brush DotBrush(Dot d)
        {
            switch (d)
            {
                case Dot.Installed: return DotOk;
                case Dot.UpdateAvailable: return DotWarn;
                case Dot.Problem: return DotBad;
                case Dot.Pending: return DotPending;
                default: return DotOff;
            }
        }

        // ---- pictures and palette ----

        static BitmapSource LoadImage(string id, string file) => LoadAsset(id + "/" + file);

        static readonly Dictionary<string, Cursor> GameCursors = new Dictionary<string, Cursor>();

        /// <summary>The game's own default mouse pointer (Assets/&lt;id&gt;/cursor.cur), or null to keep the system arrow.</summary>
        static Cursor GameCursor(string id)
        {
            if (GameCursors.TryGetValue(id, out var c)) return c;
            try
            {
                var res = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/" + id + "/cursor.cur"));
                if (res != null) using (var s = res.Stream) c = new Cursor(s);
            }
            catch (Exception) { c = null; }   // a missing or unreadable cursor only costs the decoration
            GameCursors[id] = c;
            return c;
        }

        static BitmapSource LoadAsset(string path)
        {
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri("pack://application:,,,/Assets/" + path);
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch (Exception) { return null; }
        }

        /// <summary>Greyscale copy that keeps the alpha channel (FormatConvertedBitmap to Gray8 would drop it).</summary>
        static BitmapSource Grey(BitmapSource src)
        {
            if (src == null) return null;
            var bgra = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
            int w = bgra.PixelWidth, h = bgra.PixelHeight, stride = w * 4;
            var px = new byte[stride * h];
            bgra.CopyPixels(px, stride, 0);
            for (int i = 0; i < px.Length; i += 4)
            {
                var y = (byte)(0.114 * px[i] + 0.587 * px[i + 1] + 0.299 * px[i + 2]);
                px[i] = px[i + 1] = px[i + 2] = y;
            }
            var result = BitmapSource.Create(w, h, bgra.DpiX, bgra.DpiY, PixelFormats.Bgra32, null, px, stride);
            result.Freeze();
            return result;
        }

        /// <summary>Copy with saturation scaled by <paramref name="amount"/> (CSS saturate()), alpha kept.</summary>
        static BitmapSource Saturate(BitmapSource src, double amount)
        {
            if (src == null) return null;
            var bgra = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
            int w = bgra.PixelWidth, h = bgra.PixelHeight, stride = w * 4;
            var px = new byte[stride * h];
            bgra.CopyPixels(px, stride, 0);
            for (int i = 0; i < px.Length; i += 4)
            {
                double y = 0.114 * px[i] + 0.587 * px[i + 1] + 0.299 * px[i + 2];
                for (int k = 0; k < 3; k++)
                    px[i + k] = (byte)Math.Max(0, Math.Min(255, y + (px[i + k] - y) * amount));
            }
            var result = BitmapSource.Create(w, h, bgra.DpiX, bgra.DpiY, PixelFormats.Bgra32, null, px, stride);
            result.Freeze();
            return result;
        }

        /// <summary>Row art gradient (mockup variant B): accent at 22 % → pane colour at 60 % (stop 0.6) → pane colour.</summary>
        static Brush ArtShadeFor(string id)
        {
            if (!Palettes.TryGetValue(id, out var p)) p = Palettes["anno1404"];
            var a = HexColor(p[0]);
            var b = HexColor("#202020");
            var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            g.GradientStops.Add(new GradientStop(Color.FromArgb(0x38, a.R, a.G, a.B), 0));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(0x99, b.R, b.G, b.B), 0.6));
            g.GradientStops.Add(new GradientStop(b, 1));
            g.Freeze();
            return g;
        }

        void ApplyPalette(string id)
        {
            if (!Palettes.TryGetValue(id, out var p)) p = Palettes["anno1404"];
            Resources["Accent"] = Hex(p[0]);
            Resources["AccentInk"] = Hex(p[1]);
            var tint = HexColor(p[2]);
            var shade = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(0xEB, tint.R, tint.G, tint.B), 0));
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(0xC7, tint.R, tint.G, tint.B), 0.44));
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, tint.R, tint.G, tint.B), 1));
            shade.Freeze();
            Resources["TintShade"] = shade;
        }

        /// <summary>Edition label in spaced capitals (WPF has no letter-spacing, so one TextBlock per character; UI Automation sees the whole label).</summary>
        void SetEdition(string label)
        {
            Edition.Children.Clear();
            System.Windows.Automation.AutomationProperties.SetName(Edition, label ?? "");
            Edition.Visibility = string.IsNullOrEmpty(label) ? Visibility.Hidden : Visibility.Visible; // Hidden keeps the row height so the stack does not jump between games
            foreach (var ch in label ?? "")
                Edition.Children.Add(new TextBlock
                {
                    Text = ch.ToString(),
                    FontSize = 12.5,
                    FontFamily = uiFontSemi,
                    Margin = new Thickness(0, 0, 2, 0),   // letter-spacing 0.16em
                    Foreground = (Brush)Resources["Accent"],
                });
        }

        // ---- showing the selected game ----

        void GameList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (Current == null) return;
            var id = Current.Module.Id;
            ApplyPalette(id);
            Cursor = GameCursor(id);
            SetEdition(Current.Module.EditionLabel);
            Hero.Source = LoadImage(id, "hero.jpg");
            Logo.Source = LoadImage(id, "logo.png");
            Logo.ToolTip = Current.Module.Title;
            ShowSelected();
        }

        void ShowPanel(UIElement panel)
        {
            foreach (var p in new UIElement[] { IdlePanel, WorkPanel, ErrorPanel })
                p.Visibility = p == panel ? Visibility.Visible : Visibility.Collapsed;
        }

        void SetState(string text, Brush dot)
        {
            StateText.Text = text;
            StateDot.Fill = dot;
        }

        void ShowFolder(GameRow row)
        {
            var c = row.Chosen;
            if (c == null)
            {
                FolderPath.Visibility = Visibility.Collapsed;
                FolderSource.Text = "게임 폴더를 찾지 못했습니다";
                ChangeLink.Visibility = Visibility.Collapsed;
                return;
            }
            FolderPath.Visibility = Visibility.Visible;
            FolderPath.Text = c.Dir;
            FolderSource.Text = "· " + c.Source;
            ChangeLink.Visibility = row.Module.Ready && !busy ? Visibility.Visible : Visibility.Collapsed;
            ChangeLink.Content = row.Candidates.Count >= 2 ? "변경 ▾" : "변경";
        }

        /// <param name="finished">The action that just finished (its done sentence is shown), or null.</param>
        void ShowSelected(GameAction? finished = null)
        {
            var row = Current;
            if (row == null) return;
            ShowFolder(row);
            if (row.Error != null) { operation = "상태 확인"; ShowError(row.Error); return; }
            var v = finished.HasValue ? StatusPresenter.Finished(finished.Value, row.View) : row.View;
            SetState(v.StateText, DotBrush(v.Dot));
            SetButton(PrimaryButton, v.PrimaryLabel);
            SetButton(SecondaryButton, v.SecondaryLabel);
            HintText.Text = v.Hint;
            HintSubText.Text = v.HintSub;
            ShowStores(row);
#if DEVBUILD
            MoreButton.Visibility = row.Module.Ready && row.Chosen != null && row.Chosen.Unsupported == null ? Visibility.Visible : Visibility.Collapsed;
#endif
            ShowPanel(IdlePanel);
        }

        /// <summary>"게임 없음": one tile per store that sells the game; hidden in every other state.</summary>
        void ShowStores(GameRow row)
        {
            StoreRow.Children.Clear();
            var links = row.Chosen == null ? GameCatalog.Stores(row.Module.Id) : new StoreLink[0];
            StorePanel.Visibility = links.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            foreach (var link in links)
            {
                if (!StoreLooks.TryGetValue(link.Store, out var look)) continue;
                var bg = new LinearGradientBrush(HexColor(look.from), HexColor(look.to), 0);
                bg.Freeze();
                var logo = new Image
                {
                    Source = LoadAsset("stores/" + link.Store + ".png"),
                    Height = look.logoHeight,
                    Stretch = Stretch.Uniform,
                };
                RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);
                var tile = new Button { Style = (Style)FindResource("StoreTile"), Background = bg, Content = logo, ToolTip = look.name + "에서 보기" };
                System.Windows.Automation.AutomationProperties.SetName(tile, look.name);
                var url = link.Url;
                tile.Click += (o, e) => OpenUrl(url);
                StoreRow.Children.Add(tile);
            }
        }

        static void SetButton(Button b, string label)
        {
            b.Content = label;
            b.Visibility = label == null ? Visibility.Collapsed : Visibility.Visible;
        }

        // ---- actions ----

        void Primary_Click(object sender, RoutedEventArgs e) { if (Current?.View?.Primary is GameAction a) Do(a); }

        void Secondary_Click(object sender, RoutedEventArgs e) { if (Current?.View?.Secondary is GameAction a) Do(a); }

        async void Do(GameAction a)
        {
            if (busy || Current == null) return;
            switch (a)
            {
                case GameAction.Install:
                case GameAction.Update:
                case GameAction.Reinstall:
                    await Install(a, false);
                    break;
                case GameAction.Uninstall:
                case GameAction.Recover:
                    await Uninstall(a == GameAction.Recover);
                    break;
                case GameAction.CleanLeftovers:
                    await CleanLeftovers();
                    break;
                case GameAction.PickFolder:
                    PickFolder();
                    break;
                case GameAction.OpenSite:
                    OpenUrl(SiteLinks.Home);
                    break;
            }
        }

        async Task Install(GameAction a, bool acceptForeign)
        {
            var row = Current;
            if (row.Chosen == null) return;
            if (GameRunning(row.Module)) { operation = "설치"; ShowError(new GameRunningException()); return; }
            var proxy = row.Module.ProxyDll?.RelPath;
            if (!acceptForeign && proxy != null)
            {
                var dll = Path.Combine(row.Chosen.Dir, proxy);
                if (File.Exists(dll) && !row.Module.IsOurProxyDll(dll))
                {
                    var r = MessageBox.Show(this, "게임 폴더에 다른 모드가 쓰는 " + proxy + " 파일이 있습니다.\n설치하면 그 모드가 꺼지고, 제거할 때 되돌립니다.\n\n계속할까요?",
                                            Caption, MessageBoxButton.OKCancel, MessageBoxImage.Warning);
                    if (r != MessageBoxResult.OK) return;
                    acceptForeign = true;
                }
            }
            var inst = MakeInstaller(row);
            operation = "설치";
            var title = a == GameAction.Update ? "업데이트하는 중…" : a == GameAction.Reinstall ? "다시 설치하는 중…" : "설치하는 중…";
            bool accept = acceptForeign;
            await Run(row, title, new[] { "원본 백업", "패치 파일 만들기", "게임 파일 교체", "글꼴·보조 파일 복사", Installer.StepVerify },
                      p => inst.Install(p, accept), null,
                      a);
        }

        async Task Uninstall(bool recover)
        {
            var row = Current;
            if (row.Chosen == null) return;
            var inst = MakeInstaller(row);
            operation = "제거";
            await Run(row, recover ? "복구하는 중…" : "제거하는 중…", new[] { "백업 확인", "원본 복원", "추가 파일 삭제" },
                      p => inst.Uninstall(p), null,
                      recover ? GameAction.Recover : GameAction.Uninstall);
        }

        async Task CleanLeftovers()
        {
            var row = Current;
            if (row.Chosen == null) return;
            var inst = MakeInstaller(row);
            operation = "정리";
            await Run(row, "정리하는 중…", new[] { "남은 한글패치 파일 삭제" }, p => inst.RemoveLeftovers(), null,
                      GameAction.CleanLeftovers);
        }

        void More_Click(object sender, RoutedEventArgs e)
        {
            MoreButton.ContextMenu.PlacementTarget = MoreButton;
            MoreButton.ContextMenu.Placement = PlacementMode.Bottom;
            MoreButton.ContextMenu.IsOpen = true;
        }

        async void DryRun_Click(object sender, RoutedEventArgs e)
        {
            var row = Current;
            if (busy || row?.Chosen == null) return;
            var outDir = Path.Combine(Path.GetTempPath(), "AnnoKR-dryrun-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            var inst = MakeInstaller(row);
            var source = row.Chosen.Source;
            operation = "시험 실행";
            await Run(row, "시험 실행 중…", new[] { "원본 판정", "패치 파일 만들기 (임시 폴더)" },
                      p => inst.DryRun(outDir, p, source), m => 1, null);
            if (!busy && ErrorPanel.Visibility != Visibility.Visible)
            {
                HintText.Text = "시험 실행 보고서를 만들었습니다. 문제를 제보할 때 이 파일을 첨부해 주세요.";
                HintSubText.Text = Path.Combine(outDir, "report.txt");
                try { Process.Start("explorer.exe", "\"" + outDir + "\""); } catch (Exception) { }
            }
        }

        // ---- working panel ----

        /// <param name="names">Step names; a progress message equal to a name makes that step active.</param>
        /// <param name="otherStep">Step for any other message (null = stay); other messages are shown after the active step's name.</param>
        async Task Run(GameRow row, string title, string[] names, Action<IProgress<string>> work, Func<string, int> otherStep, GameAction? finished)
        {
            busy = true;
            CloseButton.IsEnabled = false;
            GameList.IsEnabled = false;
            ChangeLink.Visibility = Visibility.Collapsed;
            row.StateLine = title.TrimEnd('…').Replace("하는 중", " 중");
            row.DotBrush = DotWarn;
            SetState(title, DotWarn);
            stepNames = names;
            steps.Clear();
            BarScale.ScaleX = 0;
            Mark(0, null);
            ShowPanel(WorkPanel);

            var progress = new Progress<string>(m =>
            {
                int i = Array.IndexOf(stepNames, m);
                if (i >= 0) Mark(i, null);
                else Mark(otherStep != null ? otherStep(m) : activeStep, m);
            });
            Exception failed = null;
            try { await Task.Run(() => work(progress)); }
            catch (Exception ex) { failed = ex; }
            busy = false;
            CloseButton.IsEnabled = true;
            GameList.IsEnabled = true;
            Evaluate(row);
            if (failed != null) { ShowFolder(row); ShowError(failed); return; }
            Mark(stepNames.Length, null);
            ShowSelected(finished);
        }

        void Mark(int active, string detail)
        {
            activeStep = active;
            steps.Clear();
            for (int i = 0; i < stepNames.Length; i++)
                steps.Add(i < active ? new StepItem { Text = "✓ " + stepNames[i], Brush = (Brush)FindResource("StepDone"), Font = uiFont }
                        : i == active ? new StepItem { Text = "● " + stepNames[i] + (detail != null ? " · " + detail : ""), Brush = (Brush)FindResource("Ink"), Font = uiFontSemi }
                        : new StepItem { Text = "○ " + stepNames[i], Brush = (Brush)FindResource("StepWaiting"), Font = uiFont });
            int n = stepNames.Length;
            StepCount.Text = Math.Min(active + 1, n) + " / " + n + " 단계";
            var to = active >= n ? 1.0 : (active + 0.5) / n;
            BarScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(250)));
        }

        // ---- errors ----

        void ShowError(Exception ex)
        {
            SetState("문제가 생겼습니다", DotBad);
            ErrorSub.Text = ex is RollbackFailedException ? "원본 백업은 _annokr_backup에 남아 있습니다."
                          : operation == "설치" ? "게임 파일은 설치 전 상태로 되돌려 두었습니다."
                          : operation == "제거" ? "백업은 그대로 있습니다. 게임을 끄고 다시 시도해 주세요."
                          : "게임 파일은 바꾸지 않았습니다.";
            AdminButton.Visibility = ex is UnauthorizedAccessException ? Visibility.Visible : Visibility.Collapsed;
            ErrorText.Text = ex is UnauthorizedAccessException ? "게임 폴더에 쓸 권한이 없습니다."
                           : ex is NotOriginalException no ? no.Message + "\n" + string.Join("\n", no.Traces.Take(4))
                           : ex.Message;
            ErrorDetail.Text = ex.ToString();
            ErrorDetail.Visibility = Visibility.Collapsed;
            ShowPanel(ErrorPanel);
        }

        void Detail_Click(object sender, RoutedEventArgs e) =>
            ErrorDetail.Visibility = ErrorDetail.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;

        void Back_Click(object sender, RoutedEventArgs e)
        {
            if (Current == null) return;
            Evaluate(Current);
            ShowSelected();
        }

        void Admin_Click(object sender, RoutedEventArgs e)
        {
            // The elevated copy checks the single-instance mutex at start, so let go of it first; take it back if
            // the copy did not start (UAC cancelled).
            var app = (App)Application.Current;
            app.ReleaseSingleInstance();
            try
            {
                Process.Start(new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName) { UseShellExecute = true, Verb = "runas" });
                app.Shutdown();
            }
            catch (Exception) { app.AcquireSingleInstance(); }
        }

        // ---- game folder ----

        void Change_Click(object sender, RoutedEventArgs e)
        {
            var row = Current;
            if (busy || row == null || !row.Module.Ready) return;
            if (row.Candidates.Count < 2) { PickFolder(); return; }
            var menu = new ContextMenu { PlacementTarget = ChangeLink, Placement = PlacementMode.Bottom };
            foreach (var c in row.Candidates)
            {
                var header = new StackPanel { Orientation = Orientation.Horizontal };
                header.Children.Add(new TextBlock { Text = c.Dir });
                header.Children.Add(new TextBlock { Text = c.Source, Foreground = (Brush)FindResource("Dim"), FontSize = 12, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
                var item = new MenuItem { Header = header };
                var picked = c;
                item.Click += (o, ev) => { row.Chosen = picked; Evaluate(row); ShowSelected(); };
                menu.Items.Add(item);
            }
            var pick = new MenuItem { Header = new TextBlock { Text = "직접 선택…" } };
            pick.Click += (o, ev) => PickFolder();
            menu.Items.Add(pick);
            menu.IsOpen = true;
        }

        void PickFolder()
        {
            var row = Current;
            if (busy || row == null || !row.Module.Ready) return;
            var m = row.Module;
            var exe = Path.GetFileName(m.RequiredExe);
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = m.Title + " 폴더의 " + exe + " 파일을 고르세요",
                Filter = GameLocator.PickFilter(m),
                CheckFileExists = true,
            };
            if (row.Chosen != null && Directory.Exists(row.Chosen.Dir)) dlg.InitialDirectory = row.Chosen.Dir;
            if (dlg.ShowDialog(this) != true) return;
            var pickedDir = Path.GetDirectoryName(dlg.FileName);
            var dir = GameLocator.ResolvePicked(m, pickedDir, env);
            if (dir == null)
            {
                MessageBox.Show(this, m.UnsupportedEdition(pickedDir) ?? "이 폴더에서 패치할 게임 파일을 찾지 못했습니다.", Caption);
                return;
            }
            try
            {
                var settings = PatcherSettings.Load(env);
                settings.PickedDirs[m.Id] = dir;
                settings.Save(env.LocalAppData);
            }
            catch (Exception) { }   // remembering the folder is a convenience only
            row.Candidates.RemoveAll(c => string.Equals(c.Dir, dir, StringComparison.OrdinalIgnoreCase));
            row.Chosen = new Candidate { Dir = dir, Source = GameLocator.SourcePicked };
            row.Candidates.Insert(0, row.Chosen);
            Evaluate(row);
            ShowSelected();
        }

        // ---- links and window ----

        static void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch (Exception) { }
        }

        void Site_Click(object sender, RoutedEventArgs e) => OpenUrl(SiteLinks.Home);

        void Report_Click(object sender, RoutedEventArgs e) => OpenUrl(SiteLinks.Report(Current?.Module.Id ?? "anno1404"));

        void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

        void Close_Click(object sender, RoutedEventArgs e)
        {
            if (!busy) Close();
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        /// <summary>Windows 11: ask DWM for the system's rounded window corners (Windows 10 has no such attribute; the
        /// call fails there and the window keeps square corners).</summary>
        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            try
            {
                const int DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWCP_ROUND = 2;
                int pref = DWMWCP_ROUND;
                DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int));
            }
            catch (Exception) { }
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (busy) e.Cancel = true;
            base.OnClosing(e);
        }
    }
}
