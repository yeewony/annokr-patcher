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

        public bool IsCommandLine => DryRun || Locate || Help;

        public const string Usage =
            "AnnoKR-Patcher [--dry-run [--title <게임 ID>] [--game <게임 폴더>] [--out <출력 폴더>]] [--locate] [--select <게임 ID>] [--help]\n" +
            "  --dry-run  게임 파일을 바꾸지 않고 패치를 만들어 검증한 뒤 report.txt를 씁니다. --title 기본값은 anno1404입니다.\n" +
            "  --locate   찾은 게임 폴더를 게임 ID, 출처, 폴더 순으로 한 줄씩 씁니다.\n" +
            "  --select   창을 열 때 처음 고를 게임 (anno1404, anno2070, anno2205)\n" +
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
                    case "--help": case "-h": case "/?": a.Help = true; break;
                    default: throw new ArgumentException("알 수 없는 인자: " + args[i]);
                }
            }
            return a;
        }
    }
}
