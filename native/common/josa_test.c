/* Tests for josa_fix (Korean particle fallback forms -> the right particle).
 * Build+run: zig cc -target x86_64-windows-gnu -O1 -o out/josa_test.exe josa_test.c josa.c && out/josa_test.exe */
#include <stdio.h>
#include <wchar.h>
#include "josa.h"

static int fails, total;

static void check(const wchar_t *in, const wchar_t *want) {
    wchar_t out[256];
    int changed = josa_fix(in, out, 256);
    const wchar_t *got = changed ? out : in;
    total++;
    if (wcscmp(got, want) != 0) {
        fails++;
        wprintf(L"FAIL: [%ls] -> [%ls], want [%ls]\n", in, got, want);
    }
    if (changed != (wcscmp(in, want) != 0)) {
        fails++;
        wprintf(L"FAIL: changed flag %d for [%ls]\n", changed, in);
    }
}

int main(void) {
    /* 이(가): final consonant -> 이, none -> 가 */
    check(L"벌린 판 데르 마르크이(가) 왔다", L"벌린 판 데르 마르크가 왔다");
    check(L"알 자히르이(가) 왔다", L"알 자히르가 왔다");          /* 르: no final */
    check(L"석탄 매장지이(가) 있습니다", L"석탄 매장지가 있습니다");
    check(L"교회이(가)", L"교회가");
    check(L"농장이(가)", L"농장이");                              /* 장: ㅇ */
    /* 을(를), 은(는), 와(과), 과(와) */
    check(L"석탄 매장지을(를) 차례로", L"석탄 매장지를 차례로");
    check(L"창고을(를)", L"창고를");
    check(L"성당을(를)", L"성당을");
    check(L"황제은(는)", L"황제는");
    check(L"술탄은(는)", L"술탄은");
    check(L"베니스와(과) 거래", L"베니스와 거래");
    check(L"술탄와(과) 거래", L"술탄과 거래");
    check(L"술탄과(와)", L"술탄과");
    check(L"베니스과(와)", L"베니스와");
    /* (이)라, (으)로 incl. ㄹ rule */
    check(L"카림(이)라는", L"카림이라는");
    check(L"마리(이)라는", L"마리라는");
    check(L"성당(으)로", L"성당으로");
    check(L"베니스(으)로", L"베니스로");
    check(L"마을(으)로", L"마을로");                              /* ㄹ -> 로 */
    /* digits read aloud */
    check(L"3이(가)", L"3이");                                   /* 삼 */
    check(L"2이(가)", L"2가");                                   /* 이 */
    check(L"10을(를)", L"10을");                                 /* 십 */
    check(L"7(으)로", L"7로");                                   /* 칠: ㄹ */
    /* several in one string */
    check(L"카림이(가) 마리을(를) 만났다", L"카림이 마리를 만났다");
    /* left alone */
    check(L"Rick이(가)", L"Rick이(가)");                          /* latin: unknown reading */
    check(L"[QUEST_SENDER]이(가)", L"[QUEST_SENDER]이(가)");      /* unexpanded tag */
    check(L"이(가) 맨 앞", L"이(가) 맨 앞");                       /* nothing before */
    check(L"검 (검)", L"검 (검)");                               /* not a particle */
    check(L"그냥 문장", L"그냥 문장");
    check(L"", L"");
    /* output buffer too small: no change */
    {
        wchar_t out[4];
        total++;
        if (josa_fix(L"카림이(가) 왔다", out, 4) != 0) { fails++; wprintf(L"FAIL: small buffer\n"); }
    }
    wprintf(L"%d/%d passed\n", total - fails, total);
    return fails != 0;
}
