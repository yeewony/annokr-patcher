/*
 * annokr_hook — version.dll proxy for the Anno 1404 History Edition Korean patch.
 *
 * 1. Forwards the 17 version.dll exports to the real System32\version.dll.
 * 2. Registers <game dir>\korean_fonts\*.ttf|otf for this process only
 *    (FR_PRIVATE), so the GameFont stays resolvable by name for the whole session.
 *    (The engine registers its embedded GameFont only briefly at startup; glyphs
 *    created later otherwise fall back to Arial + font linking -> wide Hangul.)
 * 3. Caches HFONTs: the engine calls CreateFontIndirectW once per new glyph with
 *    the same LOGFONT and deletes it afterwards. Identical LOGFONTs get the same
 *    HFONT back, and DeleteObject on a cached HFONT is ignored.
 *
 * Writes annokr_hook_<exe name>.log next to the exe (startup info + cache stats at exit).
 */
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <stdio.h>
#include <stdarg.h>
#include <stddef.h>
#include <string.h>
#include "MinHook.h"
#include "josa.h"

/* ---------------- version.dll forwarding ---------------- */
#define VERSION_EXPORTS(X) \
    X(GetFileVersionInfoA) X(GetFileVersionInfoByHandle) X(GetFileVersionInfoExA) \
    X(GetFileVersionInfoExW) X(GetFileVersionInfoSizeA) X(GetFileVersionInfoSizeExA) \
    X(GetFileVersionInfoSizeExW) X(GetFileVersionInfoSizeW) X(GetFileVersionInfoW) \
    X(VerFindFileA) X(VerFindFileW) X(VerInstallFileA) X(VerInstallFileW) \
    X(VerLanguageNameA) X(VerLanguageNameW) X(VerQueryValueA) X(VerQueryValueW)

#define DECL_PTR(n) void *real_##n;
VERSION_EXPORTS(DECL_PTR)

/* Each proxy export is a bare tail-jump through the resolved pointer, so every
   argument register and the stack are passed through untouched. */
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
static wchar_t g_dir[MAX_PATH];
static FILE *g_log;

static void logf_(const char *fmt, ...) {
    if (!g_log) return;
    va_list ap; va_start(ap, fmt);
    vfprintf(g_log, fmt, ap);
    va_end(ap);
    fflush(g_log);
}

/* ---------------- font cache ---------------- */
typedef struct { LOGFONTW lf; HFONT h; } CacheEntry;
#define CACHE_MAX 512
static CacheEntry g_cache[CACHE_MAX];
static volatile LONG g_count;
static SRWLOCK g_lock = SRWLOCK_INIT;
static volatile LONG64 g_hits, g_miss, g_del_skipped;

typedef HFONT (WINAPI *CreateFontIndirectW_t)(const LOGFONTW *);
typedef BOOL (WINAPI *DeleteObject_t)(HGDIOBJ);
static CreateFontIndirectW_t o_CreateFontIndirectW;
static DeleteObject_t o_DeleteObject;

/* Compare only the meaningful part of the face name (garbage after the NUL is common). */
static int lf_equal(const LOGFONTW *a, const LOGFONTW *b) {
    if (memcmp(a, b, offsetof(LOGFONTW, lfFaceName)) != 0) return 0;
    return wcsncmp(a->lfFaceName, b->lfFaceName, LF_FACESIZE) == 0;
}

/* ---------------- glyph page prewarm ----------------
 * Engine (Anno1404Addon.exe v4.00.4253) EnsureGlyphPage at RVA 0xAF3940:
 *   int f(FontObj *this, uint16 cp, int *lastPage)   — page = cp >> 8; if the page is
 *   not in this font's page map it rasterises all 256 glyphs of that page at once
 *   (RenderGlyphPage, RVA 0xAF2F70). Hangul spans 44 pages, so every first use of a
 *   page in every style hitches. We render the pages the translation uses the first
 *   time each font object asks for any glyph (on the engine's own render thread). */
