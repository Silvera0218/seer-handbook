"""Build the monster gallery's original-art index. Requires Python 3.10+ and Pillow.

prepare writes a self-contained job plan from the installed game catalogue and
the pinned public Git inventories. worker reads the two gallery PNGs, both
portraits and original H5 cards. Archives retain exact files in this repository,
sharing identical blobs with the earlier skin snapshot. finish verifies each
published receipt and Git tree object before writing data/art/pet-originals.json.
For a local transfer, audit the four website origins, run stage-core, stage-cards,
stage-game and stage-web, then publish_pet_parts.py. The cloud source receipts
and the independently staged local receipts can be combined at the same commit.

Per image: path is relative to the pet snapshot unless github names a different
immutable GitHub raw URL. source is the observed origin. sources are fallback
HTTPS URLs for the exact expected blob. The lookup key is the catalogue ID.
sourceId is the physical resource ID, including website swaps and RealId aliases.

The monster detail page starts with the official Taomee PNG (body / source 2)
and also offers the community PNG (alternateBody / source 1). The monster list
uses the Taomee PNG (head) and falls back to the community WebP (webHead).
H5 game cards use half. webHeadDisplay is a lossless display-only PNG. A shared
RealId is marked shared; exchanged filenames and renumbered IDs are separate
relations. The archived index and each source file use immutable Git commits.
"""

import argparse
import base64
import concurrent.futures
from collections import Counter
import gzip
import hashlib
import http.client
import io
import json
import os
from pathlib import Path
import re
import shutil
import sqlite3
import subprocess
import tempfile
import threading
import time
import urllib.error
import urllib.request

from PIL import Image

REPO = "Silvera0218/seer-handbook"
UNITY = "SeerAPI/seer-unity-assets"
UNITY_SHA = "9492f351c9170d7b27b142d02d30c76311376ea4"
H5 = "DawnNights/seerh5"
H5_SHA = "761439b5dbd67532d3aaba41b3f0dc14475d092e"
CONFIG = "701e7d111cfb890acba261106237b49919617270"
SWAPS = {3490: 3492, 3492: 3490, 1290: 1288, 1288: 1290, 1287: 1289, 1289: 1287}
GROUPS = ("body", "alternateBody", "half", "head", "webHead", "webHeadDisplay")
BRANCH = "pet-originals"
PARTS = 12
WEB = {
    "body": "https://newseer.61.com/web/monster//body/{}.png",
    "alternateBody": "https://img.yuyuqaq.cn/seer-pet/body/{}.png",
    "webHead": "https://img.yuyuqaq.cn/seer-pet/head/{}.webp",
    "head": "https://newseer.61.com/web/monster//head/{}.png",
}
GIT_DIRS = {
    "alternateBody": (UNITY, UNITY_SHA, "newseer/assets/art/ui/assets/pet/body"),
    "head": (UNITY, UNITY_SHA, "newseer/assets/art/ui/assets/pet/head"),
    "half": (H5, H5_SHA, "pet/half"),
    "h5head": (H5, H5_SHA, "pet/head"),
}
ROOT = Path(__file__).resolve().parents[1]
WORK = ROOT / "build/pet-originals"


def raw(repo, sha, path):
    return f"https://raw.githubusercontent.com/{repo}/{sha}/{path}"


def read(path):
    data = Path(path).read_bytes()
    return json.loads(gzip.decompress(data) if str(path).endswith(".gz") else data)


def encode(doc):
    return (json.dumps(doc, ensure_ascii=False, sort_keys=True, separators=(",", ":")) + "\n").encode()


def write(path, doc):
    path = Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    data = encode(doc)
    new = path.with_suffix(path.suffix + ".tmp")
    new.write_bytes(gzip.compress(data, mtime=0) if path.suffix == ".gz" else data)
    new.replace(path)


def digest(data):
    return hashlib.sha1(b"blob " + str(len(data)).encode() + b"\0" + data).hexdigest()


def urlget(url, timeout=22):
    headers = {"User-Agent": "SeerHandbook-OriginalArt/1", "Accept-Encoding": "identity"}
    if url.startswith("https://api.github.com/") and os.getenv("GH_TOKEN"):
        headers["Authorization"] = "Bearer " + os.environ["GH_TOKEN"]
        headers["Accept-Encoding"] = "gzip"
    for attempt in range(3):
        try:
            with urllib.request.urlopen(
                urllib.request.Request(url, headers=headers), timeout=timeout
            ) as r:
                b = r.read()
                return gzip.decompress(b) if r.headers.get("Content-Encoding") == "gzip" else b
        except urllib.error.HTTPError as e:
            if e.code == 404:
                return None
            if e.code not in (408, 429, 500, 502, 503, 504) or attempt == 2:
                raise
            time.sleep(max(1, int(e.headers.get("Retry-After", 2**attempt))))
        except (OSError, EOFError, http.client.IncompleteRead):
            if attempt == 2:
                raise
            time.sleep(attempt + 1)


def prepare(out):
    from sync_skin_originals import git_tree, get

    out.mkdir(parents=True, exist_ok=True)
    cache = ROOT / "build/art-cache"
    config = cache / (CONFIG + "-monsters.json")
    if not config.exists():
        write(config, json.loads(get(raw("SeerAPI/config-sources", CONFIG, "unity/monsters.json"))))
    game = {r["id"]: r for r in read(config)["monsters"]["monster"]}
    with sqlite3.connect(ROOT / "data/pets.db") as con:
        pets = {
            i: (n, a, bool(b)) for i, n, a, b in con.execute("SELECT ID, Name, RealId, isBook FROM pets")
        }
    for r in read(ROOT / "data/gallery/pets-extra.json"):
        pets[r["ID"]] = (r["Name"], r.get("RealId") or 0, bool(r["isBook"]))
    skin = read(ROOT / "data/art/skin-originals.json")
    skin_ids = {r["art"] for r in read(ROOT / "data/gallery/skins.json")}
    ids = set(game) | set(pets) | skin_ids
    rows = {}
    for i in sorted(ids):
        row = game.get(i, {})
        name, legacy_alias, book = pets.get(i, ("", 0, False))
        chain = [i]
        # Older APK builds use the 5xxx IDs for some challenge variants. Their
        # current 15xxx rows are accepted only when the game name also matches.
        newer = game.get(i + 10000)
        if not row and name and newer and newer["def_name"].strip() == name.strip():
            chain.append(i + 10000)
            row = newer
        alias = row.get("real_id") or legacy_alias
        while alias and alias not in chain:
            chain.append(alias)
            alias = game.get(alias, {}).get("real_id")
        rows[str(i)] = {"ids": chain, "book": book, "skin": i in skin_ids}
    raw_ids = sorted({i for r in rows.values() if not r["skin"] for i in r["ids"] if i not in skin_ids})
    inputs = {}
    hashes = {}
    for group, (repo, ref, folder) in GIT_DIRS.items():
        files = git_tree(cache, repo, ref, folder)
        local = {}
        for i in raw_ids:
            e = files.get(str(i) + ".png")
            if not e:
                continue
            loc = raw(repo, ref, folder + "/" + str(i) + ".png")
            local[str(i)] = {"blob": e["sha"], "size": e["size"], "github": loc}
            hashes.setdefault(e["sha"], loc)
        inputs[group] = local
    for group, records in skin["files"].items():
        for v in records.values():
            hashes.setdefault(v["blob"], raw(REPO, skin["commit"], v["path"]))
    plan = {
        "schema": 1,
        "config": CONFIG,
        "parts": PARTS,
        "rows": rows,
        "ids": raw_ids,
        "inputs": inputs,
        "hashes": hashes,
        "skinCommit": skin["commit"],
        "skin": skin["files"],
    }
    write(out / "plan.json.gz", plan)
    print(
        "Lookups",
        len(rows),
        "book",
        sum(r["book"] for r in rows.values()),
        "skin",
        len(skin_ids),
        "physical lookup IDs",
        len(raw_ids),
        flush=True,
    )


