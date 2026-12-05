using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using AnnoKR.Core.Games;

namespace AnnoKR.Core
{
    /// <summary>Plain-text report of a dry run (what an install would do). Meant to be pasted into a bug report.</summary>
    public static class DryRunReport
    {
        /// <param name="source">Where the folder was found (Candidate.Source), or null.</param>
        public static string Render(string title, string gameRoot, string source, int version, BuildStats s, IDictionary<string, string> sha256,
                                    KnownEdition matched, IEnumerable<string> filesToCopy, IEnumerable<string> traces)
        {
            var sb = new StringBuilder();
            sb.AppendLine(title + " 한글패치 v" + version + " - 시험 실행 보고서");
            sb.AppendLine("게임 폴더: " + gameRoot);
            sb.AppendLine("찾은 곳: " + (string.IsNullOrEmpty(source) ? "알 수 없음" : source));
            sb.AppendLine("시각: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine();
            sb.AppendLine("[원본 파일 SHA256]");
            foreach (var kv in sha256) sb.AppendLine(kv.Key + "  " + kv.Value);
            sb.AppendLine(matched != null ? "판본: " + matched.Name + " (알려진 원본과 일치)" : "판본: 알려진 원본과 다름 (파일 구조가 맞으면 설치 가능)");
            sb.AppendLine();
            var t = traces.ToList();
            sb.AppendLine("[원본 판정]");
            if (t.Count == 0) sb.AppendLine("패치 흔적 없음");
            foreach (var x in t) sb.AppendLine("패치 흔적: " + x);
            sb.AppendLine();
            if (s != null)
            {
                sb.AppendLine("[바뀌는 내용]");
                sb.AppendLine("번역 파일: " + s.LocaFiles);
                sb.AppendLine("번역 적용 키: " + s.KeysApplied);
                sb.AppendLine("원본에 없어 건너뛴 키: " + s.KeysMissingInOriginal);
                if (s.HeLines > 0) sb.AppendLine("경고 화면 문장: " + s.HeLines);
                if (s.Fonts > 0) sb.AppendLine("한글 글꼴을 넣는 게임 글꼴: " + s.Fonts);
                foreach (var w in s.Warnings) sb.AppendLine("주의: " + w);
                sb.AppendLine();
            }
            sb.AppendLine("[복사할 파일]");
            foreach (var f in filesToCopy) sb.AppendLine(f);
            return sb.ToString();
        }
    }
}
