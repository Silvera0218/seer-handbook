"""Build the offline equipment picker icons from the game's pinned artwork mirror."""
import argparse
import concurrent.futures
import hashlib
import io
import json
import subprocess
import tempfile
import time
import urllib.error
import urllib.request
import zipfile
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
REV = "e6c827e9d81e7267b91e1cf10bf155f73847e201"


def build(repo, target, fetch=False, download=False):
    def git(*args, data=None):
        return subprocess.run(["git", "-C", str(repo), *args], input=data,
                              stdout=subprocess.PIPE, check=True).stdout

    art = json.loads((ROOT / "data/art/index.json").read_text("utf-8"))["images"]
    parts = json.loads((ROOT / "data/equipment/parts.json").read_text("utf-8"))
    eyes = {str(part["id"]) for part in parts if part["slot"] == "eye"}
    entries = {}
    for kind in ("mark", "suit", "cloth"):
        for ident, url in art[kind].items():
            if kind == "cloth" and ident not in eyes:
                continue
            _, path = url.split("/" + REV + "/")
            entries[f"{kind}/{ident}.png"] = path
    tree = {}
    for line in git("ls-tree", "-r", REV, "--", "mark", "suit", "cloth").decode().splitlines():
        metadata, path = line.split("\t", 1)
        tree[path] = metadata.split()[2]
    entries = sorted((name, tree[path], path) for name, path in entries.items())
    if fetch:
        blobs = sorted({blob for _, blob, _ in entries})
        for start in range(0, len(blobs), 700):
            ids = ("\n".join(blobs[start:start + 700]) + "\n").encode()
            git("-c", "fetch.negotiationAlgorithm=noop", "fetch", "--quiet", "--no-tags",
                "--no-write-fetch-head", "--stdin", "origin", data=ids)
    def read_remote(entry):
        _, blob, path = entry
        dest = ROOT / "build" / "gear-icon-cache" / blob
        if dest.is_file():
            data = dest.read_bytes()
            if hashlib.sha1(f"blob {len(data)}\0".encode() + data).hexdigest() == blob:
                return data
        url = f"https://raw.githubusercontent.com/Silvera0218/seer-handbook/{REV}/{path}"
        for attempt in range(3):
            try:
                with urllib.request.urlopen(url, timeout=15) as response:
                    data = response.read()
                if hashlib.sha1(f"blob {len(data)}\0".encode() + data).hexdigest() != blob:
                    raise ValueError(f"Unexpected artwork from {url}")
                dest.write_bytes(data)
                return data
            except (OSError, urllib.error.URLError):
                if attempt == 2:
                    raise
                time.sleep(attempt + 1)

    def read_git(batch):
        objects = ("\n".join(blob for _, blob, _ in batch) + "\n").encode()
        source = io.BytesIO(git("cat-file", "--batch", data=objects))
        for name, blob, _ in batch:
            sha, kind, size = source.readline().decode().split()
            if sha != blob or kind != "blob":
                raise ValueError(f"Unexpected Git object for {name}")
            data = source.read(int(size))
            if source.read(1) != b"\n":
                raise ValueError(f"Incomplete Git object for {name}")
            yield data

    (ROOT / "build" / "gear-icon-cache").mkdir(parents=True, exist_ok=True)
    with tempfile.NamedTemporaryFile(dir=target.parent, suffix=".tmp", delete=False) as f:
        temp = Path(f.name)
    with zipfile.ZipFile(temp, "w") as archive:
        with concurrent.futures.ThreadPoolExecutor(max_workers=12) as pool:
            for start in range(0, len(entries), 250):
                batch = entries[start:start + 250]
                contents = pool.map(read_remote, batch) if download else read_git(batch)
                for (name, _, _), content in zip(batch, contents):
                    with Image.open(io.BytesIO(content)) as image:
                        icon = image.convert("RGBA")
                        icon.thumbnail((92, 92), Image.Resampling.LANCZOS)
                        buffer = io.BytesIO()
                        icon.save(buffer, format="PNG", optimize=True)
                    archive.writestr(zipfile.ZipInfo(name), buffer.getvalue())
    temp.replace(target)
    print(f"{len(entries)} equipment icons, {target.stat().st_size:,} bytes")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("repo", type=Path, help="Git repository containing the artwork-v1 objects")
    source = parser.add_mutually_exclusive_group()
    source.add_argument("--fetch", action="store_true", help="Prefetch missing blobs in a partial clone")
    source.add_argument("--download", action="store_true", help="Read the pinned GitHub files over HTTPS")
    args = parser.parse_args()
    build(args.repo, ROOT / "assets/equipment-icons.zip", args.fetch, args.download)
