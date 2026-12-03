using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using AnnoKR.Core;
using AnnoKR.Core.Games.Anno1404;
using AnnoKR.Core.Locate;

namespace AnnoKR.Patcher
{
    public partial class App : Application
    {
        Mutex single;

        [DllImport("kernel32.dll")] static extern bool AttachConsole(int pid);

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
#if DEVBUILD
            // Dry run (--dry-run) exists only in development builds (PatcherVersion 0); release builds open the window.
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
#endif
            single = new Mutex(true, "AnnoKR1404Patcher", out bool first);
            if (!first)
            {
                MessageBox.Show("한글패치 창이 이미 열려 있습니다.", "Anno 1404 한글패치");
                Shutdown(0);
                return;
            }
            DispatcherUnhandledException += (o, ev) =>
            {
                MessageBox.Show("예상하지 못한 오류가 생겼습니다.\n\n" + ev.Exception, "Anno 1404 한글패치", MessageBoxButton.OK, MessageBoxImage.Error);
                ev.Handled = true;
            };
            try { new MainWindow().Show(); }
            catch (Exception ex)
            {
                MessageBox.Show("설치 프로그램을 시작하지 못했습니다.\n\n" + ex, "Anno 1404 한글패치", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(2);
            }
        }

#if DEVBUILD
        static int RunCommandLine(CliArgs a)
        {
            if (a.Help) { Console.WriteLine(CliArgs.Usage); return 0; }
            try
            {
                var module = new Anno1404Module(PatcherPayload.FromEmbedded().Anno1404);
                var game = a.Game ?? GameLocator.Find(module, new WinLocatorEnv()).FirstOrDefault()?.Dir;
                if (!module.IsValidGameDir(game))
                {
                    Console.Error.WriteLine("게임 폴더를 찾지 못했습니다. --game <폴더>로 지정하세요.");
                    return 1;
                }
                var outDir = a.Out ?? Path.Combine(Path.GetTempPath(), "AnnoKR-dryrun-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
                var inst = new Installer(game, module, () => false);
                var r = inst.DryRun(outDir, new Progress<string>(s => { }));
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

        protected override void OnExit(ExitEventArgs e)
        {
            single?.Dispose();
            base.OnExit(e);
        }
    }
}
