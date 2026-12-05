/* Tests for tagfix.c on fake nodes laid out like Anno 2070's GUI text tree. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <wchar.h>
#include "tagfix.h"

#define WORD_VT 0x1111ULL
#define ELEM_VT 0x2222ULL

typedef struct Node {
    unsigned long long vt;       /* +0x00 */
    int type, pad;               /* +0x08 */
    union { wchar_t sso[8]; wchar_t *ptr; } s;   /* +0x10 */
    unsigned long long size;     /* +0x20 */
    unsigned long long cap;      /* +0x28 */
    unsigned char gap[0x10];     /* +0x30 */
    struct Node **b, **e;        /* +0x40, +0x48 */
} Node;

static Node *word(const wchar_t *t) {
    Node *n = calloc(1, sizeof *n);
    n->vt = WORD_VT; n->type = 3;
    size_t len = wcslen(t);
    n->size = len;
    if (len < 8) { n->cap = 7; wcscpy(n->s.sso, t); }
    else { n->cap = len + 8; n->s.ptr = calloc(n->cap + 1, sizeof(wchar_t)); wcscpy(n->s.ptr, t); }
    return n;
}

static Node *elem(int count, ...) {
    Node *n = calloc(1, sizeof *n);
    n->vt = ELEM_VT; n->type = 1;
    n->b = calloc(count ? count : 1, sizeof(Node *));
    __builtin_va_list ap; __builtin_va_start(ap, count);
    for (int i = 0; i < count; i++) n->b[i] = __builtin_va_arg(ap, Node *);
    __builtin_va_end(ap);
    n->e = n->b + count;
    return n;
}

static const wchar_t *text(Node *n) { return n->cap >= 8 ? n->s.ptr : n->s.sso; }

static int fails, total;
static void expect(Node *n, const wchar_t *want, const char *what) {
    total++;
    if (wcscmp(text(n), want) != 0 || n->size != wcslen(want)) {
        fails++;
        printf("FAIL %s: got [%ls] size %llu, want [%ls]\n", what, text(n), n->size, want);
    }
}

static void run(Node *root) { tagfix_walk((unsigned char *)root, WORD_VT, NULL); }

int main(void) {
    /* [name ending in a vowel] + 이(가) */
    Node *w = word(L"이(가) ");
    run(elem(3, elem(2, word(L"토르 "), word(L"스트린드버그")), w, word(L"왔다.")));
    expect(w, L"가 ", "vowel name -> 가");

    /* name ending in a consonant + 을(를), 은(는) */
    w = word(L"을(를) ");
    run(elem(2, elem(1, word(L"섬")), w));
    expect(w, L"을 ", "consonant name -> 을");
    w = word(L"은(는)");
    run(elem(2, elem(1, word(L"바다")), w));
    expect(w, L"는", "vowel name -> 는");

    /* (으)로 after ㄹ takes 로 */
    w = word(L"(으)로 ");
    run(elem(2, elem(1, word(L"서울")), w));
    expect(w, L"로 ", "rieul -> 로");

    /* the same tree filled again with another name: fixed again from the original */
    Node *name = word(L"바다");
    w = word(L"이(가) ");
    Node *root = elem(2, elem(1, name), w);
    run(root);
    expect(w, L"가 ", "first name");
    wcscpy(name->s.sso, L"섬"); name->size = 1;
    run(root);
    expect(w, L"이 ", "refilled with a consonant name");

    /* a Latin name cannot be decided: left as is */
    w = word(L"이(가) ");
    run(elem(2, elem(1, word(L"Lovelyz")), w));
    expect(w, L"이(가) ", "latin name left");

    /* refilled with a Latin name after a fix: original form comes back */
    name = word(L"바다");
    w = word(L"이(가) ");
    root = elem(2, elem(1, name), w);
    run(root);
    wcscpy(name->s.sso, L"Bob"); name->size = 3;
    run(root);
    expect(w, L"이(가) ", "refilled with latin name -> original");

    /* a space before the particle: not attached to the name, untouched */
    w = word(L"이(가) ");
    run(elem(2, word(L"협정 "), w));
    expect(w, L"이(가) ", "space before");

    /* closing quote between name and particle */
    w = word(L"\"이(가) ");
    run(elem(3, word(L"\""), elem(1, word(L"바다")), w));
    expect(w, L"\"가 ", "quote kept, particle fixed");

    /* long word on the heap */
    w = word(L"을(를)통해서만이라도 ");
    run(elem(2, elem(1, word(L"바다")), w));
    expect(w, L"를통해서만이라도 ", "heap string");

    /* particle as the very first word: nothing before it */
    w = word(L"이(가) ");
    run(elem(1, w));
    expect(w, L"이(가) ", "start of text");

    /* digits are read aloud: 3 = 삼 */
    w = word(L"(으)로 ");
    run(elem(2, elem(1, word(L"3")), w));
    expect(w, L"으로 ", "digit");

    printf("%d/%d passed\n", total - fails, total);
    return fails != 0;
}