def image_receipt(data, suffix):
    with Image.open(io.BytesIO(data)) as im:
        if im.format != ("WEBP" if suffix == "webp" else "PNG") or min(im.size) < 4:
            raise ValueError("Invalid image format or dimensions")
        width, height = im.size
        if "A" in im.getbands() and not im.getchannel("A").getbbox():
            raise ValueError("Empty image canvas")
        im.load()
    return {
        "blob": digest(data),
        "sha256": hashlib.sha256(data).hexdigest(),
        "width": width,
        "height": height,
        "size": len(data),
    }


def audit_gallery(plan_path, folder, kind, workers):
    """Independently check a website origin and retain its unmodified responses for repair."""
    if kind not in WEB:
        raise ValueError("Choose a native gallery file")
    ids = read(plan_path)["ids"]
    results, failures = {}, []
    suffix = "webp" if kind == "webHead" else "png"
    storage = folder / ("audit-" + kind)
    storage.mkdir(parents=True, exist_ok=True)

    def check(i):
        path = storage / (str(i) + "." + suffix)
        missing = storage / (str(i) + ".404")
        if missing.exists():
            return
        try:
            data = path.read_bytes() if path.is_file() else urlget(WEB[kind].format(i))
            if data is None:
                missing.touch()
                return
            receipt = image_receipt(data, suffix)
            if not path.is_file():
                tmp = path.with_suffix(".tmp")
                tmp.write_bytes(data)
                tmp.replace(path)
            results[str(i)] = receipt
        except (OSError, EOFError, ValueError, http.client.IncompleteRead) as exc:
            failures.append([i, str(exc)])

    with concurrent.futures.ThreadPoolExecutor(max_workers=workers) as pool:
        for n, _ in enumerate(pool.map(check, ids), 1):
            if n % 400 == 0:
                print(kind, n, "/", len(ids), "valid", len(results), "errors", len(failures), flush=True)
    write(
        storage / "receipts.json.gz",
        {
            "files": results,
            "transport": failures,
            "plan": hashlib.sha256(Path(plan_path).read_bytes()).hexdigest(),
        },
    )
    print(kind, "valid", len(results), "transport", len(failures), flush=True)


def worker(plan_path, folder, part, workers):
    plan = read(plan_path)
    fragment = f"parts/{part:02d}"
    result = {k: {} for k in GROUPS}
    failures = []
    hashes = plan["hashes"]
    lock = threading.Lock()
    ids = [i for i in plan["ids"] if i % plan["parts"] == part]

    def record(kind, i, data, source, evidence, suffix, **additional):
        receipt = image_receipt(data, suffix)
        sha = receipt["blob"]
        path = f"{fragment}/originals/{sha}.{suffix}"
        github = hashes.get(sha)
        if not github:
            dest = folder / path
            with lock:
                if not dest.exists():
                    dest.parent.mkdir(parents=True, exist_ok=True)
                    dest.write_bytes(data)
        receipt.update(path=path, sourceId=i, source=source, evidence=evidence, **additional)
        if github:
            receipt["github"] = github
        return receipt

    def best(kind, i):
        s = str(i)
        preferred = plan["inputs"].get(kind, {}).get(s)
        if kind == "half" and not preferred:
            return None, None
        url = WEB[kind].format(i) if kind in WEB else preferred["github"]
        if kind == "half":
            candidates = [(url, preferred, "pinned-h5-card")]
        else:
            candidates = [(url, None, "gallery-native")]
            if kind in ("alternateBody", "head") and preferred:
                candidates.append((preferred["github"], preferred, "pinned-game-original"))
            if kind == "head" and s in plan["inputs"]["h5head"]:
                other = plan["inputs"]["h5head"][s]
                candidates.append((other["github"], other, "pinned-game-original"))
        fail = []
        for address, expected, evidence in candidates:
            try:
                data = urlget(address)
                if data is None:
                    continue
                if expected and (digest(data) != expected["blob"] or len(data) != expected["size"]):
                    raise ValueError("Pinned Git checksum mismatch: " + address)
                suffix = "webp" if kind == "webHead" else "png"
                receipt = record(kind, i, data, address, evidence, suffix)
                if expected and expected["github"] != receipt.get("github"):
                    receipt["sources"] = [expected["github"]]
                return receipt, data
            except (OSError, EOFError, http.client.IncompleteRead, ValueError) as err:
                fail.append([address, str(err)])
        if fail:
            with lock:
                failures.append([kind, i, fail])
        return None, None

    tasks = [(kind, i) for i in ids for kind in ("body", "alternateBody", "half", "head", "webHead")]

    def fetch(task):
        kind, i = task
        item, data = best(kind, i)
        if item:
            result[kind][str(i)] = item
        if item and kind == "webHead":
            with Image.open(io.BytesIO(data)) as im:
                rgba = im.convert("RGBA")
                pixels = rgba.tobytes()
                stream = io.BytesIO()
                options = {"icc_profile": im.info["icc_profile"]} if im.info.get("icc_profile") else {}
                rgba.save(stream, format="PNG", **options)
            png = stream.getvalue()
            with Image.open(io.BytesIO(png)) as im:
                if im.convert("RGBA").tobytes() != pixels:
                    raise ValueError("PNG display pixels differ")
            result["webHeadDisplay"][str(i)] = record(
                "webHeadDisplay",
                i,
                png,
                "",
                "lossless-webp-display",
                "png",
                sourceBlob=item["blob"],
                pixelSha256=hashlib.sha256(pixels).hexdigest(),
            )

    with concurrent.futures.ThreadPoolExecutor(max_workers=workers) as pool:
        for number, _ in enumerate(pool.map(fetch, tasks), 1):
            if number % 300 == 0:
                print(
                    "Part",
                    part,
                    number,
                    "/",
                    len(tasks),
                    "unavailable after network errors",
                    len(failures),
                    flush=True,
                )
    if failures:
        write(folder / f"{fragment}/transport.json.gz", failures)
    write(
        folder / f"{fragment}/receipts.json.gz",
        {"plan": hashlib.sha256(Path(plan_path).read_bytes()).hexdigest(), "files": result},
    )
    print(
        "Part",
        part,
        {k: len(v) for k, v in result.items()},
        "transport errors",
        len(failures),
        flush=True,
    )


def git(cwd, *args, **kwargs):
    return subprocess.run(["git", "-C", str(cwd), *args], check=True, **kwargs)


