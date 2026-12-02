#!/bin/bash
# 配布用の zip を作る。
#   使い方: bash tools/build_release.sh
#   出力:   dist/<パッケージ ID>-<版>.zip   ALCOM・VCC が読む形（zip の一番上に package.json がある）
#           dist/<表示名>_<版>.unitypackage  Unity にドラッグ＆ドロップして入れる人向け（Packages の下に入る）
#           dist/package.json               その版の package.json（一覧を作るときに使う）
#           dist/notes.md                   CHANGELOG.md からその版の節を抜き出したもの
set -euo pipefail
cd "$(dirname "$0")/.."

PKG_DIR="$(ls -d Packages/*/ | head -1)"
PKG_DIR="${PKG_DIR%/}"
[ -f "$PKG_DIR/package.json" ] || { echo "package.json が見つかりません: $PKG_DIR" >&2; exit 1; }

ID="$(python3 -c 'import json,sys; print(json.load(open(sys.argv[1]))["name"])' "$PKG_DIR/package.json")"
VERSION="$(python3 -c 'import json,sys; print(json.load(open(sys.argv[1]))["version"])' "$PKG_DIR/package.json")"
ZIP="$ID-$VERSION.zip"

rm -rf dist
mkdir -p dist
# zip は Python で作る（日本語のファイル名が、どの OS でも同じになるように。理由は tools/make_zip.py の先頭）
python3 tools/make_zip.py "$PKG_DIR" "dist/$ZIP"
# 同じ中身の .unitypackage（ファイル名は表示名から空白を除いたもの。例：EasyPlugSocket_0.1.0.unitypackage）
UNITYPACKAGE="$(python3 -c 'import json,sys; print(json.load(open(sys.argv[1]))["displayName"].replace(" ", ""))' "$PKG_DIR/package.json")_$VERSION.unitypackage"
python3 tools/make_unitypackage.py "$PKG_DIR" "dist/$UNITYPACKAGE"
cp "$PKG_DIR/package.json" dist/package.json

# CHANGELOG.md から「## <版>」の節だけを抜き出す
awk -v v="$VERSION" '
  /^## / { on = ($2 == v) ; next }
  on { print }
' "$PKG_DIR/CHANGELOG.md" > dist/notes.md
[ -s dist/notes.md ] || echo "$ID $VERSION" > dist/notes.md

echo "id=$ID"
echo "version=$VERSION"
echo "zip=dist/$ZIP"
echo "unitypackage=dist/$UNITYPACKAGE"
if command -v sha256sum >/dev/null 2>&1; then sha256sum "dist/$ZIP"; else shasum -a 256 "dist/$ZIP"; fi
