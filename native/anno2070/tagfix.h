#pragma once
/* Fix Korean particle fallback forms ("이(가)" ...) at the start of word nodes of an Anno 2070 GUI
 * text tree, from the last letter of the text before them (see annokr2070.c). */
#include <wchar.h>
typedef void (*tagfix_log_t)(const wchar_t *before, const wchar_t *after);
void tagfix_walk(unsigned char *root, unsigned long long word_vt, tagfix_log_t log);
extern volatile long long tagfix_count;