#define PAGE_FN_RVA 0xAF3940
static const unsigned char PAGE_FN_SIG[15] = {0x40,0x57,0x48,0x83,0xEC,0x50,0x48,0xC7,0x44,0x24,0x48,0xFE,0xFF,0xFF,0xFF};
static const unsigned short PREWARM_PAGES[] = {
    0x20, 0x31, 0x56, 0x5B, 0x6C, 0x84,
    0xAC,0xAD,0xAE,0xAF,0xB0,0xB1,0xB2,0xB3,0xB4,0xB5,0xB6,0xB7,0xB8,0xB9,0xBA,0xBB,
    0xBC,0xBD,0xBE,0xBF,0xC0,0xC1,0xC2,0xC3,0xC4,0xC5,0xC6,0xC7,0xC8,0xC9,0xCA,0xCB,
    0xCC,0xCD,0xCE,0xCF,0xD0,0xD1,0xD2,0xD3,0xD4,0xD5,0xD6,0xD7 };
typedef unsigned long long (*PageFn_t)(void *, unsigned long long, int *, void *);
static PageFn_t o_PageFn;
#define SEEN_MAX 128
static void *g_seen[SEEN_MAX];
static volatile LONG g_nseen;
static SRWLOCK g_seen_lock = SRWLOCK_INIT;
static volatile LONG g_page_hook_state;  /* 0 = not tried, 1 = trying/done */

/* The engine keeps its per-style font objects in one array (observed stride 0x168 in
 * build 4.00.4253). Each object starts with a LOGFONTW and holds its HDC at +0xD0. */
#define FONTOBJ_STRIDE 0x168
#define FONTOBJ_HDC    0xD0
static ULONGLONG g_t_load;

static int readable(const void *p, size_t n) {
    MEMORY_BASIC_INFORMATION mbi;
    if (!VirtualQuery(p, &mbi, sizeof mbi) || mbi.State != MEM_COMMIT) return 0;
    if (mbi.Protect & (PAGE_NOACCESS | PAGE_GUARD)) return 0;
    return (const char *)p + n <= (const char *)mbi.BaseAddress + mbi.RegionSize;
}

/* Strict plausibility check before touching a neighbour slot. */
static int looks_like_fontobj(const unsigned char *p) {
    if (!readable(p, FONTOBJ_STRIDE)) return 0;
    const LOGFONTW *lf = (const LOGFONTW *)p;
    LONG h = lf->lfHeight < 0 ? -lf->lfHeight : lf->lfHeight;
    if (h < 5 || h > 200 || lf->lfWeight < 0 || lf->lfWeight > 1000 || lf->lfWidth < 0 || lf->lfWidth > 200) return 0;
    int i = 0;
    for (; i < LF_FACESIZE && lf->lfFaceName[i]; i++) {
        wchar_t c = lf->lfFaceName[i];
        if (c < 0x20 || c > 0x7E) return 0;
    }
    return i > 0 && i < LF_FACESIZE;
}

/* Returns 1 if this object was prewarmed now. Objects whose HDC is not created yet
 * are left alone (the engine's page function would just fail) and retried later. */
static int prewarm_obj(unsigned char *obj, void *r9) {
    if (*(void **)(obj + FONTOBJ_HDC) == NULL) return 0;
    int fresh = 1;
    AcquireSRWLockExclusive(&g_seen_lock);
    for (LONG i = 0; i < g_nseen; i++) if (g_seen[i] == obj) { fresh = 0; break; }
    if (fresh && g_nseen < SEEN_MAX) g_seen[g_nseen++] = obj; else fresh = 0;
    ReleaseSRWLockExclusive(&g_seen_lock);
    if (!fresh) return 0;
    LARGE_INTEGER f, t0, t1; QueryPerformanceFrequency(&f); QueryPerformanceCounter(&t0);
    for (size_t i = 0; i < sizeof PREWARM_PAGES / sizeof *PREWARM_PAGES; i++) {
        int dummy = 0xFFFF;  /* never equals a real page -> no early skip */
        o_PageFn(obj, (unsigned long long)PREWARM_PAGES[i] << 8, &dummy, r9);
    }
    QueryPerformanceCounter(&t1);
    const LOGFONTW *lf = (const LOGFONTW *)obj;
    logf_("[t+%6.1fs] prewarm font obj %p (%ls h=%ld w=%ld): %u pages in %.1f ms\n",
          (GetTickCount64() - g_t_load) / 1000.0, obj, lf->lfFaceName, lf->lfHeight, lf->lfWeight,
          (unsigned)(sizeof PREWARM_PAGES / sizeof *PREWARM_PAGES),
          (t1.QuadPart - t0.QuadPart) * 1000.0 / f.QuadPart);
    return 1;
}