def repository_url(name):
    origin = os.environ.get("SEER_GITHUB_ORIGIN", "https://github.com")
    if origin not in ("https://github.com", "https://github.com:443"):
        raise ValueError("Use a GitHub HTTPS origin")
    return origin + "/" + name + ".git"


def publish_part(folder, part, mirror=False, core=False):
    prefix = f"{'mirrors' if mirror else 'parts'}/{part:02d}/"
    files = [p for p in (folder / prefix).rglob("*") if p.is_file()]
    marker = "core.json.gz" if core else "blobs.json.gz" if mirror else "receipts.json.gz"
    if not files or not (folder / prefix / marker).is_file():
        raise ValueError("Missing verified receipt")
    with tempfile.TemporaryDirectory() as temp:
        repo = Path(temp)
        git(repo, "init", "-q")
        git(repo, "remote", "add", "origin", repository_url(REPO))
        git(repo, "config", "remote.origin.promisor", "true")
        git(repo, "config", "remote.origin.partialclonefilter", "blob:none")
        if os.environ.get("GITHUB_ACTIONS"):
            git(repo, "config", "credential.helper", "!gh auth git-credential")
            git(repo, "config", "user.name", "github-actions[bot]")
            git(repo, "config", "user.email", "41898282+github-actions[bot]@users.noreply.github.com")
        else:
            git(repo, "config", "user.name", "SeerHandbook artwork sync")
            git(repo, "config", "user.email", "Silvera0218@users.noreply.github.com")
        paths = ("\n".join(p.resolve().as_posix() for p in files) + "\n").encode()
        hashes = (
            git(
                repo,
                "hash-object",
                "-w",
                "--no-filters",
                "--stdin-paths",
                input=paths,
                capture_output=True,
            )
            .stdout.decode()
            .splitlines()
        )
        if len(hashes) != len(files):
            raise ValueError("Git did not return every staged object")
        entries = [
            "100644 " + sha + "\t" + p.relative_to(folder).as_posix() for p, sha in zip(files, hashes)
        ]
        update = ("\n".join(entries) + "\n").encode()
        for attempt in range(24):
            git(
                repo,
                "fetch",
                "-q",
                "--filter=blob:none",
                "--depth=1",
                "--no-tags",
                "origin",
                "refs/heads/" + BRANCH,
            )
            base = git(repo, "rev-parse", "FETCH_HEAD", capture_output=True, text=True).stdout.strip()
            git(repo, "read-tree", base)
            git(repo, "update-index", "--index-info", input=update)
            # The base is the published branch and its blobs are already present
            # on GitHub. Only the newly staged files need local object data.
            tree = git(repo, "write-tree", "--missing-ok", capture_output=True, text=True).stdout.strip()
            if (
                tree
                == git(
                    repo, "rev-parse", base + "^{tree}", capture_output=True, text=True
                ).stdout.strip()
            ):
                return
            message = (
                "Verify official original pet artwork"
                if core
                else "Mirror exact upstream pet files" if mirror else "Archive original pet artwork"
            ) + f" part {part+1:02d}"
            commit = git(
                repo, "commit-tree", tree, "-p", base, "-m", message, capture_output=True, text=True
            ).stdout.strip()
            r = subprocess.run(
                [
                    "git",
                    "-C",
                    str(repo),
                    "-c",
                    "pack.window=0",
                    "-c",
                    "pack.threads=2",
                    "push",
                    "origin",
                    commit + ":refs/heads/" + BRANCH,
                ],
                capture_output=True,
                text=True,
            )
            if r.returncode == 0:
                return
            if attempt >= 23:
                raise RuntimeError(r.stderr[-1200:])
            time.sleep(min(45, 4 + attempt * 2 + part))


def publish_core(plan_path, stage_only=False):
    plan = read(plan_path)
    plan_hash = hashlib.sha256(Path(plan_path).read_bytes()).hexdigest()
    root = Path(plan_path).parent
    stage = root / "verified-core"
    local = local_audits(plan_path)
    if "body" not in local or "head" not in local:
        raise ValueError(
            "Run the body and head audits before publishing independent official game files"
        )
    skin = {
        f["blob"]: raw(REPO, plan["skinCommit"], f["path"])
        for rows in plan["skin"].values()
        for f in rows.values()
    }
    for part in [9, 10, 11] + [i for i in range(plan["parts"]) if i not in (9, 10, 11)]:
        prefix = f"parts/{part:02d}"
        records = {"body": {}, "head": {}}
        for kind in records:
            for i, meta in local[kind].items():
                if int(i) % plan["parts"] != part:
                    continue
                src = root / ("audit-" + kind) / (i + ".png")
                data = src.read_bytes()
                if digest(data) != meta["blob"] or hashlib.sha256(data).hexdigest() != meta["sha256"]:
                    raise ValueError("Local official capture differs: " + str(src))
                sha = meta["blob"]
                path = f"{prefix}/originals/{sha}.png"
                row = dict(
                    meta,
                    path=path,
                    sourceId=int(i),
                    source=WEB[kind].format(i),
                    evidence="gallery-native",
                )
                if sha in skin:
                    row["github"] = skin[sha]
                else:
                    dest = stage / path
                    if not dest.exists():
                        dest.parent.mkdir(parents=True, exist_ok=True)
                        try:
                            os.link(src, dest)
                        except OSError:
                            shutil.copyfile(src, dest)
                if plan["hashes"].get(sha) and plan["hashes"][sha] != row.get("github"):
                    row["sources"] = [plan["hashes"][sha]]
                records[kind][i] = row
        write(stage / prefix / "core.json.gz", {"plan": plan_hash, "files": records})
        if not stage_only:
            publish_part(stage, part, core=True)
        print(
            "Staged" if stage_only else "Published",
            "official PNG part",
            part,
            {k: len(v) for k, v in records.items()},
            flush=True,
        )


def stage_cards(plan_path):
    plan = read(plan_path)
    root = Path(plan_path).parent
    objects = root / "h5-card-objects"
    stage = root / "verified-core"
    cards = plan["inputs"]["half"]
    missing = {v["blob"]: v["github"] for v in cards.values() if not (objects / v["blob"]).is_file()}
    if missing:
        pinned_objects(missing, objects)
    earlier = {
        v["blob"]: raw(REPO, plan["skinCommit"], v["path"])
        for group in plan["skin"].values()
        for v in group.values()
    }
    plan_sha = hashlib.sha256(Path(plan_path).read_bytes()).hexdigest()
    for part in range(plan["parts"]):
        prefix = f"parts/{part:02d}"
        records = {}
        for i, original in cards.items():
            if int(i) % plan["parts"] != part:
                continue
            sha = original["blob"]
            file = objects / sha
            measured = image_receipt(file.read_bytes(), "png")
            if measured["blob"] != sha or measured["size"] != original["size"]:
                raise ValueError("Game card differs from the pinned H5 original")
            path = f"{prefix}/originals/{sha}.png"
            row = dict(
                measured,
                path=path,
                sourceId=int(i),
                source=original["github"],
                evidence="pinned-h5-card",
            )
            if sha in earlier:
                row["github"] = earlier[sha]
            else:
                destination = stage / path
                if not destination.exists():
                    destination.parent.mkdir(parents=True, exist_ok=True)
                    try:
                        os.link(file, destination)
                    except OSError:
                        shutil.copyfile(file, destination)
            records[i] = row
        write(stage / prefix / "cards.json.gz", {"plan": plan_sha, "files": {"half": records}})
    print("Staged", len(cards), "original H5 cards", flush=True)


