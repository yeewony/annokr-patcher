#!/bin/sh
# Build the patcher exe. Usage: sh build.sh [patcher-version]   (0 = development build, the default)
#
# 1. build version.dll in ../anno1404kr (Zig toolchain is found automatically)
# 2. list the SHA256 of every payload input file per game and compare it with games/<id>/payload.sha256
# 3. if the payload changed but data/version.txt did not, stop (exit 1): the translation data version must go up
# 4. if the version went up (or there is no record yet), write the new record
# 5. dotnet test, 6. dotnet build -c Release, 7. print the exe SHA256
set -e
HERE=$(cd "$(dirname "$0")" && pwd)
PATCHER_VERSION=${1:-0}
REPO1404=${ANNO1404_REPO:-$HERE/../anno1404kr}

sh "$REPO1404/native/build.sh"

# sorted "sha256  path" list of the 1404 payload inputs (paths as they appear inside the zip, below games/anno1404/);
# data/version.txt itself is not in the list, it is the first line of the record.
list_1404() {
  (
    cd "$REPO1404"
    find data -type f ! -path data/version.txt | LC_ALL=C sort | while IFS= read -r f; do
      printf '%s  %s\n' "$(sha256sum "$f" | cut -d' ' -f1)" "$f"
    done
    printf '%s  %s\n' "$(sha256sum native/out/version.dll | cut -d' ' -f1)" native/version.dll
  )
  printf '%s  %s\n' "$(sha256sum "$HERE/src/AnnoKR.Patcher/Assets/anno1404_logo.png" | cut -d' ' -f1)" assets/anno1404_logo.png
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

check_payload anno1404 list_1404 "$REPO1404/data/version.txt"

cd "$HERE"
dotnet test AnnoKR.sln
dotnet build AnnoKR.sln -c Release -p:PatcherVersion="$PATCHER_VERSION"
EXE="$HERE/src/AnnoKR.Patcher/bin/Release/net48/AnnoKR-Patcher.exe"
echo "$EXE"
sha256sum "$EXE"
