/*
 * annokr2070 — version.dll proxy for the Anno 2070 Korean patch (Steam 3.0.8051, Anno5.exe).
 *
 * 1. Forwards the 17 version.dll exports to the real System32\version.dll.
 * 2. Fixes Korean particle fallback forms ("이(가)", "을(를)", ...) written after names the game
 *    fills in while running ([THIRDPARTY_SENDER_PLAYER], [QUEST_SENDER], [PLAYERNAME], ...).
 *    Every line of text drawn with the game's glyph pages goes through DrawText (exe+8DB1E0:
 *    sums the glyph widths up to '\n' or NUL, then calls the glyph loop at 8DB370). We hand it a
 *    fixed copy of the line, so width/centering and drawing agree (josa.c, shared with 1404).
 *    Signature mismatch (other game build) -> nothing is hooked.
 *
 * Writes annokr2070.log next to the exe.
 */
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <stdio.h>
#include <stdarg.h>
#include <string.h>
#include "MinHook.h"
#include "josa.h"
#include "tagfix.h"

/* ---------------- version.dll forwarding ---------------- */
#define VERSION_EXPORTS(X) \
    X(GetFileVersionInfoA) X(GetFileVersionInfoByHandle) X(GetFileVersionInfoExA) \
    X(GetFileVersionInfoExW) X(GetFileVersionInfoSizeA) X(GetFileVersionInfoSizeExA) \
    X(GetFileVersionInfoSizeExW) X(GetFileVersionInfoSizeW) X(GetFileVersionInfoW) \
    X(VerFindFileA) X(VerFindFileW) X(VerInstallFileA) X(VerInstallFileW) \
    X(VerLanguageNameA) X(VerLanguageNameW) X(VerQueryValueA) X(VerQueryValueW)

#define DECL_PTR(n) void *real_##n;
VERSION_EXPORTS(DECL_PTR)
#define DEF_STUB(n) \
    __attribute__((naked)) void proxy_##n(void) { __asm__ volatile("jmp *real_" #n "(%rip)"); }
VERSION_EXPORTS(DEF_STUB)

static HMODULE g_real_version;

static void load_real_version(void) {
    wchar_t path[MAX_PATH];
    UINT n = GetSystemDirectoryW(path, MAX_PATH);
    wcscpy_s(path + n, MAX_PATH - n, L"\\version.dll");
    g_real_version = LoadLibraryW(path);
#define RESOLVE(n) real_##n = g_real_version ? (void *)GetProcAddress(g_real_version, #n) : NULL;
    VERSION_EXPORTS(RESOLVE)
}

/* ---------------- logging ---------------- */
static FILE *g_log;
static SRWLOCK g_log_lock = SRWLOCK_INIT;

static void logf_(const char *fmt, ...) {
    if (!g_log) return;
    AcquireSRWLockExclusive(&g_log_lock);
    va_list ap; va_start(ap, fmt);
    vfprintf(g_log, fmt, ap);
    va_end(ap);
    fflush(g_log);
    ReleaseSRWLockExclusive(&g_log_lock);
}

/* Log each distinct line once (the same line is redrawn every frame): lock-free set of FNV-1a hashes. */
#define SEEN 4096
#define LOG_MAX 400
static volatile LONG64 g_seen[SEEN];
static volatile LONG g_logged;

static int first_time(const wchar_t *s, char tag) {
    unsigned long long h = 1469598103934665603ULL ^ (unsigned char)tag;
    for (; *s; s++) { h ^= (unsigned short)*s; h *= 1099511628211ULL; }
    if (h == 0) h = 1;
    for (unsigned i = 0; i < 16; i++) {
        volatile LONG64 *slot = &g_seen[(h + i) & (SEEN - 1)];
        LONG64 prev = InterlockedCompareExchange64(slot, (LONG64)h, 0);
        if (prev == 0) return 1;
        if (prev == (LONG64)h) return 0;
    }
    return 0;
}

static void log_line(const char *tag, const wchar_t *before, const wchar_t *after) {
    if (g_logged >= LOG_MAX || !first_time(before, tag[0])) return;
    if (InterlockedIncrement(&g_logged) > LOG_MAX) return;
    char a[800], b[800];
    WideCharToMultiByte(CP_UTF8, 0, before, -1, a, sizeof a, NULL, NULL); a[sizeof a - 1] = 0;
    if (after) {
        WideCharToMultiByte(CP_UTF8, 0, after, -1, b, sizeof b, NULL, NULL); b[sizeof b - 1] = 0;
        logf_("%s: %s  =>  %s\n", tag, a, b);
    } else {
        logf_("%s: %s\n", tag, a);
    }
}

/* ---------------- DrawText hook ----------------
 * DrawText(font, const wchar_t *text, float *x, float *y, a5, float a6, float a7, a8): args 1-4 are
 * pointers, 5-8 live in stack slots, so passing them through as 64-bit integers keeps float bits. */
#define DRAWTEXT_RVA 0x8DB1E0
static const unsigned char DRAWTEXT_SIG[21] = {0x48,0x89,0x6C,0x24,0x18,0x48,0x89,0x74,0x24,0x20,0x57,
                                               0x48,0x83,0xEC,0x50,0x8B,0x81,0x10,0x01,0x00,0x00};
#define JOSA_BUF 2048
typedef unsigned long long (*DrawText_t)(void *, const wchar_t *, void *, void *,
                                         unsigned long long, unsigned long long,
                                         unsigned long long, unsigned long long);