def stage_secondary(plan_path, kind):
    """Retain pinned game originals and verified, pixel-identical webpage portrait variants."""
    plan = read(plan_path)
    root = Path(plan_path).parent
    stage = root / "verified-core"
    skin = {
        v["blob"]: raw(REPO, plan["skinCommit"], v["path"])
        for rows in plan["skin"].values()
        for v in rows.values()
    }
    plan_sha = hashlib.sha256(Path(plan_path).read_bytes()).hexdigest()
    if kind == "game":
        entries = plan["inputs"]["alternateBody"]
        cache = root / "unity-body-objects"
        missing = {v["blob"]: v["github"] for v in entries.values() if not (cache / v["blob"]).exists()}
        if missing:
            pinned_objects(missing, cache)
        candidates = {i: (cache / v["blob"], v) for i, v in entries.items()}
        for capture in (root / "audit-alternateBody").glob("*.png"):
            candidates[capture.stem] = capture, entries.get(capture.stem)
    else:
        cache = root / "audit-webHead"
        candidates = {p.stem: (p, None) for p in cache.glob("*.webp")}
    for part in range(plan["parts"]):
        prefix = f"parts/{part:02d}"
        records = {"alternateBody": {}} if kind == "game" else {"webHead": {}, "webHeadDisplay": {}}

        def add(group, i, data, suffix, source, evidence, **extras):
            record = image_receipt(data, suffix)
            sha = record["blob"]
            path = f"{prefix}/originals/{sha}.{suffix}"
            record.update(path=path, sourceId=int(i), source=source, evidence=evidence, **extras)
            if sha in skin:
                record["github"] = skin[sha]
            else:
                dest = stage / path
                if not dest.exists():
                    dest.parent.mkdir(parents=True, exist_ok=True)
                    dest.write_bytes(data)
            records[group][i] = record
            return record

        for i, (file, upstream) in candidates.items():
            if int(i) % plan["parts"] != part:
                continue
            data = file.read_bytes()
            if kind == "game":
                if file.parent.name == "audit-alternateBody":
                    item = add(
                        "alternateBody", i, data, "png", WEB["alternateBody"].format(i), "gallery-native"
                    )
                    if (
                        upstream
                        and upstream["blob"] == item["blob"]
                        and upstream["size"] == item["size"]
                    ):
                        item["sources"] = [upstream["github"]]
                else:
                    if len(data) != upstream["size"] or digest(data) != upstream["blob"]:
                        raise ValueError("Pinned Unity original differs")
                    add("alternateBody", i, data, "png", upstream["github"], "pinned-game-original")
            else:
                item = add("webHead", i, data, "webp", WEB["webHead"].format(i), "gallery-native")
                with Image.open(io.BytesIO(data)) as im:
                    rgba = im.convert("RGBA")
                    pixel_bytes = rgba.tobytes()
                    out = io.BytesIO()
                    profile = (
                        {"icc_profile": im.info["icc_profile"]} if im.info.get("icc_profile") else {}
                    )
                    rgba.save(out, format="PNG", **profile)
                png = out.getvalue()
                with Image.open(io.BytesIO(png)) as im:
                    if im.convert("RGBA").tobytes() != pixel_bytes:
                        raise ValueError("Compatibility pixels differ")
                add(
                    "webHeadDisplay",
                    i,
                    png,
                    "png",
                    "",
                    "lossless-webp-display",
                    sourceBlob=item["blob"],
                    pixelSha256=hashlib.sha256(pixel_bytes).hexdigest(),
                )
        write(stage / prefix / (kind + ".json.gz"), {"plan": plan_sha, "files": records})
    print("Staged", len(candidates), kind, "resources", flush=True)


def pinned_objects(candidates, out):
    by_repo = {}
    for sha, source in candidates.items():
        match = re.fullmatch(
            r"https://raw\.githubusercontent\.com/([^/]+/[^/]+)/([a-f0-9]{40})/(.+\.png)", source
        )
        if not match or match[1] not in (UNITY, H5):
            raise ValueError("Unexpected external original source")
        by_repo.setdefault((match[1], match[2]), {})[sha] = match[3]
    out.mkdir(parents=True, exist_ok=True)
    for (name, revision), objects in by_repo.items():
        with tempfile.TemporaryDirectory() as temp:
            git(temp, "init", "-q")
            git(temp, "remote", "add", "origin", repository_url(name))
            git(temp, "config", "remote.origin.promisor", "true")
            git(temp, "config", "remote.origin.partialclonefilter", "blob:none")
            git(temp, "fetch", "-q", "--filter=blob:none", "--no-tags", "--depth=1", "origin", revision)
            dirs = sorted({p.rsplit("/", 1)[0] for p in objects.values()})
            listing = git(
                temp, "ls-tree", "-r", revision, "--", *dirs, capture_output=True
            ).stdout.decode("utf8")
            checked = {
                path: attrs.split()[-1]
                for attrs, path in (r.split("\t", 1) for r in listing.splitlines())
            }
            if any(checked.get(path) != sha for sha, path in objects.items()):
                raise ValueError("Pinned upstream path and blob disagree")
            ids = sorted(objects)
            for offset in range(0, len(ids), 100):
                group = ids[offset : offset + 100]
                stdin = ("\n".join(group) + "\n").encode()
                git(
                    temp,
                    "-c",
                    "fetch.negotiationAlgorithm=noop",
                    "fetch",
                    "-q",
                    "--no-write-fetch-head",
                    "--no-tags",
                    "--stdin",
                    "origin",
                    input=stdin,
                )
                stream = io.BytesIO(
                    git(temp, "cat-file", "--batch", input=stdin, capture_output=True).stdout
                )
                for sha in group:
                    header = stream.readline().decode().split()
                    if len(header) != 3 or header[:2] != [sha, "blob"]:
                        raise ValueError("Git sent an unexpected object")
                    data = stream.read(int(header[2]))
                    stream.read(1)
                    if digest(data) != sha:
                        raise ValueError("Raw upstream object checksum differs")
                    (out / sha).write_bytes(data)
            print("Prefetched", len(objects), "pinned objects from", name, flush=True)


