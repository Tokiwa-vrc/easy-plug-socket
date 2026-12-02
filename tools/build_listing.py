#!/usr/bin/env python3
"""ALCOM・VCC に追加できる「パッケージの一覧」（VPM のリポジトリ）を作る。

使い方:
  python3 tools/build_listing.py --releases _releases --repo <owner>/<repo> --out _site

_releases の下に、版ごとのフォルダー（名前はタグ。例 v0.1.0）があり、その中に
  package.json と <ID>-<版>.zip
が入っている前提（GitHub のリリースに付けたファイルを、そのまま落としたもの）。
出力は _site/index.json（一覧）と _site/index.html（追加ボタンのあるページ）。
"""
import argparse
import hashlib
import json
import pathlib
import shutil
import sys


def sha256(path: pathlib.Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--releases", required=True)
    ap.add_argument("--repo", required=True, help="owner/repo")
    ap.add_argument("--out", required=True)
    ap.add_argument("--pages-url", default="", help="一覧を置く場所。空なら https://<owner>.github.io/<repo>/")
    args = ap.parse_args()

    here = pathlib.Path(__file__).resolve().parent
    config = json.loads((here / "listing.json").read_text(encoding="utf-8"))
    owner, repo = args.repo.split("/", 1)
    pages = args.pages_url or f"https://{owner.lower()}.github.io/{repo}/"
    if not pages.endswith("/"):
        pages += "/"

    packages = {}
    for tag_dir in sorted(pathlib.Path(args.releases).iterdir()):
        if not tag_dir.is_dir():
            continue
        manifest_path = tag_dir / "package.json"
        if not manifest_path.exists():
            print(f"skip {tag_dir.name}: package.json がありません", file=sys.stderr)
            continue
        manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
        name, version = manifest["name"], manifest["version"]
        zip_path = tag_dir / f"{name}-{version}.zip"
        if not zip_path.exists():
            print(f"skip {tag_dir.name}: {zip_path.name} がありません", file=sys.stderr)
            continue
        entry = dict(manifest)
        entry["url"] = f"https://github.com/{owner}/{repo}/releases/download/{tag_dir.name}/{zip_path.name}"
        entry["zipSHA256"] = sha256(zip_path)
        packages.setdefault(name, {"versions": {}})["versions"][version] = entry

    listing = {
        "name": config["name"],
        "id": config["id"],
        "url": pages + "index.json",
        "author": config["author"],
        "packages": packages,
    }
    out = pathlib.Path(args.out)
    out.mkdir(parents=True, exist_ok=True)
    (out / "index.json").write_text(json.dumps(listing, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    shutil.copy(here / "site" / "index.html", out / "index.html")
    total = sum(len(p["versions"]) for p in packages.values())
    print(f"packages={len(packages)} versions={total} url={listing['url']}")
    return 0 if total > 0 else 1


if __name__ == "__main__":
    sys.exit(main())
