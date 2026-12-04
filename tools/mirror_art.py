"""Materialize art-plan.json as transparent PNGs for a GitHub artwork branch.

Dependencies: Git, Python 3.9+ and Pillow. Images up to the display size keep
their original PNG when small. Large renders are trimmed and downsampled.
"""
import argparse
import concurrent.futures
import hashlib
import io
import json
import os
import subprocess
import tempfile
import time
import urllib.error
import urllib.parse
import urllib.request
from collections import defaultdict
from pathlib import Path

from PIL import Image

LIMIT = {"body": 768, "head": 192, "half": 768, "suit": 512, "cloth": 256, "mark": 192}
ORIGINS = {
    "body": "https://newseer.61.com/web/monster/body/",
    "head": "https://newseer.61.com/web/monster/head/",
    "suit": "https://img.yuyuqaq.cn/seer-cloth-icon/",
    "cloth": "https://img.yuyuqaq.cn/seer-cloth/",
    "mark": "https://newseer.61.com/web/countermark/icon/",
}


def git(repo, *args, **kwargs):
    return subprocess.run(["git", "-C", str(repo), *args], check=True, **kwargs)


def download(url):
    request = urllib.request.Request(url, headers={"User-Agent": "SeerHandbook-ArtArchive"})
    for attempt in range(3):
        try:
            with urllib.request.urlopen(request, timeout=15) as response:
                data = response.read(16 * 1024 * 1024 + 1)
            return data
        except (TimeoutError, urllib.error.URLError) as exc:
            if getattr(exc, "code", None) in (401, 403, 404, 410) or attempt == 2:
                raise
            time.sleep(1 + attempt)


def preview(data, path, size):
    if len(data) > 16 * 1024 * 1024 or data[:8] != b"\x89PNG\r\n\x1a\n":
        raise ValueError("Expected a PNG under 16 MiB")
    with Image.open(io.BytesIO(data)) as source:
        rgba = source.convert("RGBA")
        box = rgba.getchannel("A").getbbox()
        if not box or min(rgba.size) < 4:
            raise ValueError("Empty artwork")
        if max(source.size) <= size and len(data) <= 55000:
            path.write_bytes(data)
            return
        rgba = rgba.crop(box)
        rgba.thumbnail((size, size), Image.Resampling.LANCZOS)
        indexed = rgba.quantize(colors=256, method=Image.Quantize.FASTOCTREE)
        indexed.save(path, format="PNG", optimize=True)
        if max(source.size) <= size and path.stat().st_size > len(data):
            path.write_bytes(data)


def fetch_blobs(source_repo, commit, tasks, folder, dest):
    """Fetch only the required committed blobs, in bounded Git packs."""
    store = folder / source_repo.split("/")[0]
    store.mkdir()
    git(store, "init", "-q")
    git(store, "remote", "add", "origin", "https://github.com/" + source_repo + ".git")
    git(store, "config", "remote.origin.promisor", "true")
    git(store, "config", "remote.origin.partialclonefilter", "blob:none")
    git(store, "fetch", "--quiet", "--depth=1", "--filter=blob:none", "--no-tags", "origin", commit)
    folders = sorted({str(Path(path).parent).replace("\\", "/") for _, _, path in tasks})
    tree = git(store, "ls-tree", "-r", commit, "--", *folders, capture_output=True).stdout
    objects = {}
    for line in tree.decode().splitlines():
        entry, path = line.split("\t", 1)
        objects[path] = entry.split(" ")[2]
    ids = [(objects[path], kind, ident) for kind, ident, path in tasks]
    # The receipt uses precisely the blobs in the indexed commit.
    with concurrent.futures.ThreadPoolExecutor(max_workers=4) as pool:
        for start in range(0, len(ids), 220):
            batch = ids[start:start + 220]
            shas = [sha for sha, kind, ident in batch]
            stdin = ("\n".join(shas) + "\n").encode()
            git(store, "-c", "fetch.negotiationAlgorithm=noop", "fetch", "--quiet",
                "--no-tags", "--no-write-fetch-head", "--stdin", "origin", input=stdin)
            result = git(store, "cat-file", "--batch", input=stdin, capture_output=True)
            stream = io.BytesIO(result.stdout)
            jobs = []
            for sha, kind, ident in batch:
                header = stream.readline().decode().split()
                if len(header) != 3 or header[:2] != [sha, "blob"]:
                    raise ValueError("Invalid git blob response for " + sha)
                data = stream.read(int(header[2]))
                stream.read(1)
                jobs.append(pool.submit(preview, data, dest / kind / (ident + ".png"), LIMIT[kind]))
            for job in jobs:
                job.result()
            if start % 1100 == 0:
                print(source_repo, start + len(batch), "/", len(ids), flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("plan", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    plan = json.loads(args.plan.read_bytes())
    dest = args.output.resolve()
    if dest.exists() and any(dest.iterdir()):
        raise ValueError("Select an empty directory for this snapshot")
    dest.mkdir(parents=True, exist_ok=True)
    remotes = defaultdict(list)
    gaps = []
    for kind, entries in plan.items():
        if kind not in LIMIT:
            raise ValueError("Unknown resource group")
        (dest / kind).mkdir()
        for ident, url in entries.items():
            if not ident.isascii() or not ident.isdigit():
                raise ValueError("Invalid resource ID")
            if not url:
                gaps.append((kind, ident))
                continue
            parts = urllib.parse.urlsplit(url)
            owner, name, sha, path = parts.path.lstrip("/").split("/", 3)
            if parts.hostname != "raw.githubusercontent.com" or not path.endswith(".png"):
                raise ValueError("Invalid source: " + url)
            remotes[(owner + "/" + name, sha)].append((kind, ident, path))
    with tempfile.TemporaryDirectory() as folder:
        for (repo, sha), tasks in remotes.items():
            fetch_blobs(repo, sha, tasks, Path(folder), dest)
    def fill_gap(pair):
        kind, ident = pair
        url = ORIGINS[kind] + ident + ".png"
        try:
            data = download(url)
            preview(data, dest / kind / (ident + ".png"), LIMIT[kind])
            return {"kind": kind, "id": int(ident), "source": url, "sha256": hashlib.sha256(data).hexdigest()}
        except (OSError, ValueError) as exc:
            return {"kind": kind, "id": int(ident), "error": str(exc)[:160]}
    with concurrent.futures.ThreadPoolExecutor(max_workers=4) as pool:
        extras = list(pool.map(fill_gap, gaps))
    provenance = {"sources": [{"repository": repo, "commit": sha} for repo, sha in remotes],
                  "displayMaxPixels": LIMIT, "gapChecks": extras}
    (dest / "sources.json").write_text(json.dumps(provenance, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print("Saved", sum(1 for _ in dest.glob("*/*.png")), "PNGs", flush=True)


if __name__ == "__main__":
    main()