def mirror_sources(plan_path, folder, part):
    plan = read(plan_path)
    skin_blobs = {f["blob"] for rows in plan["skin"].values() for f in rows.values()}
    candidates = {}
    for rows in plan["inputs"].values():
        for i, v in rows.items():
            if int(i) % plan["parts"] == part and v["blob"] not in skin_blobs:
                candidates[v["blob"]] = plan["hashes"][v["blob"]]
    with tempfile.TemporaryDirectory() as temp:
        stash = Path(temp)
        pinned_objects(candidates, stash)
        target = f"parts/{part:02d}/receipts.json.gz"
        plan_sha = hashlib.sha256(Path(plan_path).read_bytes()).hexdigest()
        for attempt in range(140):
            current = git_api("git/ref/heads/" + BRANCH)["object"]["sha"]
            b = urlget(raw(REPO, current, target))
            if b is not None:
                seen = json.loads(gzip.decompress(b))
                if seen["plan"] == plan_sha:
                    break
            if attempt % 8 == 0:
                print("Waiting for gallery receipt", part, flush=True)
            time.sleep(45)
        else:
            raise RuntimeError("Primary gallery job did not publish this shard")
        requested = {}
        for rows in seen["files"].values():
            for f in rows.values():
                sha = f["blob"]
                if f.get("github") and sha not in skin_blobs:
                    requested[sha] = f
        missing = {sha: f["github"] for sha, f in requested.items() if not (stash / sha).exists()}
        if missing:
            pinned_objects(missing, stash)
        output = folder / f"mirrors/{part:02d}"
        out = output / "originals"
        out.mkdir(parents=True, exist_ok=True)
        receipts = {}
        for sha, f in requested.items():
            data = (stash / sha).read_bytes()
            meta = image_receipt(data, "png")
            if any(meta[k] != f[k] for k in meta):
                raise ValueError("Gallery and upstream original differ: " + sha)
            (out / (sha + ".png")).write_bytes(data)
            receipts[sha] = {"source": f["github"], "sha256": f["sha256"], "size": len(data)}
        write(output / "blobs.json.gz", receipts)
        print("Mirrored", len(receipts), "verified original objects", flush=True)


def snapshot_tree(ref):
    path = WORK / "trees" / (ref + ".json.gz")
    if not path.is_file():
        data = urlget("https://api.github.com/repos/" + REPO + "/git/trees/" + ref + "?recursive=1")
        if not data:
            raise ValueError("No tree for the published commit")
        tree = json.loads(data)
        if tree.get("truncated"):
            raise ValueError("Incomplete Git tree")
        write(path, {v["path"]: v for v in tree["tree"] if v["type"] == "blob"})
    return read(path)


def published_bytes(ref, path, sha):
    cache = WORK / "receipts" / sha
    cache.parent.mkdir(parents=True, exist_ok=True)
    if cache.exists() and digest(data := cache.read_bytes()) == sha:
        return data
    for url in (raw(REPO, ref, path), f"https://cdn.jsdelivr.net/gh/{REPO}@{ref}/{path}"):
        try:
            data = urlget(url)
        except (OSError, EOFError, http.client.IncompleteRead):
            continue
        if data and digest(data) == sha:
            cache.write_bytes(data)
            return data
    result = json.loads(urlget("https://api.github.com/repos/" + REPO + "/git/blobs/" + sha))
    data = base64.b64decode(result["content"])
    if digest(data) != sha:
        raise ValueError("Published Git blob differs: " + path)
    cache.write_bytes(data)
    return data


def local_audits(plan_path):
    result = {}
    plan_hash = hashlib.sha256(Path(plan_path).read_bytes()).hexdigest()
    for kind in WEB:
        path = Path(plan_path).parent / ("audit-" + kind) / "receipts.json.gz"
        if path.is_file():
            audit = read(path)
            if audit.get("plan", plan_hash) == plan_hash:
                result[kind] = audit["files"]
    return result


def checkout_web_heads(ref, folder):
    """Retrieve original WebP files in Git batches without repeating requests to the gallery."""
    if not re.fullmatch("[0-9a-f]{40}", ref):
        raise ValueError("Use an immutable pet snapshot")
    tree = snapshot_tree(ref)
    out = folder / "github-webHead"
    out.mkdir(parents=True, exist_ok=True)
    pending = {}
    count = 0
    for path, git_file in tree.items():
        if not path.startswith("parts/") or not path.endswith("/receipts.json.gz"):
            continue
        rows = json.loads(gzip.decompress(published_bytes(ref, path, git_file["sha"])))["files"][
            "webHead"
        ]
        for i, record in rows.items():
            count += 1
            target = out / (i + ".webp")
            for candidate in (target, folder / "audit-webHead" / (i + ".webp")):
                if candidate.is_file() and digest(data := candidate.read_bytes()) == record["blob"]:
                    if candidate != target:
                        target.write_bytes(data)
                    break
            else:
                pending.setdefault(record["blob"], []).append((target, record))
    if pending:
        db = folder / "github-portrait-objects"
        if not (db / ".git").exists():
            db.mkdir(parents=True, exist_ok=True)
            git(db, "init", "-q")
            git(db, "remote", "add", "origin", "https://github.com/" + REPO + ".git")
            git(db, "config", "remote.origin.promisor", "true")
            git(db, "config", "remote.origin.partialclonefilter", "blob:none")
        git(db, "fetch", "-q", "--filter=blob:none", "--no-tags", "--depth=1", "origin", ref)
        keys = sorted(pending)
        for start in range(0, len(keys), 100):
            batch = keys[start : start + 100]
            request = ("\n".join(batch) + "\n").encode()
            git(
                db,
                "-c",
                "fetch.negotiationAlgorithm=noop",
                "fetch",
                "-q",
                "--no-tags",
                "--no-write-fetch-head",
                "--stdin",
                "origin",
                input=request,
            )
            stream = io.BytesIO(
                git(db, "cat-file", "--batch", input=request, capture_output=True).stdout
            )
            for sha in batch:
                header = stream.readline().decode().split()
                if len(header) != 3 or header[:2] != [sha, "blob"]:
                    raise ValueError("Unexpected portrait Git object")
                data = stream.read(int(header[2]))
                stream.read(1)
                meta = image_receipt(data, "webp")
                for target, recorded in pending[sha]:
                    if any(meta[key] != recorded[key] for key in meta):
                        raise ValueError("Published portrait bytes differ")
                    target.write_bytes(data)
    print(count, "verified GitHub website portraits in", out, flush=True)