static DrawText_t o_DrawText;
static volatile LONG64 g_fixed;
static volatile LONG g_sampled;

static unsigned long long h_DrawText(void *font, const wchar_t *text, void *x, void *y,
                                     unsigned long long a5, unsigned long long a6,
                                     unsigned long long a7, unsigned long long a8) {
    wchar_t buf[JOSA_BUF];
    if (text) {
        if (g_sampled < 60 && InterlockedIncrement(&g_sampled) <= 60) log_line("sample", text, NULL);
        if (josa_fix(text, buf, JOSA_BUF)) {
            InterlockedIncrement64(&g_fixed);
            log_line("fix", text, buf);
            text = buf;
        } else if (josa_maybe(text)) {
            log_line("left", text, NULL);   /* a form josa_fix could not decide (Latin, tag, start of line) */
        }
    }
    return o_DrawText(font, text, x, y, a5, a6, a7, a8);
}


/* ---------------- tag particle fix ----------------
 * GUI text is a node tree: element nodes (type 1, children = vector of node pointers at +0x40/+0x48),
 * word nodes (type 3, one word + its trailing space as std::wstring at +0x10) and tag nodes
 * (type 4, e.g. [GUIDNAME n]; ResolveTags puts the value's words in as children). So "[NAME]이(가)"
 * becomes  tag(NAME words) , word "이(가) ". After the outermost ResolveTags(ctx, node, p) at
 * exe+BFDBD0 returns, walk the word nodes in text order and fix a particle at the start of a word
 * from the last letter of the word before it (shrinking the std::wstring in place). The original
 * word is remembered per node, so a tree filled again with another name is fixed again. */
#define RESOLVE_RVA 0xBFDBD0
#define WORD_VT_RVA 0x17093B8
static const unsigned char RESOLVE_SIG[16] = {0x48,0x89,0x5C,0x24,0x10,0x55,0x56,0x57,
                                              0x41,0x54,0x41,0x55,0x41,0x56,0x41,0x57};
typedef unsigned char (*Resolve_t)(void *, void *, void *);
static Resolve_t o_Resolve;
static _Thread_local int t_depth;
static unsigned long long g_word_vt;
static SRWLOCK g_tree_lock = SRWLOCK_INIT;

static void tag_log(const wchar_t *before, const wchar_t *after) { log_line("tag", before, after); }

static unsigned char h_Resolve(void *ctx, void *node, void *p) {
    t_depth++;
    unsigned char r = o_Resolve(ctx, node, p);
    if (--t_depth == 0 && node) {
        AcquireSRWLockExclusive(&g_tree_lock);
        tagfix_walk((unsigned char *)node, g_word_vt, tag_log);
        ReleaseSRWLockExclusive(&g_tree_lock);
    }
    return r;
}

static void install_tag_fix(void) {
    unsigned char *base = (unsigned char *)GetModuleHandleW(NULL);
    unsigned char *fn = base + RESOLVE_RVA;
    if (memcmp(fn, RESOLVE_SIG, sizeof RESOLVE_SIG) != 0) {
        logf_("ResolveTags: signature mismatch, tag particles not fixed\n"); return;
    }
    g_word_vt = (unsigned long long)(base + WORD_VT_RVA);
    MH_STATUS s = MH_CreateHook(fn, (LPVOID)h_Resolve, (LPVOID *)&o_Resolve);
    if (s == MH_OK) s = MH_EnableHook(fn);
    logf_("ResolveTags hook at exe+%X: %d\n", RESOLVE_RVA, s);
}

static void install_hooks(void) {
    unsigned char *fn = (unsigned char *)GetModuleHandleW(NULL) + DRAWTEXT_RVA;
    MEMORY_BASIC_INFORMATION mbi;
    if (!VirtualQuery(fn, &mbi, sizeof mbi) || !(mbi.Protect & (PAGE_EXECUTE_READ | PAGE_EXECUTE_READWRITE | PAGE_EXECUTE))) {
        logf_("DrawText: target not executable, particles not fixed\n"); return;
    }
    if (memcmp(fn, DRAWTEXT_SIG, sizeof DRAWTEXT_SIG) != 0) {
        logf_("DrawText: signature mismatch (different game build?), particles not fixed\n"); return;
    }
    MH_STATUS s = MH_Initialize();
    if (s == MH_OK) s = MH_CreateHook(fn, (LPVOID)h_DrawText, (LPVOID *)&o_DrawText);
    if (s == MH_OK) s = MH_EnableHook(fn);
    logf_("DrawText hook at exe+%X: %d\n", DRAWTEXT_RVA, s);
    if (s == MH_OK) install_tag_fix();
}

BOOL WINAPI DllMain(HINSTANCE inst, DWORD reason, LPVOID reserved) {
    (void)reserved;
    if (reason == DLL_PROCESS_ATTACH) {
        DisableThreadLibraryCalls(inst);
        load_real_version();
        wchar_t lp[MAX_PATH];
        GetModuleFileNameW(NULL, lp, MAX_PATH);
        wchar_t *slash = wcsrchr(lp, L'\\');
        if (slash) wcscpy_s(slash + 1, MAX_PATH - (slash + 1 - lp), L"annokr2070.log");
        g_log = _wfopen(lp, L"w");
        logf_("annokr2070 loaded; real version.dll=%p\n", (void *)g_real_version);
        install_hooks();
    } else if (reason == DLL_PROCESS_DETACH) {
        logf_("exit: particles fixed in %lld drawn lines\n", g_fixed);
        if (g_log) fclose(g_log);
    }
    return TRUE;
}
