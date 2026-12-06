using System;

namespace AnnoKR.Patcher
{
    /// <summary>Command line (development builds only): --dry-run [--title &lt;id&gt;] [--game &lt;dir&gt;] [--out &lt;dir&gt;],
    /// --locate, --help. No arguments (or only --select &lt;id&gt;) = window.</summary>
    public class CliArgs
    {
        public const string DefaultTitle = "anno1404";

        public bool DryRun, Locate, Help;
        public string Game, Out;
        /// <summary>Game ID for the dry run.</summary>
        public string Title = DefaultTitle;
        /// <summary>Game ID the window selects first (screenshots); null = automatic.</summary>
        public string Select;
        /// <summary>Folder with manifest.json and data zips used instead of the GitHub release (window).</summary>
        public string DataSource;
        /// <summary>Folder for downloaded data instead of %LOCALAPPDATA%\AnnoKR\data (window).</summary>
        public string DataStore;

        /// <summary>Screenshots (window): show "패처 vN" and hide the development menu; -1 = off.</summary>
        public int Shot = -1;

        public bool IsCommandLine => DryRun || Locate || Help;

        public const string Usage =
            "AnnoKR-Patcher [--dry-run [--title <게임 ID>] [--game <게임 폴더>] [--out <출력 폴더>]] [--locate] [--select <게임 ID>] [--data-source <폴더>] [--data-store <폴더>] [--shot <N>] [--help]\n" +
            "  --dry-run  게임 파일을 바꾸지 않고 패치를 만들어 검증한 뒤 report.txt를 씁니다. --title 기본값은 anno1404입니다.\n" +
            "  --locate   찾은 게임 폴더를 게임 ID, 출처, 폴더 순으로 한 줄씩 씁니다.\n" +
            "  --select   창을 열 때 처음 고를 게임 (anno1404, anno2070, anno2205)\n" +
            "  --data-source  번역 업데이트를 GitHub 대신 이 폴더(manifest.json과 zip)에서 받습니다.\n" +
            "  --data-store   받은 번역을 %LOCALAPPDATA%\\AnnoKR\\data 대신 이 폴더에 둡니다.\n" +
            "  --game     창에서: --select 게임에 이 폴더를 씁니다(복사본에 설치해 보기, 기억하지 않음).\n" +
            "  --shot     창에서: 스크린샷용으로 '패처 vN'을 표시하고 개발 메뉴를 숨깁니다.\n" +
            "  종료 코드: 0 성공, 1 원본 아님/게임 못 찾음, 2 기타 오류";

        public static CliArgs Parse(string[] args)
        {
            var a = new CliArgs();
            for (int i = 0; i < args.Length; i++)
            {
                string Next(string what)
                {
                    if (i + 1 >= args.Length) throw new ArgumentException(args[i] + " 뒤에 " + what + " 필요합니다");
                    return args[++i];
                }
                switch (args[i])
                {
                    case "--dry-run": a.DryRun = true; break;
                    case "--locate": a.Locate = true; break;
                    case "--title": a.Title = Next("게임 ID가"); break;
                    case "--select": a.Select = Next("게임 ID가"); break;
                    case "--game": a.Game = Next("폴더가"); break;
                    case "--out": a.Out = Next("폴더가"); break;
                    case "--data-source": a.DataSource = Next("폴더가"); break;
                    case "--data-store": a.DataStore = Next("폴더가"); break;
                    case "--shot":
                        if (!int.TryParse(Next("버전이"), out a.Shot) || a.Shot < 0) throw new ArgumentException("--shot 뒤에는 0 이상의 숫자가 와야 합니다");
                        break;
                    case "--help": case "-h": case "/?": a.Help = true; break;
                    default: throw new ArgumentException("알 수 없는 인자: " + args[i]);
                }
            }
            return a;
        }
    }
}