def repair_downloads(plan_path):
    """Recheck transient source errors from a separate connection and append verified bytes."""
    plan = read(plan_path)
    skin = {
        f["blob"]: raw(REPO, plan["skinCommit"], f["path"])
        for group in plan["skin"].values()
        for f in group.values()
    }
    ref = git_api("git/ref/heads/" + BRANCH)["object"]["sha"]
    tree = snapshot_tree(ref)
    changes = {}
    repaired, absent, unresolved = [], [], []
    local = local_audits(plan_path)
    for part in range(plan["parts"]):
        folder = f"parts/{part:02d}"
        issues_path = folder + "/transport.json.gz"
        receipt_path = folder + "/receipts.json.gz"
        if receipt_path not in tree:
            continue
        issues = (
            json.loads(gzip.decompress(published_bytes(ref, issues_path, tree[issues_path]["sha"])))
            if issues_path in tree
            else []
        )
        receipt = json.loads(
            gzip.decompress(published_bytes(ref, receipt_path, tree[receipt_path]["sha"]))
        )
        keys = {(kind, ident) for kind, ident, _ in issues}
        for kind, audited in local.items():
            for ident, local_file in audited.items():
                number = int(ident)
                if number % plan["parts"] != part or (kind, number) in keys:
                    continue
                current = receipt["files"][kind].get(ident, {})
                if current.get("blob") != local_file["blob"]:
                    issues.append(
                        [kind, number, [[WEB[kind].format(ident), "Independent capture differs"]]]
                    )
        if not issues:
            continue
        remaining = []

        def install(kind, i, data, suffix, source, evidence, **extra):
            file = image_receipt(data, suffix)
            sha = file["blob"]
            path = f"{folder}/originals/{sha}.{suffix}"
            file.update(path=path, source=source, sourceId=i, evidence=evidence, **extra)
            if sha in skin:
                file["github"] = skin[sha]
                # The known-hash map may also list an external snapshot of this same object.
                file["sources"] = [plan["hashes"][sha]] if plan["hashes"].get(sha) != skin[sha] else []
            else:
                if path not in tree:
                    changes[path] = data
                if sha in plan["hashes"]:
                    file["sources"] = [plan["hashes"][sha]]
            receipt["files"][kind][str(i)] = file
            return file

        for kind, i, errors in issues:
            suffix = "webp" if kind == "webHead" else "png"
            source = WEB[kind].format(i) if kind in WEB else plan["inputs"]["half"][str(i)]["github"]
            file = WORK / ("audit-" + kind) / (str(i) + "." + suffix)
            try:
                data = file.read_bytes() if file.is_file() else urlget(source)
                evidence = "pinned-h5-card" if kind == "half" else "gallery-native"
                if data is None and kind in ("head", "alternateBody"):
                    for origin in ("head", "h5head") if kind == "head" else ("alternateBody",):
                        backup = plan["inputs"][origin].get(str(i))
                        if not backup:
                            continue
                        candidate = urlget(backup["github"])
                        if candidate is not None:
                            if digest(candidate) != backup["blob"]:
                                raise ValueError("Pinned fallback original differs")
                            data, source, evidence = candidate, backup["github"], "pinned-game-original"
                            break
                if data is None:
                    absent.append([kind, i])
                    continue
                if kind == "half" and digest(data) != plan["inputs"]["half"][str(i)]["blob"]:
                    raise ValueError("Pinned card differs")
                item = install(kind, i, data, suffix, source, evidence)
                if kind == "webHead":
                    with Image.open(io.BytesIO(data)) as im:
                        rgba = im.convert("RGBA")
                        output = io.BytesIO()
                        kwargs = (
                            {"icc_profile": im.info["icc_profile"]} if im.info.get("icc_profile") else {}
                        )
                        rgba.save(output, format="PNG", **kwargs)
                        pixels = rgba.tobytes()
                    png = output.getvalue()
                    with Image.open(io.BytesIO(png)) as im:
                        if im.convert("RGBA").tobytes() != pixels:
                            raise ValueError("Lossless compatibility pixels differ")
                    install(
                        "webHeadDisplay",
                        i,
                        png,
                        "png",
                        "",
                        "lossless-webp-display",
                        sourceBlob=item["blob"],
                        pixelSha256=hashlib.sha256(pixels).hexdigest(),
                    )
                repaired.append([kind, i])
            except (OSError, EOFError, ValueError, http.client.IncompleteRead) as exc:
                remaining.append([kind, i, errors])
                unresolved.append([kind, i, str(exc)])
        if len(remaining) != len(issues):
            changes[issues_path] = gzip.compress(encode(remaining), mtime=0)
            changes[receipt_path] = gzip.compress(encode(receipt), mtime=0)
    if changes:
        update_branch(changes, "Recover original gallery files after transient source failures")
    print(
        "Corrected source files",
        repaired,
        "confirmed missing",
        absent,
        "still unavailable",
        unresolved,
        flush=True,
    )


