#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""フォルダーの中身を zip にする。

使い方:
  python3 tools/make_zip.py <フォルダー> <出力.zip> [--prefix <zip の中での親フォルダー名>]

OS の zip コマンドを使わない理由：日本語のファイル名（Documentation~ の文書など）を、
どの OS で作っても・どの OS で展開しても同じ名前になるようにするため。
  ・名前は NFC にそろえる（macOS は濁点を分けた形で持っていることがある）
  ・日本語の名前には「UTF-8 です」という印が付く（Python の zipfile が付ける）。印が無いと Windows で文字化けする
  ・並び順と日時を固定して、同じ中身からは同じ zip ができるようにする
"""
import argparse
import pathlib
import sys
import unicodedata
import zipfile

SKIP_NAMES = {".DS_Store", "Thumbs.db"}
SKIP_DIRS = {".git", "__MACOSX"}
FIXED_TIME = (2026, 1, 1, 0, 0, 0)


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("source")
    ap.add_argument("output")
    ap.add_argument("--prefix", default="")
    args = ap.parse_args()

    source = pathlib.Path(args.source)
    if not source.is_dir():
        print("フォルダーがありません: " + str(source), file=sys.stderr)
        return 1
    files = []
    for path in source.rglob("*"):
        rel = path.relative_to(source)
        if any(part in SKIP_DIRS for part in rel.parts) or path.name in SKIP_NAMES:
            continue
        if path.is_file():
            files.append(rel)
    files.sort(key=lambda r: unicodedata.normalize("NFC", r.as_posix()))

    output = pathlib.Path(args.output)
    output.parent.mkdir(parents=True, exist_ok=True)
    if output.exists():
        output.unlink()
    with zipfile.ZipFile(output, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
        for rel in files:
            name = unicodedata.normalize("NFC", rel.as_posix())
            if args.prefix:
                name = args.prefix.rstrip("/") + "/" + name
            info = zipfile.ZipInfo(name, FIXED_TIME)
            info.compress_type = zipfile.ZIP_DEFLATED
            info.external_attr = 0o644 << 16
            z.writestr(info, (source / rel).read_bytes())
    print("files=" + str(len(files)) + " zip=" + str(output))
    return 0


if __name__ == "__main__":
    sys.exit(main())
