#!/bin/sh
# Build the patcher exe. Usage: sh build.sh [patcher-version]   (0 = development build, the default)
#
# 1. build the game DLLs in native/ (Zig toolchain is found automatically) and run their C tests
# 2. list the SHA256 of every payload input file per game and compare it with games/<id>/payload.sha256
# 3. if the payload changed but data/version.txt did not, stop (exit 1): the translation data version must go up
# 4. if the version went up (or there is no record yet), write the new record
# 5. dotnet test, 6. dotnet build -c Release, 7. print the exe SHA256
# Translation data comes from the annokr-db repository next to this one (../annokr-db/<id>/data; ANNOKR_DB overrides).
# (uncommitted files under a game's data folder only give a WARNING)
set -e
HERE=$(cd "$(dirname "$0")" && pwd)
PATCHER_VERSION=${1:-0}
DB=${ANNOKR_DB:-$HERE/../annokr-db}
DATA1404="$DB/anno1404"

sh "$HERE/native/build.sh"

# Uncommitted translation data still goes into the exe; say so (warning only, the build goes on).
dirty=$(git -C "$DB" status --porcelain -- anno1404/data anno2070/data anno2205/data 2>/dev/null || true)
if [ -n "$dirty" ]; then
  echo "WARNING: $DB 의 번역 데이터에 커밋하지 않은 파일이 있습니다. 이 상태 그대로 exe에 들어갑니다:" >&2
  echo "$dirty" >&2
fi

# sorted "sha256  path" list of the 1404 payload inputs (paths as they appear inside the zip, below games/anno1404/);
# data/version.txt itself is not in the list, it is the first line of the record.
list_1404() {
  (
    cd "$DATA1404"
    find data -type f ! -path data/version.txt | LC_ALL=C sort | while IFS= read -r f; do
      printf '%s  %s\n' "$(sha256sum "$f" | cut -d' ' -f1)" "$f"
    done
    printf '%s  %s\n' "$(sha256sum "$HERE/native/out/anno1404/version.dll" | cut -d' ' -f1)" native/version.dll
  )
}

check_payload() {
  id=$1; list_fn=$2; version_file=$3
  record="$HERE/games/$id/payload.sha256"
  version=$(tr -d ' \r\n' < "$version_file")
  new=$($list_fn | LC_ALL=C sort -k2)
  if [ -f "$record" ]; then
    old_version=$(head -n 1 "$record" | sed 's/^version //')
    old=$(tail -n +2 "$record")
    if [ "$new" != "$old" ]; then
      if [ "$version" = "$old_version" ]; then
        echo "$id: payload가 바뀌었는데 data/version.txt가 그대로입니다" >&2
        exit 1
      fi
    elif [ "$version" = "$old_version" ]; then
      echo "$id: payload 변화 없음 (version $version)"
      return 0
    fi
  fi
  mkdir -p "$HERE/games/$id"
  { echo "version $version"; echo "$new"; } > "$record"
  echo "$id: payload.sha256 기록 (version $version)"
}

# Anno 2070: data folder (minus version.txt and the font licence) + the DLL, as they go into the zip
list_2070() {
  (
    cd "$DB/anno2070"
    find data -type f ! -path data/version.txt ! -path data/fonts/OFL.txt | LC_ALL=C sort | while IFS= read -r f; do
      printf '%s  %s\n' "$(sha256sum "$f" | cut -d' ' -f1)" "$f"
    done
    printf '%s  %s\n' "$(sha256sum "$HERE/native/out/anno2070/version.dll" | cut -d' ' -f1)" native/version.dll
  )
}

# Anno 2205: the data folder as it goes into the zip (games/anno2205/data/...), minus version.txt and the font licence
list_2205() {
  (
    cd "$DB/anno2205"
    find data -type f ! -path data/version.txt ! -path data/fonts/OFL.txt | LC_ALL=C sort | while IFS= read -r f; do
      printf '%s  %s\n' "$(sha256sum "$f" | cut -d' ' -f1)" "$f"
    done
  )
}

check_payload anno1404 list_1404 "$DATA1404/data/version.txt"
check_payload anno2070 list_2070 "$DB/anno2070/data/version.txt"
check_payload anno2205 list_2205 "$DB/anno2205/data/version.txt"

cd "$HERE"
dotnet test AnnoKR.sln
dotnet build AnnoKR.sln -c Release -p:PatcherVersion="$PATCHER_VERSION" -p:AnnoKRDb="$DB"
EXE="$HERE/src/AnnoKR.Patcher/bin/Release/net48/AnnoKR-Patcher.exe"
echo "$EXE"
sha256sum "$EXE"
