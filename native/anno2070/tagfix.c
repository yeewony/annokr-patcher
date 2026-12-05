/* Word-node particle fix for Anno 2070 GUI text trees. Node layout (Anno5.exe 3.0.8051):
 * +0x00 vtable, +0x08 type, +0x10 std::wstring (MSVC: 16-byte buffer/pointer, size +0x10, capacity
 * +0x18, inline if capacity < 8), +0x40/+0x48 children (vector of node pointers, element/tag nodes).
 * Memory is read through ReadProcessMemory so a bad pointer is skipped, not a crash. */
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <string.h>
#include "josa.h"
#include "tagfix.h"

volatile long long tagfix_count;

static int rd(const void *p, void *out, size_t n) {
    SIZE_T got = 0;
    return ReadProcessMemory(GetCurrentProcess(), p, out, n, &got) && got == n;
}

/* MSVC std::wstring at s: 16-byte buffer/pointer, size at +0x10, capacity at +0x18 (inline if < 8). */
static wchar_t *wstr_buf(unsigned char *s, size_t *size, size_t *capacity) {
    unsigned long long n, cap;
    if (!rd(s + 0x10, &n, 8) || !rd(s + 0x18, &cap, 8) || n > 4000 || cap < n || cap > (1u << 20)) return NULL;
    if (capacity) *capacity = (size_t)cap;
    wchar_t *buf = (wchar_t *)s;
    if (cap >= 8 && !rd(s, &buf, 8)) return NULL;
    wchar_t probe;
    if (n && !rd(buf + n - 1, &probe, 2)) return NULL;
    *size = (size_t)n;
    return buf;
}

/* remembered originals: node address -> (original word, word we wrote) */
#define ORIG_N 2048
#define WORD_MAX 64
typedef struct { void *node; wchar_t orig[WORD_MAX]; wchar_t mine[WORD_MAX]; } Orig;
static Orig g_orig[ORIG_N];

static Orig *orig_slot(void *node, int create) {
    unsigned long long h = ((unsigned long long)node >> 4) * 0x9E3779B97F4A7C15ULL;
    for (unsigned i = 0; i < 32; i++) {
        Orig *o = &g_orig[(h + i) & (ORIG_N - 1)];
        if (o->node == node) return o;
        if (!o->node) { if (!create) return NULL; o->node = node; return o; }
    }
    if (!create) return NULL;
    Orig *o = &g_orig[h & (ORIG_N - 1)];   /* crowded: reuse */
    o->node = node;
    return o;
}

static int is_close(wchar_t c) { return c == L'"' || c == 0x201D || c == 0x2019 || c == L'\'' || c == L')' || c == L']'; }

/* word node: fix a particle at its start using prev (last letter of the text before it) */
static void fix_word(unsigned char *node, wchar_t prev, tagfix_log_t log) {
    size_t n, cap;
    wchar_t *buf = wstr_buf(node + 0x10, &n, &cap);
    if (!buf || n == 0 || n >= WORD_MAX) return;
    wchar_t cur[WORD_MAX];
    memcpy(cur, buf, n * 2); cur[n] = 0;
    Orig *o = orig_slot(node, 0);
    const wchar_t *src = (o && wcscmp(o->mine, cur) == 0) ? o->orig : cur;   /* our earlier fix: redo from the original */
    size_t lead = 0;
    while (src[lead] && is_close(src[lead])) lead++;
    if (src[lead] != L'(' && !(src[lead] && src[lead + 1] == L'(')) {
        if (src != cur) goto restore;
        return;
    }
    wchar_t in[WORD_MAX + 2], out[WORD_MAX + 2];
    in[0] = prev;
    wcscpy_s(in + 1, WORD_MAX + 1, src + lead);
    if (!josa_fix(in, out, WORD_MAX + 2)) {
        if (src != cur) goto restore;
        return;
    }
    wchar_t res[WORD_MAX];
    memcpy(res, src, lead * 2);
    wcscpy_s(res + lead, WORD_MAX - lead, out + 1);
    size_t m = wcslen(res);
    if (m > cap) return;   /* only within the string's own buffer */
    if (src == cur) { o = orig_slot(node, 1); wcscpy_s(o->orig, WORD_MAX, cur); }   /* fresh word (also a stale slot of a freed node) */
    wcscpy_s(o->mine, WORD_MAX, res);
    if (wcscmp(res, cur) != 0) {
        memcpy(buf, res, (m + 1) * 2);
        unsigned long long nm = m;
        memcpy(node + 0x20, &nm, 8);
        InterlockedIncrement64(&tagfix_count);
        if (log) log(src, res);
    }
    return;
restore:   /* the word before changed so that no particle form applies any more: put the original back */
    {
        size_t m = wcslen(o->orig);
        if (m <= cap) { memcpy(buf, o->orig, (m + 1) * 2); unsigned long long nm = m; memcpy(node + 0x20, &nm, 8); }
        o->node = NULL;
    }
}

static void walk(unsigned char *node, unsigned long long word_vt, tagfix_log_t log, wchar_t *prev, int depth, int *count) {
    if (depth > 32 || ++*count > 5000) return;
    unsigned long long vt;
    if (!rd(node, &vt, 8)) return;
    if (vt == word_vt) {
        fix_word(node, *prev, log);
        size_t n;
        wchar_t *buf = wstr_buf(node + 0x10, &n, NULL);
        wchar_t last;
        if (buf && n && rd(buf + n - 1, &last, 2)) {
            /* a closing quote right after the name keeps the name's letter for the particle */
            if (!is_close(last)) *prev = last;
        }
        return;
    }
    unsigned long long b, e;
    if (!rd(node + 0x40, &b, 8) || !rd(node + 0x48, &e, 8) || e < b || (e - b) % 8 || (e - b) / 8 > 4096) return;
    for (unsigned long long p = b; p < e; p += 8) {
        unsigned long long c;
        if (rd((void *)p, &c, 8) && c) walk((unsigned char *)c, word_vt, log, prev, depth + 1, count);
    }
}

void tagfix_walk(unsigned char *root, unsigned long long word_vt, tagfix_log_t log) {
    wchar_t prev = 0;
    int count = 0;
    walk(root, word_vt, log, &prev, 0, &count);
}