/* Staged prewarm.
 * The style array holds the 21 <Font> entries of localisation.xml in REVERSE order
 * (highest address = xml index 0, ConsoleFont). Verified in build 4.00.4253 by matching
 * heights (RelativeFontSize * screenH / 1024). Stages by xml index:
 *   A (first glyph anywhere, i.e. main menu): main-menu styles + Default family + Tooltip
 *   B (first glyph of LoadingBarText, i.e. the game-loading screen): in-game styles
 *   L (lazy: only when that style itself is first used): console, H1/H2, credits */
#define NSTYLES 21
enum { ST_A, ST_B, ST_L };
static const unsigned char STYLE_STAGE[NSTYLES] = {
    ST_L, /* 0 ConsoleFont */          ST_B, /* 1 IngameMessages */     ST_B, /* 2 Headlines */
    ST_A, /* 3 Tooltip */              ST_B, /* 4 LoadingBarText */     ST_B, /* 5 Timer */
    ST_A, /* 6 Mainmenu Header */      ST_A, /* 7 Mainmenu Subheader */ ST_A, /* 8 ... Subheader Start */
    ST_A, /* 9 Mainmenu text */        ST_A, /* 10 ... text black */    ST_A, /* 11 Default Shadow */
    ST_A, /* 12 Hyperlink */           ST_A, /* 13 Default Bold */      ST_A, /* 14 Default */
    ST_L, /* 15 H1 */                  ST_L, /* 16 H2 */                ST_L, /* 17 CreditsTask */
    ST_L, /* 18 CreditsLogo */         ST_L, /* 19 CreditsHeader */     ST_L, /* 20 Credits */ };
#define IDX_LOADINGBAR 4
#define IDX_DEFAULT 14
#define IDX_H1 15
static unsigned char *g_style[NSTYLES];       /* xml index -> object, once mapped */
static volatile LONG g_map_state;             /* 0 = not tried, 1 = mapped, 2 = unmappable */
static volatile LONG g_stage_b_done;

static LONG lf_h(const unsigned char *p) { LONG h = ((const LOGFONTW *)p)->lfHeight; return h < 0 ? -h : h; }

/* Find the contiguous array around `me`; map it if it looks exactly like the 21 styles. */
static void map_styles(unsigned char *me) {
    unsigned char *lo = me, *hi = me;
    for (int n = 0; n < 64 && looks_like_fontobj(lo - FONTOBJ_STRIDE); n++) lo -= FONTOBJ_STRIDE;
    for (int n = 0; n < 64 && looks_like_fontobj(hi + FONTOBJ_STRIDE); n++) hi += FONTOBJ_STRIDE;
    long count = (long)((hi - lo) / FONTOBJ_STRIDE) + 1;
    /* The array also carries engine-default entries after the xml styles (observed: one
       "MS Sanserif" object at the lowest address), so take the top NSTYLES slots. */
    if (count >= NSTYLES && count <= NSTYLES + 4) {
        for (int i = 0; i < NSTYLES; i++) g_style[i] = hi - (size_t)i * FONTOBJ_STRIDE;
        if (lf_h(g_style[IDX_H1]) >= 2 * lf_h(g_style[IDX_DEFAULT])) {
            g_map_state = 1;
            logf_("style map OK: 21 styles, H1 h=%ld Default h=%ld LoadingBar h=%ld\n",
                  lf_h(g_style[IDX_H1]), lf_h(g_style[IDX_DEFAULT]), lf_h(g_style[IDX_LOADINGBAR]));
            return;
        }
    }
    g_map_state = 2;
    logf_("style map FAILED (array of %ld objects) -> prewarm all siblings at once\n", count);
}