def finish(plan_path, ref, output, baseline=False, local=None):
    if not re.fullmatch("[0-9a-f]{40}", ref):
        raise ValueError("Expected immutable Git commit")
    plan = read(plan_path)
    skin_locations = {
        v["blob"]: raw(REPO, plan["skinCommit"], v["path"])
        for rows in plan["skin"].values()
        for v in rows.values()
    }
    if local:
        tree = {}
        for file in local.rglob("*"):
            if file.is_file():
                sha = file.stem if file.parent.name == "originals" else digest(file.read_bytes())
                tree[file.relative_to(local).as_posix()] = {"sha": sha, "size": file.stat().st_size}
    else:
        tree = snapshot_tree(ref)
    by_kind = {k: {} for k in GROUPS}
    transport = []
    for p in range(plan["parts"]):
        folder = f"parts/{p:02d}"
        staged_complete = all(
            folder + "/" + name + ".json.gz" in tree for name in ("core", "cards", "game", "web")
        )
        if not staged_complete and (baseline or folder + "/receipts.json.gz" not in tree):
            raise ValueError("Missing verified source receipts in " + folder)
        for suffix in ("receipts", "core", "cards", "game", "web", "transport"):
            path = f"parts/{p:02d}/{suffix}.json.gz"
            if path not in tree:
                continue
            data = (
                (local / path).read_bytes() if local else published_bytes(ref, path, tree[path]["sha"])
            )
            values = json.loads(gzip.decompress(data))
            if suffix == "transport":
                transport += values
                continue
            if values["plan"] != hashlib.sha256(Path(plan_path).read_bytes()).hexdigest():
                raise ValueError("Shard used a different job plan")
            for kind, rows in values["files"].items():
                for i, file in rows.items():
                    previous = by_kind[kind].get(i)
                    if previous:
                        if suffix == "game" and file["evidence"] != "gallery-native":
                            # Keep a separately observed community PNG whenever available.
                            continue
                        if suffix not in ("core", "cards", "web", "game"):
                            raise ValueError("Duplicate shard key")
                        # PNG compressor builds can differ across Windows/Linux while reproducing
                        # the exact RGBA pixels of one immutable, original WebP. Native files
                        # still require byte equality.
                        identity = (
                            ("sourceBlob", "pixelSha256", "width", "height")
                            if kind == "webHeadDisplay"
                            else ("blob", "sha256", "width", "height", "size")
                        )
                        if (
                            previous["evidence"] != "pinned-game-original"
                            or file["evidence"] != "gallery-native"
                        ):
                            for key in identity:
                                if previous[key] != file[key]:
                                    raise ValueError(f"Cloud and local captures disagree for {kind}/{i}")
                    loc = file.get("github")
                    if loc:
                        if loc not in (
                            plan["hashes"].get(file["blob"]),
                            skin_locations.get(file["blob"]),
                        ):
                            raise ValueError("Unknown external Git object")
                    else:
                        published = tree[file["path"]]
                        if published["sha"] != file["blob"] or published["size"] != file["size"]:
                            raise ValueError("Published file differs")
                    by_kind[kind][i] = file
    compared = {}
    source_audits = {}
    audits = local_audits(plan_path)
    for kind in WEB:
        folder = Path(plan_path).parent / ("audit-" + kind)
        ext = ".webp" if kind == "webHead" else ".png"
        audit_path = folder / "receipts.json.gz"
        complete = kind in audits
        if not complete and folder.is_dir():
            audits[kind] = {
                p.stem: image_receipt(p.read_bytes(), ext[1:]) for p in folder.glob("*" + ext)
            }
        source_audits[kind] = {
            "completedPass": complete,
            "verifiedResponses": len(audits.get(kind, {})),
            "confirmed404": sum(1 for _ in folder.glob("*.404")),
            "failedRequests": read(audit_path).get("transport", []) if complete else None,
        }
    for kind, records in audits.items():
        checked = 0
        for i, local_file in records.items():
            item = by_kind[kind].get(i)
            if (
                baseline
                and kind in ("webHead", "alternateBody")
                and (item is None or (kind == "alternateBody" and item["blob"] != local_file["blob"]))
            ):
                continue
            if item is None or any(
                item[k] != local_file[k] for k in ("blob", "sha256", "size", "width", "height")
            ):
                raise ValueError(
                    f"Independent gallery capture differs for {kind}/{i}; repair the snapshot"
                )
            if item["evidence"] != "gallery-native":
                item["sources"] = list(dict.fromkeys(item.get("sources", []) + [item["source"]]))
                item["source"] = WEB[kind].format(i)
                item["evidence"] = "gallery-native"
            checked += 1
        compared[kind] = checked
    mirrors = {
        v["sha"]: (p, v["size"])
        for p, v in tree.items()
        if p.startswith(("parts/", "mirrors/")) and "/originals/" in p
    }
    earlier = skin_locations
    all_files = {k: {} for k in GROUPS}
    missing = {k: [] for k in GROUPS}
    for i, row in plan["rows"].items():
        for kind in GROUPS:
            selected = None
            relation = None
            for source_id in [int(i)] if row["skin"] else row["ids"]:
                candidate = str(source_id)
                file_id = (
                    SWAPS.get(source_id, source_id) if kind in ("body", "alternateBody") else source_id
                )
                skin_source = plan["skin"].get(kind, {}).get(candidate)
                if skin_source:
                    selected = dict(
                        skin_source,
                        github=raw(REPO, plan["skinCommit"], skin_source["path"]),
                        evidence="verified-skin-snapshot",
                    )
                    if selected.get("sourceId") != int(i):
                        relation = "shared"
                else:
                    physical = by_kind[kind].get(str(file_id))
                    if physical:
                        selected = dict(physical)
                    elif kind == "body" and str(file_id) in by_kind["alternateBody"]:
                        selected = dict(
                            by_kind["alternateBody"][str(file_id)], variantSource="alternateBody"
                        )
                    if selected:
                        if source_id == int(i) + 10000 and source_id in row["ids"][:2]:
                            relation = "renumbered"
                        elif source_id != int(i):
                            relation = "shared"
                        elif file_id != source_id:
                            relation = "swapped"
                if selected:
                    break
            if selected:
                if (
                    kind == "alternateBody"
                    and all_files["body"].get(i, {}).get("blob") == selected["blob"]
                ):
                    continue
                if selected.get("github"):
                    previous = selected["github"]
                    sha = selected["blob"]
                    if sha in earlier:
                        selected["github"] = earlier[sha]
                        selected["path"] = selected["github"].split("/", 6)[6]
                    elif sha in mirrors and mirrors[sha][1] == selected["size"]:
                        selected["path"] = mirrors[sha][0]
                        del selected["github"]
                    elif baseline and previous.startswith(
                        "https://raw.githubusercontent.com/" + REPO + "/"
                    ):
                        selected["path"] = previous.split("/", 6)[6]
                    else:
                        raise ValueError("An upstream asset has not been mirrored: " + sha)
                    if previous != selected.get("github") and not previous.startswith(
                        "https://raw.githubusercontent.com/" + REPO + "/"
                    ):
                        selected["sources"] = list(
                            dict.fromkeys(selected.get("sources", []) + [previous])
                        )
                if relation:
                    selected["relation"] = relation
                selected["shared"] = relation == "shared"
                all_files[kind][i] = selected
            else:
                missing[kind].append(int(i))
    book = [i for i, row in plan["rows"].items() if row["book"]]
    doc = {
        "version": 1,
        "commit": ref,
        "configCommit": CONFIG,
        "files": all_files,
        "missing": missing,
        "transportErrors": transport,
        "independentNativeFiles": compared,
        "websiteAudit": source_audits,
        "bookCoverage": {
            kind: {
                "available": sum(i in files for i in book),
                "evidence": dict(Counter(files[i]["evidence"] for i in book if i in files)),
            }
            for kind, files in all_files.items()
        },
        "captureState": "local-preview" if local else "integration" if baseline else "verified",
        "label": "Monster gallery originals",
    }
    write(output, doc)
    print(
        "All",
        {k: len(v) for k, v in all_files.items()},
        "Book",
        {k: sum(i in v for i in book) for k, v in all_files.items()},
        "network errors",
        len(transport),
    )


WORKFLOW = """name: Mirror original pet art
on:
  push:
    branches: [pet-originals]
    paths: [plan.json.gz]
  workflow_dispatch:
permissions:
  contents: read
jobs:
  archive:
    permissions:
      contents: write
    runs-on: ubuntu-latest
    timeout-minutes: 120
    strategy:
      fail-fast: false
      max-parallel: 8
      matrix:
        part: [0,1,2,3,4,5,6,7,8,9,10,11]
    steps:
      - uses: actions/checkout@11bd71901bbe5b1630ceea73d27597364c9af683
        with:
          persist-credentials: false
          sparse-checkout: |
            tools
            plan.json.gz
          sparse-checkout-cone-mode: false
      - name: Install image reader
        run: python -m pip install --quiet Pillow==13.0.0
      - name: Read original files and record source SHA-256
        env:
          PART: ${{ matrix.part }}
        run: python tools/sync_pet_originals.py worker --part "$PART" --jobs 7 --plan plan.json.gz --folder "$RUNNER_TEMP/pets"
      - name: Upload verified objects as a bounded Git pack
        env:
          GH_TOKEN: ${{ github.token }}
          PART: ${{ matrix.part }}
        run: python tools/sync_pet_originals.py publish-part --part "$PART" --folder "$RUNNER_TEMP/pets"
"""

MIRROR_WORKFLOW = (
    WORKFLOW.replace("Mirror original pet art", "Mirror matching upstream originals")
    .replace("paths: [plan.json.gz]", "paths: [mirror-plan.txt]")
    .replace("max-parallel: 8", "max-parallel: 6")
    .replace(
        "Read original files and record source SHA-256",
        "Read pinned game blobs and match gallery receipts",
    )
    .replace(
        'PART: ${{ matrix.part }}\n        run: python tools/sync_pet_originals.py worker --part "$PART" --jobs 7',
        'PART: ${{ matrix.part }}\n          GH_TOKEN: ${{ github.token }}\n        run: python tools/sync_pet_originals.py mirror --part "$PART"',
    )
    .replace("sync_pet_originals.py publish-part", "sync_pet_originals.py publish-mirrors")
)


