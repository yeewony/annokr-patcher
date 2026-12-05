#pragma once
#include <stddef.h>
#include <wchar.h>

/* Replace Korean particle fallback forms written after a name the translator could not
 * know in advance ("이(가)", "을(를)", "은(는)", "와(과)", "과(와)", "(이)라", "(으)로")
 * with the right particle for the character right before them (Hangul final consonant,
 * or a digit read aloud). Anything else (Latin letters, unexpanded [TAGS], start of
 * string) is left as is.
 * Returns 1 and writes the fixed NUL-terminated string to out when something changed,
 * 0 otherwise (also when out is too small). */
int josa_fix(const wchar_t *in, wchar_t *out, size_t cap);

/* Cheap pre-check: 1 if the string may contain a fallback form. */
int josa_maybe(const wchar_t *s);