static void prewarm_stage(int stage, void *r9) {
    for (int i = 0; i < NSTYLES; i++) if (STYLE_STAGE[i] == stage) prewarm_obj(g_style[i], r9);
}

static unsigned long long h_PageFn(void *self, unsigned long long cp, int *last, void *r9) {
    unsigned char *me = (unsigned char *)self;
    if (g_map_state == 0) {
        map_styles(me);
        if (g_map_state == 1) { logf_("stage A (menu)\n"); prewarm_stage(ST_A, r9); }
    }
    if (g_map_state == 1) {
        if (me == g_style[IDX_LOADINGBAR] && !InterlockedExchange(&g_stage_b_done, 1)) {
            logf_("stage B (game loading)\n");
            prewarm_stage(ST_B, r9);
        }
        prewarm_obj(me, r9);   /* lazy styles, or an object that had no HDC earlier */
    } else if (prewarm_obj(me, r9)) {
        /* Fallback (unexpected layout): warm every same-face sibling in one go. */
        const wchar_t *face = ((const LOGFONTW *)me)->lfFaceName;
        int n = 0;
        for (unsigned char *p = me - FONTOBJ_STRIDE; n < 64 && looks_like_fontobj(p); p -= FONTOBJ_STRIDE, n++)
            if (!wcsncmp(((const LOGFONTW *)p)->lfFaceName, face, LF_FACESIZE)) prewarm_obj(p, r9);
        for (unsigned char *p = me + FONTOBJ_STRIDE; n < 128 && looks_like_fontobj(p); p += FONTOBJ_STRIDE, n++)
            if (!wcsncmp(((const LOGFONTW *)p)->lfFaceName, face, LF_FACESIZE)) prewarm_obj(p, r9);
    }
    return o_PageFn(self, cp, last, r9);
}

/* Called lazily (first CreateFontIndirectW), when the exe's code is surely unpacked. */
static void try_install_page_hook(void) {
    if (InterlockedCompareExchange(&g_page_hook_state, 1, 0) != 0) return;
    unsigned char *base = (unsigned char *)GetModuleHandleW(NULL);
    unsigned char *fn = base + PAGE_FN_RVA;
    MEMORY_BASIC_INFORMATION mbi;
    if (!VirtualQuery(fn, &mbi, sizeof mbi) || !(mbi.Protect & (PAGE_EXECUTE_READ | PAGE_EXECUTE_READWRITE | PAGE_EXECUTE))) {
        logf_("page hook: target not executable, skipped\n"); return;
    }
    if (memcmp(fn, PAGE_FN_SIG, sizeof PAGE_FN_SIG) != 0) {
        logf_("page hook: signature mismatch (different game build?), prewarm disabled\n"); return;
    }
    MH_STATUS s = MH_CreateHook(fn, (LPVOID)h_PageFn, (LPVOID *)&o_PageFn);
    if (s == MH_OK) s = MH_EnableHook(fn);
    logf_("page hook at exe+%X: %d\n", PAGE_FN_RVA, s);
}

/* ---- Korean particles ("이(가)" -> "가") -------------------------------------------
 * Names reach the text through runtime tags ([QUEST_SENDER] ...), so translations carry
 * fallback forms like "이(가)". Every line of text the engine draws with its glyph pages
 * goes through DrawLine (exe+AF2750: measures the line, then calls the glyph loop at
 * AF28C0, the only caller of EnsureGlyphPage). We hand it a fixed copy of the line, so
 * width/centering and drawing agree. GetTextExtentPoint32W gets the same treatment in
 * case layout measures through GDI. Build 4.00.4253; signature mismatch -> off.
 * DrawLine(font, const wchar_t *text, float *x, float *y, a5, a6, float a7, float a8):
 * args 1-4 are pointers, 5-8 live in stack slots, so passing them through as 64-bit
 * integers keeps float bits intact. */
#define DRAWLINE_RVA 0xAF2750
static const unsigned char DRAWLINE_SIG[23] = {0x48,0x89,0x5C,0x24,0x10,0x48,0x89,0x74,0x24,0x18,0x57,
                                               0x48,0x83,0xEC,0x50,0x66,0x0F,0x6E,0xA1,0xD8,0x00,0x00,0x00};
