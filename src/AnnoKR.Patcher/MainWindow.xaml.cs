using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using AnnoKR.Core;
using AnnoKR.Core.Games;
using AnnoKR.Core.Locate;
using AnnoKR.Core.Ui;
using AnnoKR.Core.Update;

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
        public string AccessName => Module.Title + ", " + StateLine;
        /// <summary>The game's menu picture: laid over the whole window frame when the row is selected.</summary>
        public ImageSource Hero { get; set; }
        /// <summary>Small copies of the picture used as the row cover when not selected (hovered = colour).</summary>
        public ImageSource ArtColor { get; set; }
        public ImageSource ArtGray { get; set; }
        public ImageSource YearColor { get; set; }
        public ImageSource YearGray { get; set; }
        public double YearHeight { get; set; }
        /// <summary>Row's offset inside the window frame (negative), so the selected row continues the panel's picture.</summary>
        public double ArtTop { get; set; }
        public Brush SeamShade { get; set; }
        public Brush HoverShade { get; set; }
        public Color GlowColor { get; set; }

        string stateLine;
        Brush dotBrush;
        bool lit, aboveSel, belowSel;
        double glowOpacity;
        public string StateLine { get => stateLine; set { stateLine = value; Changed("StateLine"); Changed("AccessName"); } }
        public Brush DotBrush { get => dotBrush; set { dotBrush = value; Changed("DotBrush"); } }
        /// <summary>Hovered row, or the selected one when the mouse is elsewhere: big colour year logo.</summary>
        public bool Lit { get => lit; set { if (lit != value) { lit = value; Changed("Lit"); } } }
        public bool AboveSel { get => aboveSel; set { if (aboveSel != value) { aboveSel = value; Changed("AboveSel"); } } }
        public bool BelowSel { get => belowSel; set { if (belowSel != value) { belowSel = value; Changed("BelowSel"); } } }
        public double GlowOpacity { get => glowOpacity; set { if (glowOpacity != value) { glowOpacity = value; Changed("GlowOpacity"); } } }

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

        /// <summary>Embedded data, with each game's newest downloaded data in its place (DataUpdates.UseSaved).</summary>
        PatcherPayload payload;
        readonly DataStore store;
        readonly IDataSource dataSource;
        /// <summary>manifest.json of the latest annokr-db release; null until (and unless) the online check succeeds.</summary>
        DataManifest manifest;

        /// <param name="select">Game ID to select first (development builds, --select); null = automatic.</param>
        /// <param name="dataSource">Folder with manifest.json and the zips instead of GitHub (development builds); null = GitHub.</param>
        /// <param name="game">Folder used for the <paramref name="select"/> game instead of the found ones (development builds, --game).</param>
        /// <param name="shot">Screenshots (development builds, --shot): this version in the footer, no development menu; -1 = off.</param>
        /// <param name="dataStore">Folder for downloaded data (development builds); null = %LOCALAPPDATA%\AnnoKR\data.</param>
        readonly bool shot;

        public MainWindow(string select = null, string dataSource = null, string dataStore = null, string game = null, int shot = -1)
        {
            InitializeComponent();
            uiFont = (FontFamily)FindResource("UiFont");
            uiFontSemi = (FontFamily)FindResource("UiFontSemi");
            StepList.ItemsSource = steps;

            store = new DataStore(dataStore ?? DataStore.DefaultRoot);
            this.dataSource = dataSource != null ? (IDataSource)new FolderSource(dataSource) : new GitHubReleaseSource();
            payload = PatcherPayload.FromEmbedded();
            try { payload = DataUpdates.UseSaved(payload, store); }
            catch (Exception) { }   // unreadable download folder: the embedded data stays
            VersionText.Text = "패처  v" + (shot >= 0 ? shot : PatcherPayload.PatcherVersion);
            this.shot = shot >= 0;

            var modules = GameCatalog.All(payload).ToList();
            double rowH = (BodyHeight - BrandHeight) / Math.Max(1, modules.Count);
            for (int i = 0; i < modules.Count; i++)
            {
                var m = modules[i];
                var row = new GameRow { Module = m };
                var hero = LoadImage(m.Id, "hero.jpg");
                var small = LoadAsset(m.Id + "/hero.jpg", 480);
                row.Hero = hero;
                row.ArtColor = small;
                row.ArtGray = Saturate(small, 0.3);
                row.YearColor = LoadImage(m.Id, "year.png");
                row.YearGray = Grey(row.YearColor as BitmapSource);
                row.YearHeight = YearHeights.TryGetValue(m.Id, out var yh) ? yh : 28;
                row.ArtTop = -(BrandHeight + i * rowH);
                var p = PaletteFor(m.Id);
                row.SeamShade = SeamShade(HexColor(p[2]), 0);
                row.HoverShade = HoverShade(HexColor(p[0]));
                row.GlowColor = HexColor(p[0]);
                try { row.Candidates = GameLocator.Find(m, env).ToList(); }
                catch (Exception) { }   // not found = the "pick a folder" screen
                if (game != null && m.Id == select)   // not remembered: only this window uses it
                    row.Candidates = new List<Candidate> { new Candidate { Dir = Path.GetFullPath(game), Source = GameLocator.SourcePicked } };
                row.Chosen = row.Candidates.FirstOrDefault();
                Evaluate(row);
                rows.Add(row);
            }
            GameList.ItemsSource = rows;
            // start on home; development builds can open a game first (--select)
            var first = select == null ? null : GameCatalog.InitialGame(rows.Select(r => r.Module).ToList(),
                                                                         m => rows.First(r => r.Module == m).Chosen != null, select);
            GameList.SelectedItem = rows.FirstOrDefault(r => r.Module == first);
            if (GameList.SelectedItem == null) ShowHome();
            GameList.MouseMove += GameList_MouseMove;
            Loaded += (o, e) => CheckOnline();
        }

        // ---- translation update (AGENTS.md "번역 업데이트 방식") ----

        /// <summary>Reads manifest.json of the latest release in the background. No network, no release, a bad
        /// manifest: nothing changes on screen.</summary>
        async void CheckOnline()
        {
            var src = dataSource;
            SetHomeCheck(DataCheck.CheckingText, DataCheckKind.Checking);
            bool reached = false;
            var work = Task.Run(() =>
            {
                byte[] bytes;
                try { bytes = src.Get(DataManifest.FileName, 1024 * 1024); }
                catch (WebException ex) when ((ex.Response as HttpWebResponse)?.StatusCode == HttpStatusCode.NotFound)
                { reached = true; return null; }   // no release yet
                catch (InvalidDataException) { reached = true; return null; }   // release without manifest.json
                catch (Exception) { return null; }
                try { var m = DataManifest.Parse(bytes); reached = true; return m; }
                catch (Exception) { return null; }   // unreadable manifest: as if not reached
            });
            await Task.WhenAll(work, Task.Delay(700));   // let "확인 중" be seen
            manifest = work.Result;
            var result = DataCheck.Result(rows.Select(r => r.Module).ToList(), reached, manifest);
            SetHomeCheck(result.Text, result.Kind);
            if (manifest == null) return;
            if (DataUpdates.PatcherOutdated(manifest, PatcherPayload.PatcherVersion))
            {
                VersionText.Text += "  ·  새 패처 v" + manifest.Patcher.Version;
                VersionText.Foreground = DotWarn;
                VersionText.Cursor = Cursors.Hand;
                VersionText.ToolTip = "배포 사이트에서 새 패처 받기";
                VersionText.MouseLeftButtonUp += (o, e) => OpenUrl(SiteLinks.Home);
            }
            foreach (var r in rows)
                if (!(busy && r == Current)) Evaluate(r);
            if (!busy && Current != null && IdlePanel.Visibility == Visibility.Visible) ShowSelected();
        }

        void SetHomeCheck(string text, DataCheckKind kind)
        {
            HomeCheckText.Text = text;
            HomeCheckDot.Fill = kind == DataCheckKind.Latest ? DotOk
                              : kind == DataCheckKind.Update || kind == DataCheckKind.NeedPatcher ? DotWarn
                              : kind == DataCheckKind.Offline ? DotOff : DotPending;
        }

        DataOffer OfferFor(GameRow row) =>
            manifest == null || !row.Module.Ready ? null : DataUpdates.Offer(manifest, row.Module.Id, row.Module.DataVersion);

        /// <summary>Downloads the offered data, checks size, SHA256 and that it loads, keeps it for later starts and
        /// uses it from now on. Only data: the game DLL stays the one inside this exe.</summary>
        async Task DownloadData()
        {
            var row = Current;
            var offer = OfferFor(row);
            if (offer == null || offer.NeedsNewPatcher) return;
            var id = row.Module.Id;
            var src = dataSource;
            var basePayload = payload;
            PatcherPayload updated = null;
            Exception failed = null;
            operation = "번역 받기";
            await Run(row, "번역 받는 중…", new[] { "내려받기", "확인", "저장" }, p =>
            {
                try
                {
                    p.Report("내려받기");
                    var zip = src.Get(offer.Release.File, DataManifest.MaxZipSize);
                    p.Report("확인");
                    var files = DataUpdates.Accept(zip, offer.Release, basePayload, id, out var up);
                    p.Report("저장");
                    try { store.Save(id, offer.Version, offer.Release.MinDll, files); }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }   // used for this run only
                    updated = up;
                    row.Module = GameCatalog.All(up).First(m => m.Id == id);
                }
                catch (Exception ex) { failed = ex; }
            }, null, GameAction.DownloadData);
            if (updated != null) payload = updated;
            if (failed != null && Current == row && !busy)
            {
                HintText.Text = "새 번역을 받지 못했습니다. 지금 들어 있는 번역(v" + row.Module.DataVersion + ")으로도 설치할 수 있습니다.";
                HintSubText.Text = failed is WebException
                    ? "인터넷 연결을 확인한 뒤 다시 눌러 주세요." : failed.Message;
            }
        }

        // ---- timeline hover ----

        GameRow hovered;

        void GameList_MouseMove(object sender, MouseEventArgs e)
        {
            var item = ItemsControl.ContainerFromElement(GameList, e.OriginalSource as DependencyObject) as ListBoxItem;
            var row = item?.DataContext as GameRow;
            if (row == hovered) return;
            hovered = row;
            UpdateRowFlags();
        }

        void GameList_MouseLeave(object sender, MouseEventArgs e)
        {
            hovered = null;
            UpdateRowFlags();
        }

        /// <summary>Lit = hovered row, else the selected one; the rows next to the selected one get a soft shadow toward it.</summary>
        void UpdateRowFlags()
        {
            var sel = Current;
            var focus = hovered ?? sel;
            int si = sel == null ? -1 : rows.IndexOf(sel);
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                r.Lit = r == focus;
                r.GlowOpacity = r == sel ? 0.45 : 0;
                r.AboveSel = si >= 0 && i == si - 1;
                r.BelowSel = si >= 0 && i == si + 1;
            }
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
                row.View = StatusPresenter.WithOffer(StatusPresenter.Present(row.Module, c, st), OfferFor(row));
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

        static BitmapSource LoadAsset(string path, int decodeWidth = 0)
        {
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri("pack://application:,,,/Assets/" + path);
                if (decodeWidth > 0) bmp.DecodePixelWidth = decodeWidth;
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

        const double BodyHeight = 488, BrandHeight = 71, NavWidth = 188, FrameWidth = 788;

        /// <summary>Year-logo heights in the timeline (the logos have different proportions).</summary>
        static readonly Dictionary<string, double> YearHeights = new Dictionary<string, double>
        {
            { "anno1404", 36 }, { "anno2070", 25 }, { "anno2205", 28 },
        };

        static string[] PaletteFor(string id) => Palettes.TryGetValue(id, out var p) ? p : Palettes["anno1404"];

        static Color Alpha(Color c, double a) => Color.FromArgb((byte)Math.Round(a * 255), c.R, c.G, c.B);

        /// <summary>The shade over the game's picture, in window coordinates (x = 0 at the window's left edge), so the selected
        /// row and the right panel darken as one picture: darker under the timeline, a lighter seam at the timeline edge,
        /// darker again behind the text, clear on the right. <paramref name="left"/> = the element's x in the window.</summary>
        static Brush SeamShade(Color tint, double left)
        {
            var g = new LinearGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute,
                StartPoint = new Point(-left, 0),
                EndPoint = new Point(FrameWidth - left, 0),
            };
            g.GradientStops.Add(new GradientStop(Alpha(tint, 0.8), 0));
            g.GradientStops.Add(new GradientStop(Alpha(tint, 0.5), NavWidth / FrameWidth));
            g.GradientStops.Add(new GradientStop(Alpha(tint, 0.8), 236 / FrameWidth));
            g.GradientStops.Add(new GradientStop(Alpha(tint, 0.72), 0.59));
            g.GradientStops.Add(new GradientStop(Alpha(tint, 0), 1));
            g.Freeze();
            return g;
        }

        /// <summary>Hovered (not selected) row: dark on the left, lighter, then a hint of the game's accent at the edge.</summary>
        static Brush HoverShade(Color accent)
        {
            var dark = HexColor("#101010");
            var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            g.GradientStops.Add(new GradientStop(Alpha(dark, 0.78), 0));
            g.GradientStops.Add(new GradientStop(Alpha(dark, 0.35), 0.7));
            g.GradientStops.Add(new GradientStop(Alpha(accent, 0.18), 1));
            g.Freeze();
            return g;
        }

        /// <summary>Top band of the right side: the tint thick at the top, fading out, so it reads as the place to drag the window.</summary>
        static Brush DragShade(Color tint)
        {
            var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            g.GradientStops.Add(new GradientStop(Alpha(tint, 1), 0));
            g.GradientStops.Add(new GradientStop(Alpha(tint, 0.85), 0.4));
            g.GradientStops.Add(new GradientStop(Alpha(tint, 0.4), 0.75));
            g.GradientStops.Add(new GradientStop(Alpha(tint, 0), 1));
            g.Freeze();
            return g;
        }

        void ApplyPalette(string id)
        {
            var p = PaletteFor(id);
            Resources["Accent"] = Hex(p[0]);
            Resources["AccentInk"] = Hex(p[1]);
            var tint = HexColor(p[2]);
            Resources["PanelTint"] = Hex(p[2]);
            Resources["TintShade"] = SeamShade(tint, NavWidth);
            Resources["DragShade"] = DragShade(tint);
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
            UpdateRowFlags();
            if (Current == null) { ShowHome(); return; }
            ShowHome(false);
            var id = Current.Module.Id;
            ApplyPalette(id);
            Cursor = GameCursor(id);
            SetEdition(Current.Module.EditionLabel);
            Hero.Source = Current.Hero;
            Logo.Source = LoadImage(id, "logo.png");
            Logo.ToolTip = Current.Module.Title;
            ShowSelected();
        }

        /// <summary>Home (brand block): no game selected, a short introduction instead of the game panel.</summary>
        void ShowHome(bool home = true)
        {
            HomePanel.Visibility = home ? Visibility.Visible : Visibility.Collapsed;
            GamePanel.Visibility = home ? Visibility.Collapsed : Visibility.Visible;
            BrandButton.Background = home ? Hex("#14FFFFFF") : Brushes.Transparent;
            TextElement.SetForeground(BrandSub, home ? Hex("#E6FFFFFF") : Hex("#8CFFFFFF"));
            if (!home) return;
            HomeIntro.Visibility = Visibility.Visible;
            LicensePanel.Visibility = Visibility.Collapsed;
            Cursor = null;
            Resources["DragShade"] = DragShade(HexColor("#202020"));
        }

        void Brand_Click(object sender, RoutedEventArgs e)
        {
            if (busy) return;
            GameList.SelectedItem = null;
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
            MoreButton.Visibility = !shot && row.Module.Ready && row.Chosen != null && row.Chosen.Unsupported == null ? Visibility.Visible : Visibility.Collapsed;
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
                case GameAction.Overwrite:
                    var ok = MessageBox.Show(this,
                        "게임 파일이 한글패치가 알고 있는 원본과 다릅니다(다른 한글패치가 깔렸거나 게임 버전이 다름).\n"
                        + "그래도 이 한글패치로 덮어쓸까요? 나중에 [제거]하면 지금 상태로 돌아갑니다.",
                        Caption, MessageBoxButton.YesNo, MessageBoxImage.Warning);
                    if (ok == MessageBoxResult.Yes) await Install(a, false, true);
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
                case GameAction.DownloadData:
                    await DownloadData();
                    break;
            }
        }

        async Task Install(GameAction a, bool acceptForeign, bool overwrite = false)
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
                      p => inst.Install(p, accept, overwrite), null,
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
            BrandButton.IsEnabled = false;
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
            BrandButton.IsEnabled = true;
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
            catch (Exception)
            {
                // UAC cancelled. If another patcher window took the mutex meanwhile, this one closes: two windows must
                // not work on the same game folder.
                if (app.AcquireSingleInstance()) return;
                MessageBox.Show(this, "다른 한글패치 창이 열려 있어 이 창을 닫습니다.", Title);
                app.Shutdown();
            }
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

        void Db_Click(object sender, RoutedEventArgs e) => OpenUrl(SiteLinks.Db);

        void License_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(LicenseText.Text)) LicenseText.Text = Licenses();
            HomeIntro.Visibility = Visibility.Collapsed;
            LicensePanel.Visibility = Visibility.Visible;
            LicenseText.ScrollToHome();
        }

        void LicenseBack_Click(object sender, RoutedEventArgs e)
        {
            LicensePanel.Visibility = Visibility.Collapsed;
            HomeIntro.Visibility = Visibility.Visible;
        }

        /// <summary>Notices and full license texts of what this exe carries (resources /licenses, /Assets/fonts).</summary>
        static string Licenses()
        {
            string Res(string path)
            {
                try
                {
                    var info = Application.GetResourceStream(new Uri("pack://application:,,,/" + path));
                    using (var r = new System.IO.StreamReader(info.Stream, System.Text.Encoding.UTF8))
                        return r.ReadToEnd().Replace("\r\n", "\n").Trim();
                }
                catch (Exception) { return "(" + path + "를 읽지 못했습니다)"; }
            }
            var rule = new string('─', 60);
            var parts = new[]
            {
                ("IBM Plex Sans KR — 패처 화면 글꼴, Anno 2070·2205 한글 글꼴의 바탕 (SIL Open Font License 1.1)\n"
                 + "Anno 2070 글꼴 AnnoKR Head·Body·Text는 이 글꼴을 고친 것입니다.", "Assets/fonts/IBMPlexSansKR-OFL.txt"),
                ("고운돋움 Gowun Dodum — Anno 1404 한글 글꼴 (SIL Open Font License 1.1)", "licenses/GowunDodum-OFL.txt"),
                ("MinHook — Anno 1404·2070 version.dll 안에 들어 있음 (BSD 2-Clause)", "licenses/MinHook-LICENSE.txt"),
            };
            var sb = new System.Text.StringBuilder();
            sb.Append("번역 데이터는 CC BY 4.0으로 공개합니다: ").Append(SiteLinks.Db).Append("\n");
            sb.Append("ANNO는 Ubisoft Entertainment의 상표입니다. 게임 로고와 이미지의 권리는 각 권리자에게 있습니다.\n");
            foreach (var (title, path) in parts)
                sb.Append("\n").Append(rule).Append("\n").Append(title).Append("\n").Append(rule).Append("\n\n").Append(Res(path)).Append("\n");
            return sb.ToString();
        }

        void Report_Click(object sender, RoutedEventArgs e) => OpenUrl(SiteLinks.Report(Current?.Module.Id));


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
