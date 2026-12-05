#!/bin/sh
# Build the per-game version.dll files with the Zig toolchain and run the C tests.  Usage: sh native/build.sh
#   out/anno1404/version.dll  (font + particle hook for Anno 1404 History Edition 4.00.4253)
#   out/anno2070/version.dll  (particle fix after tag values for Anno 2070 3.0.8051)
# ZIG overrides the compiler (default: zig on PATH, else the workspace toolchain next to this repo).
set -e
HERE=$(cd "$(dirname "$0")" && pwd)
MINHOOK="$HERE/minhook"
if [ -z "$ZIG" ]; then
  if command -v zig >/dev/null 2>&1; then ZIG=zig
  else ZIG=$(ls "$HERE"/../../../shared/toolchain/zig-*/zig.exe 2>/dev/null | head -n 1); fi
fi
[ -n "$ZIG" ] || { echo "zig not found (set ZIG=...)" >&2; exit 1; }
OUT="$HERE/out"
mkdir -p "$OUT/anno1404" "$OUT/anno2070" "$OUT/test"
HOOK_SRC="$MINHOOK/src/buffer.c $MINHOOK/src/hook.c $MINHOOK/src/trampoline.c $MINHOOK/src/hde/hde64.c"

# tests (josa is shared by both DLLs)
"$ZIG" cc -target x86_64-windows-gnu -O2 -I"$HERE/common" -o "$OUT/test/josa_test.exe" "$HERE/common/josa_test.c" "$HERE/common/josa.c"
"$OUT/test/josa_test.exe"
"$ZIG" cc -target x86_64-windows-gnu -O2 -I"$HERE/common" -o "$OUT/test/tagfix_test.exe" \
  "$HERE/anno2070/tagfix_test.c" "$HERE/anno2070/tagfix.c" "$HERE/common/josa.c"
"$OUT/test/tagfix_test.exe"

# Anno 1404
"$ZIG" cc -target x86_64-windows-gnu -shared -O2 -s -o "$OUT/anno1404/version.dll" \
  "$HERE/anno1404/annokr_hook.c" "$HERE/common/josa.c" "$HERE/anno1404/version.def" "$HERE/anno1404/version.rc" \
  $HOOK_SRC -I"$HERE/common" -I"$MINHOOK/include" -lgdi32 -luser32
# Anno 2070
"$ZIG" cc -target x86_64-windows-gnu -shared -O2 -s -o "$OUT/anno2070/version.dll" \
  "$HERE/anno2070/annokr2070.c" "$HERE/anno2070/tagfix.c" "$HERE/common/josa.c" "$HERE/anno2070/version.def" "$HERE/anno2070/version.rc" \
  $HOOK_SRC -I"$HERE/common" -I"$MINHOOK/include"
echo built "$OUT/anno1404/version.dll" "$OUT/anno2070/version.dll"
