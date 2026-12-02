#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""パッケージのフォルダーから .unitypackage を作る（Unity は使わない）。

使い方:
  python3 tools/make_unitypackage.py <パッケージのフォルダー> <出力.unitypackage>

中身は Packages/<パッケージ ID>/ の下に入る形にする。Unity で取り込むと、プロジェクトの
Packages フォルダーに置かれ（埋め込みのパッケージ）、ALCOM・VCC で入れたときと同じ場所・同じ GUID になる。

.unitypackage の形：gzip した tar。アセット 1 つにつき、GUID の名前のフォルダーに
  pathname（プロジェクトの中での場所）・asset.meta（.meta の中身）・asset（ファイルの中身。フォルダーには無い）
を置く。GUID は、パッケージにある .meta から読む。
  ・名前が「~」で終わるフォルダー（Documentation~ など）と、「.」で始まるものは Unity が読まないので入れない
  ・.meta が無いものがあれば止める（GUID が決まらず、取り込むたびに変わってしまうため）
  ・並び順・日時・持ち主を固定して、同じ中身からは同じファイルができるようにする
"""
import gzip
import io
import json
import pathlib
import re
import sys
import tarfile
import unicodedata

SKIP_NAMES = {".DS_Store", "Thumbs.db"}


def hidden(rel: pathlib.PurePosixPath) -> bool:
    return any(p.endswith("~") or p.startswith(".") for p in rel.parts)


def main() -> int:
    if len(sys.argv) != 3:
        print(__doc__, file=sys.stderr)
        return 1
    source = pathlib.Path(sys.argv[1])
    output = pathlib.Path(sys.argv[2])
    pkg_id = json.loads((source / "package.json").read_text(encoding="utf-8"))["name"]

    assets = []
    missing = []
    for path in sorted(source.rglob("*")):
        rel = pathlib.PurePosixPath(path.relative_to(source).as_posix())
        if hidden(rel) or path.name in SKIP_NAMES or path.name.endswith(".meta"):
            continue
        meta = path.with_name(path.name + ".meta")
        if not meta.exists():
            missing.append(str(rel))
            continue
        text = meta.read_bytes()
        m = re.search(rb"^guid:\s*([0-9a-f]{32})\s*$", text, re.M)
        if not m:
            missing.append(str(rel) + "（.meta に guid が無い）")
            continue
        pathname = unicodedata.normalize("NFC", "Packages/" + pkg_id + "/" + str(rel))
        assets.append((m.group(1).decode(), pathname, text, path if path.is_file() else None))
    if missing:
        print(".meta が無いものがあります:\n  " + "\n  ".join(missing), file=sys.stderr)
        return 1

    guids = [a[0] for a in assets]
    if len(guids) != len(set(guids)):
        print("同じ GUID の .meta があります", file=sys.stderr)
        return 1

    buf = io.BytesIO()
    with tarfile.open(fileobj=buf, mode="w", format=tarfile.GNU_FORMAT) as tar:
        def add(name, data):
            info = tarfile.TarInfo(name)
            info.size = len(data)
            info.mtime = 0
            info.mode = 0o644
            info.uid = info.gid = 0
            info.uname = info.gname = ""
            tar.addfile(info, io.BytesIO(data))

        for guid, pathname, meta_text, file in sorted(assets):
            folder = tarfile.TarInfo(guid)
            folder.type = tarfile.DIRTYPE
            folder.mode = 0o755
            folder.mtime = 0
            tar.addfile(folder)
            add(guid + "/pathname", pathname.encode("utf-8"))
            add(guid + "/asset.meta", meta_text)
            if file is not None:
                add(guid + "/asset", file.read_bytes())

    output.parent.mkdir(parents=True, exist_ok=True)
    with open(output, "wb") as f:
        with gzip.GzipFile(filename="", mode="wb", fileobj=f, mtime=0, compresslevel=9) as gz:
            gz.write(buf.getvalue())
    print("unitypackage=" + str(output) + " assets=" + str(len(assets)))
    return 0


if __name__ == "__main__":
    sys.exit(main())
