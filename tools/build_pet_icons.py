"""Build offline roster portraits from the pet gallery's verified original bytes."""
import argparse
from concurrent.futures import ThreadPoolExecutor
from contextlib import ExitStack
import hashlib
import io
import json
from pathlib import Path
import sqlite3
import tempfile
import urllib.request
import zipfile

from PIL import Image
from portrait_icons import thumbnail

ROOT = Path(__file__).resolve().parents[1]
REPO = "https://raw.githubusercontent.com/Silvera0218/seer-handbook/"


def roster():
    with sqlite3.connect((ROOT / "data/pets.db").as_uri() + "?mode=ro", uri=True) as db:
        ids = {row[0] for row in db.execute("SELECT ID FROM pets")}
    ids.update(row["ID"] for row in json.loads((ROOT / "data/gallery/pets-extra.json").read_bytes()))
    skin_ids = {row["art"] for row in json.loads((ROOT / "data/gallery/skins.json").read_bytes())}
    return sorted(ids - skin_ids)


def original_bytes(item, group, commit, cache):
    suffix = ".webp" if group == "webHead" else ".png"
    saved = cache / "icon-sources" / (item["blob"] + suffix)
    name = str(item["sourceId"]) + suffix
    candidates = [cache / ("audit-" + group) / name, cache / ("github-" + group) / name, saved]

    def matches(data):
        return hashlib.sha256(data).hexdigest() == item["sha256"] and len(data) == item["size"]

    for path in candidates:
        if path.is_file():
            data = path.read_bytes()
            if matches(data):
                return data
    url = item.get("github") or REPO + commit + "/" + item["path"]
    for address in dict.fromkeys([url, item.get("source"), *item.get("sources", [])]):
        if not address or not address.startswith("https://"):
            continue
        try:
            with urllib.request.urlopen(urllib.request.Request(address, headers={"User-Agent":"SeerHandbook-Catalogue"}), timeout=30) as response:
                data = response.read(item["size"] + 1)
        except OSError:
            continue
        if matches(data):
            saved.parent.mkdir(exist_ok=True, parents=True)
            saved.write_bytes(data)
            return data
    raise ValueError("Could not verify original portrait " + item["blob"])


def build(manifest, cache, destination, workers):
    files = manifest["files"]
    portraits = {}
    count = 0
    for pet in roster():
        key = str(pet)
        for group in ("head", "webHead"):
            item = files[group].get(key)
            if item:
                portraits.setdefault(item["blob"], (item, group))
                count += 1
                break

    def render(entry):
        blob, (item, group) = entry
        data = original_bytes(item, group, manifest["commit"], cache)
        with Image.open(io.BytesIO(data)) as source:
            if source.size != (item["width"], item["height"]):
                raise ValueError("Verified portrait has different dimensions: " + blob)
            return blob, thumbnail(source.convert("RGBA"))

    destination.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=destination) as scratch:
        paths = [Path(scratch) / f"{i:02d}.zip" for i in range(4)]
        with ExitStack() as stack, ThreadPoolExecutor(max_workers=workers) as pool:
            archives = [stack.enter_context(zipfile.ZipFile(p, "w", zipfile.ZIP_STORED)) for p in paths]
            for blob, png in pool.map(render, sorted(portraits.items())):
                archives[int(blob[0], 16) % len(archives)].writestr(zipfile.ZipInfo(blob + ".png"), png)
        for path in paths:
            with zipfile.ZipFile(path) as z:
                if z.testzip() is not None:
                    raise ValueError("Invalid portrait archive " + path.name)
            path.replace(destination / path.name)
    print(f"{count} roster entries, {len(portraits)} unique original portraits", flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--manifest", type=Path, default=ROOT / "data/art/pet-originals.json")
    parser.add_argument("--cache", type=Path, default=ROOT / "build/pet-originals")
    parser.add_argument("--output", type=Path, default=ROOT / "assets/pet-icons")
    parser.add_argument("--jobs", type=int, default=10)
    args = parser.parse_args()
    build(json.loads(args.manifest.read_bytes()), args.cache, args.output, args.jobs)
