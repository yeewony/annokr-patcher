using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using AnnoKR.Core;
using AnnoKR.Core.Games;
using AnnoKR.Core.Locate;

namespace AnnoKR.Patcher
{
    public partial class App : Application
    {
        const string Caption = "아노 한글패치";
        Mutex single, single1404;

        [DllImport("kernel32.dll")] static extern bool AttachConsole(int pid);

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            string select = null, dataSource = null, dataStore = null, game = null;
            int shot = -1;
#if DEVBUILD
            // The command line (--dry-run, --locate, --select) exists only in development builds (PatcherVersion 0);
            // release builds open the window.
            CliArgs args;
            try { args = CliArgs.Parse(e.Args); }
            catch (ArgumentException ex)
            {
                AttachConsole(-1);
                Console.Error.WriteLine(ex.Message);
                Console.Error.WriteLine(CliArgs.Usage);
                Shutdown(2);
                return;
            }
            if (args.IsCommandLine)
            {
                AttachConsole(-1);
                Shutdown(RunCommandLine(args));
                return;
            }
            select = args.Select;
            dataSource = args.DataSource;
            dataStore = args.DataStore;
            game = args.Game;
            shot = args.Shot;
#endif
            if (!AcquireSingleInstance())
            {
                MessageBox.Show("한글패치 창이 이미 열려 있습니다.", Caption);
                Shutdown(0);
                return;
            }
            DispatcherUnhandledException += (o, ev) =>
            {
                MessageBox.Show("예상하지 못한 오류가 생겼습니다.\n\n" + ev.Exception, Caption, MessageBoxButton.OK, MessageBoxImage.Error);
                ev.Handled = true;
            };
            try { new MainWindow(select, dataSource, dataStore, game, shot).Show(); }
            catch (Exception ex)
            {
                MessageBox.Show("패처를 시작하지 못했습니다.\n\n" + ex, Caption, MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(2);
            }
        }

#if DEVBUILD
        static int RunCommandLine(CliArgs a)
        {
            if (a.Help) { Console.WriteLine(CliArgs.Usage); return 0; }
            try
            {
                var modules = GameCatalog.All(PatcherPayload.FromEmbedded());
                var env = new WinLocatorEnv();
                if (a.Locate)
                {
                    foreach (var m in modules)
                        foreach (var c in GameLocator.Find(m, env))
                            Console.WriteLine(m.Id + "\t" + c.Source + "\t" + c.Dir + (c.Unsupported != null ? "\t" + c.Unsupported : ""));
                    return 0;
                }

                var module = modules.FirstOrDefault(m => m.Id == a.Title);
                if (module == null)
                {
                    Console.Error.WriteLine("알 수 없는 게임 ID: " + a.Title + " (" + string.Join(", ", modules.Select(m => m.Id)) + ")");
                    return 2;
                }
                if (!module.Ready)
                {
                    Console.Error.WriteLine(module.Title + " 한글패치는 아직 준비 중입니다.");
                    return 2;
                }
                string game = a.Game, source = "명령줄 지정 (--game)";
                if (game == null)
                {
                    var found = GameLocator.Find(module, env).FirstOrDefault(c => c.Unsupported == null);
                    game = found?.Dir;
                    source = found?.Source;
                }
                if (!module.IsValidGameDir(game))
                {
                    Console.Error.WriteLine("게임 폴더를 찾지 못했습니다. --game <폴더>로 지정하세요.");
                    return 1;
                }
                var outDir = a.Out ?? Path.Combine(Path.GetTempPath(), "AnnoKR-dryrun-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
                var inst = new Installer(game, module, () => false, PatcherPayload.PatcherVersion);
                var r = inst.DryRun(outDir, new Progress<string>(s => { }), source);
                Console.WriteLine(r.Report);
                Console.WriteLine("출력 폴더: " + outDir);
                return r.Ok ? 0 : 1;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("오류: " + ex);
                return 2;
            }
        }
#endif

        /// <summary>One window at a time, also against the old 1404 installer (v1, v2), which used its own mutex name.</summary>
        internal bool AcquireSingleInstance()
        {
            bool first, first1404;
            try
            {
                single = new Mutex(true, "AnnoKRPatcher", out first);
                single1404 = new Mutex(true, "AnnoKR1404Patcher", out first1404);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException || ex is WaitHandleCannotBeOpenedException)
            {
                // the mutex belongs to a copy running as administrator: it is open
                ReleaseSingleInstance();
                return false;
            }
            if (first && first1404) return true;
            ReleaseSingleInstance();
            return false;
        }

        /// <summary>Let go of the single-instance mutexes (before starting the elevated copy of this exe).</summary>
        internal void ReleaseSingleInstance()
        {
            Release(ref single);
            Release(ref single1404);
        }

        static void Release(ref Mutex m)
        {
            if (m == null) return;
            try { m.ReleaseMutex(); } catch (ApplicationException) { }   // not owned (another window had it)
            m.Dispose();
            m = null;
        }

        protected override void OnExit(ExitEventArgs e)
        {
            ReleaseSingleInstance();
            base.OnExit(e);
        }
    }
}
