#include "josa.h"

/* final consonant of the sound before the particle: -1 unknown, 0 none, else jongseong index (8 = ㄹ) */
static int final_of(wchar_t c) {
    if (c >= 0xAC00 && c <= 0xD7A3) return (c - 0xAC00) % 28;
    if (c >= L'0' && c <= L'9') {
        /* 영 일 이 삼 사 오 육 칠 팔 구 */
        static const signed char fin[10] = {21, 8, 0, 16, 0, 0, 1, 8, 8, 0};
        return fin[c - L'0'];
    }
    return -1;
}

typedef struct {
    const wchar_t *pat;
    const wchar_t *with_final;     /* after a final consonant */
    const wchar_t *no_final;       /* after a vowel */
    int rieul_like_vowel;          /* (으)로: ㄹ final takes the vowel form */
} Rule;

static const Rule RULES[] = {
    {L"이(가)", L"이", L"가", 0},
    {L"을(를)", L"을", L"를", 0},
    {L"은(는)", L"은", L"는", 0},
    {L"와(과)", L"과", L"와", 0},
    {L"과(와)", L"과", L"와", 0},
    {L"(이)라", L"이라", L"라", 0},
    {L"(으)로", L"으로", L"로", 1},
};
#define NRULES (sizeof RULES / sizeof *RULES)

int josa_maybe(const wchar_t *s) {
    for (; *s; s++)
        if (*s == L'(' && s[1] && s[2] == L')') return 1;
    return 0;
}

int josa_fix(const wchar_t *in, wchar_t *out, size_t cap) {
    if (!in || !out || cap == 0 || !josa_maybe(in)) return 0;
    size_t o = 0;
    int changed = 0;
    for (size_t i = 0; in[i];) {
        const Rule *hit = 0;
        size_t plen = 0;
        if (i > 0) {
            for (size_t r = 0; r < NRULES; r++) {
                const wchar_t *p = RULES[r].pat;
                size_t k = 0;
                while (p[k] && in[i + k] == p[k]) k++;
                if (!p[k]) { hit = &RULES[r]; plen = k; break; }
            }
        }
        if (hit) {
            int f = final_of(in[i - 1]);
            if (f >= 0) {
                const wchar_t *rep = (f == 0 || (hit->rieul_like_vowel && f == 8)) ? hit->no_final : hit->with_final;
                for (; *rep; rep++) {
                    if (o + 1 >= cap) return 0;
                    out[o++] = *rep;
                }
                i += plen;
                changed = 1;
                continue;
            }
        }
        if (o + 1 >= cap) return 0;
        out[o++] = in[i++];
    }
    out[o] = 0;
    return changed;
}