def git_api(path, payload=None, method=None):
    token = os.environ["GH_TOKEN"]
    request = urllib.request.Request(
        "https://api.github.com/repos/" + REPO + "/" + path,
        data=None if payload is None else json.dumps(payload).encode(),
        method=method,
        headers={
            "Authorization": "Bearer " + token,
            "User-Agent": "SeerHandbook-OriginalArt",
            "Accept": "application/vnd.github+json",
        },
    )
    for attempt in range(5):
        try:
            with urllib.request.urlopen(request, timeout=80) as response:
                body = response.read()
                return json.loads(body) if body else None
        except urllib.error.HTTPError as exc:
            if exc.code not in (408, 429, 500, 502, 503, 504) or attempt == 4:
                raise
            time.sleep(max(1, int(exc.headers.get("Retry-After", 2**attempt))))
        except (OSError, EOFError, http.client.IncompleteRead):
            if attempt == 4:
                raise
            time.sleep(2**attempt)


def update_branch(files, message):
    entries = []
    for path, data in files.items():
        sha = git_api("git/blobs", {"encoding": "base64", "content": base64.b64encode(data).decode()})[
            "sha"
        ]
        if sha != digest(data):
            raise ValueError("Published file hash differs: " + path)
        entries.append({"path": path, "mode": "100644", "type": "blob", "sha": sha})
    for attempt in range(10):
        tip = git_api("git/ref/heads/" + BRANCH)["object"]["sha"]
        tree = git_api("git/commits/" + tip)["tree"]["sha"]
        target = git_api("git/trees", {"base_tree": tree, "tree": entries})["sha"]
        commit = git_api("git/commits", {"message": message, "parents": [tip], "tree": target})["sha"]
        try:
            git_api("git/refs/heads/" + BRANCH, {"sha": commit, "force": False}, "PATCH")
            return commit
        except urllib.error.HTTPError as error:
            if error.code not in (409, 422) or attempt == 9:
                raise
            time.sleep(3 + attempt)


def seed(plan, mirror=False):
    try:
        base = git_api("git/ref/heads/" + BRANCH)["object"]["sha"]
    except urllib.error.HTTPError as ex:
        if ex.code != 404:
            raise
        base = None
    entries = []
    marker = hashlib.sha256(plan.read_bytes()).hexdigest().encode() + b"\n"
    files = [("tools/sync_pet_originals.py", Path(__file__).read_bytes())]
    if mirror:
        if not base:
            raise ValueError("Original capture has not been started")
        files.extend(
            [("mirror-plan.txt", marker), (".github/workflows/mirror.yml", MIRROR_WORKFLOW.encode())]
        )
    else:
        files.extend(
            [("plan.json.gz", plan.read_bytes()), (".github/workflows/originals.yml", WORKFLOW.encode())]
        )
    for path, data in files:
        sha = git_api("git/blobs", {"encoding": "base64", "content": base64.b64encode(data).decode()})[
            "sha"
        ]
        if sha != digest(data):
            raise ValueError("Published input hash differs")
        entries.append({"path": path, "mode": "100644", "type": "blob", "sha": sha})
    update = {"tree": entries}
    if base:
        update["base_tree"] = git_api("git/commits/" + base)["tree"]["sha"]
    tree = git_api("git/trees", update)["sha"]
    sha = git_api(
        "git/commits",
        {
            "message": "Prepare pinned sources for original monster artwork",
            "parents": [base] if base else [],
            "tree": tree,
        },
    )["sha"]
    if base:
        git_api("git/refs/heads/" + BRANCH, {"sha": sha, "force": False}, "PATCH")
    else:
        git_api("git/refs", {"ref": "refs/heads/" + BRANCH, "sha": sha})
    print("Prepared pet-originals", sha, flush=True)


def archive_index(index_path):
    doc = read(index_path)
    base = git_api("git/ref/heads/" + BRANCH)["object"]["sha"]
    if doc["commit"] != base:
        raise ValueError("Asset branch advanced after index verification")
    entries = []
    for path, data in (
        ("index.json.gz", gzip.compress(encode(doc), mtime=0)),
        ("tools/sync_pet_originals.py", Path(__file__).read_bytes()),
        ("tools/publish_pet_parts.py", Path(__file__).with_name("publish_pet_parts.py").read_bytes()),
    ):
        sha = git_api("git/blobs", {"encoding": "base64", "content": base64.b64encode(data).decode()})[
            "sha"
        ]
        if sha != digest(data):
            raise ValueError("Index upload checksum differs")
        entries.append({"path": path, "mode": "100644", "type": "blob", "sha": sha})
    old_tree = git_api("git/commits/" + base)["tree"]["sha"]
    tree = git_api("git/trees", {"base_tree": old_tree, "tree": entries})["sha"]
    commit = git_api(
        "git/commits",
        {"message": "Publish verified monster original-art index", "parents": [base], "tree": tree},
    )["sha"]
    git_api("git/refs/heads/" + BRANCH, {"sha": commit, "force": False}, "PATCH")
    print("Pet snapshot index", commit, "images", base, flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "command",
        choices=[
            "prepare",
            "seed",
            "seed-mirrors",
            "worker",
            "audit",
            "mirror",
            "publish-part",
            "publish-mirrors",
            "publish-core",
            "stage-core",
            "stage-cards",
            "stage-game",
            "stage-web",
            "repair",
            "checkout-web-heads",
            "finish",
            "preview",
            "archive-index",
        ],
    )
    parser.add_argument("--folder", type=Path, default=WORK)
    parser.add_argument("--plan", type=Path, default=WORK / "plan.json.gz")
    parser.add_argument("--part", type=int)
    parser.add_argument("--group", choices=WEB, default="webHead")
    parser.add_argument("--jobs", type=int, default=8)
    parser.add_argument("--ref")
    parser.add_argument("--baseline", action="store_true")
    parser.add_argument("--output", type=Path, default=ROOT / "data/art/pet-originals.json")
    arg = parser.parse_args()
    if arg.command == "prepare":
        prepare(arg.folder)
    elif arg.command == "seed":
        seed(arg.plan)
    elif arg.command == "seed-mirrors":
        seed(arg.plan, True)
    elif arg.command == "worker":
        worker(arg.plan, arg.folder, arg.part, arg.jobs)
    elif arg.command == "audit":
        audit_gallery(arg.plan, arg.folder, arg.group, arg.jobs)
    elif arg.command == "publish-part":
        publish_part(arg.folder, arg.part)
    elif arg.command == "publish-core":
        publish_core(arg.plan)
    elif arg.command == "stage-core":
        publish_core(arg.plan, True)
    elif arg.command == "stage-cards":
        stage_cards(arg.plan)
    elif arg.command == "stage-game":
        stage_secondary(arg.plan, "game")
    elif arg.command == "stage-web":
        stage_secondary(arg.plan, "web")
    elif arg.command == "mirror":
        mirror_sources(arg.plan, arg.folder, arg.part)
    elif arg.command == "publish-mirrors":
        publish_part(arg.folder, arg.part, True)
    elif arg.command == "repair":
        repair_downloads(arg.plan)
    elif arg.command == "checkout-web-heads":
        checkout_web_heads(arg.ref, arg.folder)
    elif arg.command == "archive-index":
        archive_index(arg.output)
    elif arg.command == "preview":
        finish(
            arg.plan,
            arg.ref,
            arg.folder / "preview-manifest.json",
            True,
            local=arg.folder / "verified-core",
        )
    else:
        finish(arg.plan, arg.ref, arg.output, arg.baseline)