#define JOSA_BUF 1024
typedef unsigned long long (*DrawLine_t)(void *, const wchar_t *, void *, void *,
                                         unsigned long long, unsigned long long,
                                         unsigned long long, unsigned long long);
static DrawLine_t o_DrawLine;
typedef BOOL (WINAPI *GetTextExtentPoint32W_t)(HDC, LPCWSTR, int, LPSIZE);
static GetTextExtentPoint32W_t o_GetTextExtentPoint32W;
static volatile LONG g_josa_hook_state, g_josa_logged;
static volatile LONG64 g_josa_fixed;

/* Log each distinct fix once (the same line is redrawn every frame). Lock-free set of
   FNV-1a hashes; when it fills up or JOSA_LOG_MAX lines are written, logging just stops. */
#define JOSA_SEEN 1024
#define JOSA_LOG_MAX 300
static volatile LONG64 g_josa_seen[JOSA_SEEN];

static int josa_first_time(const wchar_t *s, char tag) {
    unsigned long long h = 1469598103934665603ULL ^ (unsigned char)tag;
    for (; *s; s++) { h ^= (unsigned short)*s; h *= 1099511628211ULL; }
    if (h == 0) h = 1;
    for (unsigned i = 0; i < 16; i++) {
        volatile LONG64 *slot = &g_josa_seen[(h + i) & (JOSA_SEEN - 1)];
        LONG64 prev = InterlockedCompareExchange64(slot, (LONG64)h, 0);
        if (prev == 0) return 1;              /* newly inserted */
        if (prev == (LONG64)h) return 0;      /* seen before */
    }
    return 0;                                 /* table crowded: stay quiet */
}

static void josa_log(const char *tag, const wchar_t *before, const wchar_t *after) {
    if (g_josa_logged >= JOSA_LOG_MAX || !josa_first_time(before, tag[0])) return;
    if (InterlockedIncrement(&g_josa_logged) > JOSA_LOG_MAX) return;
    char a[600], b[600];
    WideCharToMultiByte(CP_UTF8, 0, before, -1, a, sizeof a, NULL, NULL); a[sizeof a - 1] = 0;
    WideCharToMultiByte(CP_UTF8, 0, after, -1, b, sizeof b, NULL, NULL); b[sizeof b - 1] = 0;
    logf_("josa[%s]: %s  =>  %s\n", tag, a, b);
}

static unsigned long long h_DrawLine(void *font, const wchar_t *text, void *x, void *y,
                                     unsigned long long a5, unsigned long long a6,
                                     unsigned long long a7, unsigned long long a8) {
    wchar_t buf[JOSA_BUF];
    static volatile LONG sampled;
    if (text && sampled < 8 && InterlockedIncrement(&sampled) <= 8) {   /* proves the hook sees real lines */
        char a[400];
        WideCharToMultiByte(CP_UTF8, 0, text, -1, a, sizeof a, NULL, NULL); a[sizeof a - 1] = 0;
        logf_("drawline sample: %s\n", a);
    }
    if (text && josa_fix(text, buf, JOSA_BUF)) {
        InterlockedIncrement64(&g_josa_fixed);
        josa_log("draw", text, buf);
        text = buf;
    }
    return o_DrawLine(font, text, x, y, a5, a6, a7, a8);
}

static BOOL WINAPI h_GetTextExtentPoint32W(HDC dc, LPCWSTR s, int c, LPSIZE sz) {
    wchar_t in[JOSA_BUF], out[JOSA_BUF];
    static volatile LONG sampled;
    if (s && c > 1 && c < JOSA_BUF && sampled < 8 && InterlockedIncrement(&sampled) <= 8) {   /* does layout measure through GDI? */
        char a[400];
        int n = WideCharToMultiByte(CP_UTF8, 0, s, c, a, sizeof a - 1, NULL, NULL); a[n > 0 ? n : 0] = 0;
        logf_("gte sample: %s\n", a);
    }
    if (s && c > 0 && c < JOSA_BUF) {
        memcpy(in, s, c * sizeof *s); in[c] = 0;
        if (josa_fix(in, out, JOSA_BUF)) {
            josa_log("gte", in, out);
            return o_GetTextExtentPoint32W(dc, out, (int)wcslen(out), sz);
        }
    }
    return o_GetTextExtentPoint32W(dc, s, c, sz);
}

