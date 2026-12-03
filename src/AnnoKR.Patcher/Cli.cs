using System;

namespace AnnoKR.Patcher
{
    /// <summary>Command line: --dry-run [--game &lt;dir&gt;] [--out &lt;dir&gt;], --help. No arguments = window.</summary>
    public class CliArgs
    {
        public bool DryRun, Help;
        public string Game, Out;

        public bool IsCommandLine => DryRun || Help;

        public const string Usage =
            "AnnoKR-1404 [--dry-run [--game <게임 폴더>] [--out <출력 폴더>]] [--help]\n" +
            "  --dry-run  게임 파일을 바꾸지 않고 패치를 만들어 검증한 뒤 report.txt를 씁니다.\n" +
            "  종료 코드: 0 성공, 1 원본 아님/게임 못 찾음, 2 기타 오류";

        public static CliArgs Parse(string[] args)
        {
            var a = new CliArgs();
            for (int i = 0; i < args.Length; i++)
            {
                string Next()
                {
                    if (i + 1 >= args.Length) throw new ArgumentException(args[i] + " 뒤에 폴더가 필요합니다");
                    return args[++i];
                }
                switch (args[i])
                {
                    case "--dry-run": a.DryRun = true; break;
                    case "--game": a.Game = Next(); break;
                    case "--out": a.Out = Next(); break;
                    case "--help": case "-h": case "/?": a.Help = true; break;
                    default: throw new ArgumentException("알 수 없는 인자: " + args[i]);
                }
            }
            return a;
        }
    }
}