static void try_install_josa_hook(void) {
    if (InterlockedCompareExchange(&g_josa_hook_state, 1, 0) != 0) return;
    unsigned char *fn = (unsigned char *)GetModuleHandleW(NULL) + DRAWLINE_RVA;
    MEMORY_BASIC_INFORMATION mbi;
    if (!VirtualQuery(fn, &mbi, sizeof mbi) || !(mbi.Protect & (PAGE_EXECUTE_READ | PAGE_EXECUTE_READWRITE | PAGE_EXECUTE))) {
        logf_("josa hook: target not executable, skipped\n"); return;
    }
    if (memcmp(fn, DRAWLINE_SIG, sizeof DRAWLINE_SIG) != 0) {
        logf_("josa hook: signature mismatch (different game build?), particles not fixed\n"); return;
    }
    MH_STATUS s = -100, g = -100;
#ifndef JOSA_NO_DRAWLINE
    s = MH_CreateHook(fn, (LPVOID)h_DrawLine, (LPVOID *)&o_DrawLine);
    if (s == MH_OK) s = MH_EnableHook(fn);
#endif
#ifndef JOSA_NO_GTE
    g = MH_CreateHookApi(L"gdi32", "GetTextExtentPoint32W", (LPVOID)h_GetTextExtentPoint32W, (LPVOID *)&o_GetTextExtentPoint32W);
    if (g == MH_OK) g = MH_EnableHook(MH_ALL_HOOKS);
#endif
    logf_("josa hook at exe+%X: %d, GetTextExtentPoint32W: %d\n", DRAWLINE_RVA, s, g);
}

/* Put (lf -> h) in the cache unless an equal LOGFONT is already there; returns the
 * HFONT callers should use (and frees h if it lost the race). */
static HFONT cache_insert(const LOGFONTW *lf, HFONT h) {
    AcquireSRWLockExclusive(&g_lock);
    for (LONG i = 0; i < g_count; i++)
        if (lf_equal(&g_cache[i].lf, lf)) { HFONT c = g_cache[i].h; ReleaseSRWLockExclusive(&g_lock); o_DeleteObject(h); return c; }
    if (g_count < CACHE_MAX) {
        LOGFONTW *d = &g_cache[g_count].lf;
        memcpy(d, lf, offsetof(LOGFONTW, lfFaceName));
        memset(d->lfFaceName, 0, sizeof d->lfFaceName);
        wcsncpy_s(d->lfFaceName, LF_FACESIZE, lf->lfFaceName, _TRUNCATE);
        g_cache[g_count].h = h;
        g_count++;
    }
    ReleaseSRWLockExclusive(&g_lock);
    return h;
}

/* ---------------- background GDI warm-up ----------------
 * Most of a page's cost is GDI rasterising a size it has never seen (~2 s per new
 * size vs ~0.3 s for an already-seen one). The LOGFONTs the engine used last session
 * are saved to korean_fonts\warm_fonts.bin; at startup a background thread realises
 * them (they also land in our HFONT cache, so the engine gets these very handles)
 * and draws every prewarm page once, while the intro is playing. */
#define WARM_MAX 64
#define WARM_MAX_HEIGHT 35   /* px; > this = display sizes (h37+ at 1440p) */
static void warm_path(wchar_t *out) { swprintf_s(out, MAX_PATH, L"%s\\korean_fonts\\warm_fonts.bin", g_dir); }

/* Only the face the engine's glyph pages actually use is worth warming. A process that
 * never reached a glyph page (e.g. the Anno1404.exe launcher, which loads this DLL too
 * and exits early) must not overwrite the list. */
static void save_warm_list(void) {
    LOGFONTW list[WARM_MAX]; int n = 0;
    if (!g_nseen) return;
    const wchar_t *face = ((const LOGFONTW *)g_seen[0])->lfFaceName;
    AcquireSRWLockShared(&g_lock);
    for (LONG i = 0; i < g_count && n < WARM_MAX; i++)
        if (!wcsncmp(g_cache[i].lf.lfFaceName, face, LF_FACESIZE)) list[n++] = g_cache[i].lf;
    ReleaseSRWLockShared(&g_lock);
    if (!n) return;
    wchar_t p[MAX_PATH]; warm_path(p);
    FILE *f = _wfopen(p, L"wb");
    if (f) { fwrite(list, sizeof list[0], n, f); fclose(f); }
    logf_("saved %d LOGFONTs for next start\n", n);
}

static DWORD WINAPI warm_thread(LPVOID arg) {
    (void)arg;
    wchar_t p[MAX_PATH]; warm_path(p);
    FILE *f = _wfopen(p, L"rb");
    if (!f) { logf_("warm: no warm_fonts.bin yet (first run)\n"); return 0; }
    LOGFONTW list[WARM_MAX];
    int n = (int)fread(list, sizeof list[0], WARM_MAX, f);
    fclose(f);
    HDC dc = CreateCompatibleDC(NULL);
    BITMAPINFO bi = {0};
    bi.bmiHeader.biSize = sizeof bi.bmiHeader; bi.bmiHeader.biWidth = 2048; bi.bmiHeader.biHeight = -160;
    bi.bmiHeader.biPlanes = 1; bi.bmiHeader.biBitCount = 32;
    void *bits; HBITMAP bmp = CreateDIBSection(dc, &bi, DIB_RGB_COLORS, &bits, NULL, 0);
    SelectObject(dc, bmp);
    ULONGLONG t_all = GetTickCount64();
    for (int k = 0; k < n; k++) {
        /* Big display sizes (H1/H2/credits) are lazy in the staged prewarm and their cost
           is engine-side anyway; skipping them halves the warm-up time. */
        LONG hh = list[k].lfHeight < 0 ? -list[k].lfHeight : list[k].lfHeight;
        if (hh > WARM_MAX_HEIGHT) continue;
        ULONGLONG t0 = GetTickCount64();
        HFONT h = cache_insert(&list[k], o_CreateFontIndirectW(&list[k]));
        SelectObject(dc, h);
        for (size_t i = 0; i < sizeof PREWARM_PAGES / sizeof *PREWARM_PAGES; i++) {
            wchar_t buf[16];
            for (int c = 0; c < 256; c += 16) {   /* 16 glyphs per call: stays inside the DIB even at h=80 */
                for (int j = 0; j < 16; j++) buf[j] = (wchar_t)((PREWARM_PAGES[i] << 8) | (c + j));
                ExtTextOutW(dc, 0, 0, 0, NULL, buf, 16, NULL);
            }
        }
        wchar_t real[LF_FACESIZE] = L"?"; GetTextFaceW(dc, LF_FACESIZE, real);   /* what GDI actually realised */
        logf_("[t+%6.1fs] warm %ls h=%ld w=%ld -> %ls%s: %llu ms\n", (GetTickCount64() - g_t_load) / 1000.0,
              list[k].lfFaceName, list[k].lfHeight, list[k].lfWeight, real,
              wcsncmp(real, list[k].lfFaceName, LF_FACESIZE) ? " (FALLBACK!)" : "", GetTickCount64() - t0);
    }
    DeleteDC(dc); DeleteObject(bmp);
    logf_("[t+%6.1fs] warm done: %d fonts in %llu ms\n", (GetTickCount64() - g_t_load) / 1000.0, n, GetTickCount64() - t_all);
    return 0;
}

static HFONT WINAPI h_CreateFontIndirectW(const LOGFONTW *lf) {
    try_install_page_hook();
    try_install_josa_hook();
    if (!lf) return o_CreateFontIndirectW(lf);
    AcquireSRWLockShared(&g_lock);
    LONG n = g_count;
    for (LONG i = 0; i < n; i++) {
        if (lf_equal(&g_cache[i].lf, lf)) {
            HFONT h = g_cache[i].h;
            ReleaseSRWLockShared(&g_lock);
            InterlockedIncrement64(&g_hits);
            return h;
        }
    }
    ReleaseSRWLockShared(&g_lock);

    HFONT h = o_CreateFontIndirectW(lf);
    InterlockedIncrement64(&g_miss);
    if (!h) return h;
    return cache_insert(lf, h);   /* another thread (warm-up) may have added it meanwhile */
}

static BOOL WINAPI h_DeleteObject(HGDIOBJ obj) {
    if (obj && GetObjectType(obj) == OBJ_FONT) {
        AcquireSRWLockShared(&g_lock);
        LONG n = g_count;
        for (LONG i = 0; i < n; i++)
            if (g_cache[i].h == (HFONT)obj) { ReleaseSRWLockShared(&g_lock); InterlockedIncrement64(&g_del_skipped); return TRUE; }
        ReleaseSRWLockShared(&g_lock);
    }
    return o_DeleteObject(obj);
}

/* ---------------- font registration ---------------- */
static void register_fonts(void) {
    const wchar_t *pats[] = { L"\\korean_fonts\\*.ttf", L"\\korean_fonts\\*.otf" };
    for (int p = 0; p < 2; p++) {
        wchar_t pat[MAX_PATH]; swprintf_s(pat, MAX_PATH, L"%s%s", g_dir, pats[p]);
        WIN32_FIND_DATAW fd; HANDLE f = FindFirstFileW(pat, &fd);
        if (f == INVALID_HANDLE_VALUE) continue;
        do {
            wchar_t full[MAX_PATH]; swprintf_s(full, MAX_PATH, L"%s\\korean_fonts\\%s", g_dir, fd.cFileName);
            int n = AddFontResourceExW(full, FR_PRIVATE, NULL);
            logf_("font %ls -> %d face(s)\n", fd.cFileName, n);
        } while (FindNextFileW(f, &fd));
        FindClose(f);
    }
}

static void install_hooks(void) {
    MH_STATUS s = MH_Initialize();
    if (s != MH_OK) { logf_("MH_Initialize failed %d\n", s); return; }
    s = MH_CreateHookApi(L"gdi32", "CreateFontIndirectW", (LPVOID)h_CreateFontIndirectW, (LPVOID *)&o_CreateFontIndirectW);
    logf_("hook CreateFontIndirectW: %d\n", s);
    s = MH_CreateHookApi(L"gdi32", "DeleteObject", (LPVOID)h_DeleteObject, (LPVOID *)&o_DeleteObject);
    logf_("hook DeleteObject: %d\n", s);
    s = MH_EnableHook(MH_ALL_HOOKS);
    logf_("enable: %d\n", s);
}

BOOL WINAPI DllMain(HINSTANCE inst, DWORD reason, LPVOID reserved) {
    if (reason == DLL_PROCESS_ATTACH) {
        DisableThreadLibraryCalls(inst);
        g_t_load = GetTickCount64();
        load_real_version();
        GetModuleFileNameW(NULL, g_dir, MAX_PATH);
        wchar_t *slash = wcsrchr(g_dir, L'\\'); if (slash) *slash = 0;
        wchar_t exe[MAX_PATH]; GetModuleFileNameW(NULL, exe, MAX_PATH);
        wchar_t *base = wcsrchr(exe, L'\\'); base = base ? base + 1 : exe;
        wchar_t *dot = wcsrchr(base, L'.'); if (dot) *dot = 0;
        wchar_t lp[MAX_PATH]; swprintf_s(lp, MAX_PATH, L"%s\\annokr_hook_%s.log", g_dir, base);
        g_log = _wfopen(lp, L"w");
        logf_("annokr_hook loaded; real version.dll=%p\n", (void *)g_real_version);
        register_fonts();
        install_hooks();
        HANDLE th = CreateThread(NULL, 0, warm_thread, NULL, 0, NULL);  /* runs after loader lock is released */
        if (th) { SetThreadPriority(th, THREAD_PRIORITY_BELOW_NORMAL); CloseHandle(th); }
    } else if (reason == DLL_PROCESS_DETACH) {
        save_warm_list();
        logf_("exit: font cache entries=%ld hits=%lld creates=%lld deletes_skipped=%lld josa_fixed=%lld\n",
              g_count, g_hits, g_miss, g_del_skipped, g_josa_fixed);
        if (g_log) fclose(g_log);
    }
    return TRUE;
}
