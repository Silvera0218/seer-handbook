"""Index original art by inspecting the PNG blobs present in immutable GitHub trees.

Run after sync_gallery.py and the equipment import. Set GH_TOKEN only if the
public GitHub API rate limit is too low. By default this reproduces the
published snapshot. Pass --plan build/art-plan.json to generate the original
source list for mirror_art.py. After publishing a new artwork snapshot, pass
its full Git commit SHA via --mirror-ref.
"""
import argparse
import gzip
import json
import os
import re
import sqlite3
import urllib.parse
import urllib.request
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
UNITY_REPO = "SeerAPI/seer-unity-assets"
UNITY_COMMIT = "9492f351c9170d7b27b142d02d30c76311376ea4"
H5_REPO = "DawnNights/seerh5"
H5_COMMIT = "761439b5dbd67532d3aaba41b3f0dc14475d092e"
CONFIG_COMMIT = "701e7d111cfb890acba261106237b49919617270"
OWNER_REPO = "Silvera0218/seer-handbook"
MIRROR_COMMIT = "e6c827e9d81e7267b91e1cf10bf155f73847e201"
ASSETS = "newseer/assets/art/ui/assets"
DIRECTORIES = {
    "body": [(UNITY_REPO, UNITY_COMMIT, ASSETS + "/pet/body")],
    "head": [(UNITY_REPO, UNITY_COMMIT, ASSETS + "/pet/head"), (H5_REPO, H5_COMMIT, "pet/head")],
    "suit": [(UNITY_REPO, UNITY_COMMIT, ASSETS + "/item/cloth/suiticon")],
    "cloth": [(UNITY_REPO, UNITY_COMMIT, ASSETS + "/item/cloth/prev"),
              (UNITY_REPO, UNITY_COMMIT, ASSETS + "/item/cloth/icon")],
    "mark": [(UNITY_REPO, UNITY_COMMIT, ASSETS + "/countermark/icon")],
}


def read(path):
    return json.loads(path.read_bytes())


def save(path, data):
    path.parent.mkdir(parents=True, exist_ok=True)
    # One line per ID keeps future snapshot diffs readable.
    path.write_text(json.dumps(data, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")


def fetch(cache, filename, url):
    target = cache / filename
    if not target.exists():
        headers = {"User-Agent": "SeerHandbook-ArtIndex", "Accept-Encoding": "gzip"}
        if urllib.parse.urlsplit(url).hostname == "api.github.com" and os.environ.get("GH_TOKEN"):
            headers["Authorization"] = "Bearer " + os.environ["GH_TOKEN"]
        request = urllib.request.Request(url, headers=headers)
        with urllib.request.urlopen(request, timeout=90) as response:
            content = response.read()
            if response.headers.get("Content-Encoding") == "gzip":
                content = gzip.decompress(content)
        json.loads(content)
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(content)
    return read(target)


def tree_blobs(cache, repo, ref, path, recursive=False):
    spec = ref + (":" + path if path else "")
    url = f"https://api.github.com/repos/{repo}/git/trees/{spec}"
    if recursive:
        url += "?recursive=1"
    filename = ref + "-" + (path.replace("/", "_") or "root") + ".json"
    tree = fetch(cache, filename, url)
    if tree.get("truncated") or "tree" not in tree:
        raise ValueError(f"Incomplete Git tree: {repo}@{spec}")
    return [entry["path"] for entry in tree["tree"] if entry["type"] == "blob" and entry.get("size", 0) > 32]


def raw(repo, ref, path):
    return f"https://raw.githubusercontent.com/{repo}/{ref}/{path}"


def wanted_ids(cache):
    monsters = fetch(cache, CONFIG_COMMIT + "-monsters.json",
                     raw("SeerAPI/config-sources", CONFIG_COMMIT, "unity/monsters.json"))
    with sqlite3.connect((ROOT / "data/pets.db").as_uri() + "?mode=ro", uri=True) as db:
        aliases = dict(db.execute("select ID, RealId from pets"))
        listed = {i for i, in db.execute("select distinct ID from pets where isBook = 1")}
    extra = read(ROOT / "data/gallery/pets-extra.json")
    catalogue_ids = set(aliases) | {p["ID"] for p in extra}
    listed.update(p["ID"] for p in extra if p["isBook"])
    aliases.update({p["id"]: p.get("real_id", 0) for p in monsters["monsters"]["monster"]})
    gallery = read(ROOT / "data/gallery/skins.json")
    skins = {s["art"] for s in gallery}
    pets = catalogue_ids | skins
    wants = {"body": pets, "head": pets}
    for kind, name in (("suit", "suits"), ("cloth", "parts"), ("mark", "marks")):
        wants[kind] = {row["id"] for row in read(ROOT / "data/equipment" / (name + ".json"))}
    return wants, aliases, skins, listed


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--cache", type=Path, default=ROOT / "build/art-cache")
    parser.add_argument("--mirror-ref", default=MIRROR_COMMIT,
                        help="Pinned Git commit with <kind>/<resource-id>.png paths")
    parser.add_argument("--plan", type=Path, help="Write source locations for a new artwork snapshot")
    args = parser.parse_args()
    wants, aliases, skins, listed = wanted_ids(args.cache)
    mirror = {}
    if args.mirror_ref:
        if not re.fullmatch("[0-9a-f]{40}", args.mirror_ref):
            parser.error("--mirror-ref must be a full Git commit SHA")
        for path in tree_blobs(args.cache, OWNER_REPO, args.mirror_ref, "", recursive=True):
            match = re.fullmatch(r"(body|head|half|suit|cloth|mark)/(\d+)\.png", path)
            if match:
                kind, value = match.groups()
                mirror[kind, int(value)] = raw(OWNER_REPO, args.mirror_ref, path)
    images, missing, sources, plan = {}, {}, {}, {}
    for kind, ids in wants.items():
        found = {}
        for repo, commit, folder in DIRECTORIES[kind]:
            paths = tree_blobs(args.cache, repo, commit, folder)
            for p in paths:
                if re.fullmatch(r"\d+\.png", p):
                    found.setdefault(int(p[:-4]), raw(repo, commit, folder + "/" + p))
        images[kind], missing[kind], plan[kind] = {}, [], {}
        for ident in sorted(ids):
            origin_id = ident
            visited = set()
            while (kind in ("body", "head") and origin_id not in found
                   and (kind, origin_id) not in mirror and aliases.get(origin_id)
                   and origin_id not in visited):
                visited.add(origin_id)
                origin_id = aliases[origin_id]
            url = mirror.get((kind, ident)) or mirror.get((kind, origin_id)) or found.get(origin_id)
            if url:
                images[kind][ident] = url
            else:
                missing[kind].append(ident)
            if origin_id in found:
                plan[kind][origin_id] = found[origin_id]
            else:
                plan[kind][origin_id] = None
        sources[kind] = {"available": len(images[kind]), "requested": len(ids),
                         "distinctImages": len(set(images[kind].values())), "missing": missing[kind]}
    # Some event skins have no independent battle artwork but do have an
    # original portrait card, which the UI labels separately from a body PNG.
    card_folder = "pet/half"
    card_files = set(tree_blobs(args.cache, H5_REPO, H5_COMMIT, card_folder))
    cards = {i: raw(H5_REPO, H5_COMMIT, f"{card_folder}/{i}.png")
             for i in missing["body"] if f"{i}.png" in card_files}
    images["half"] = {i: mirror.get(("half", i), url) for i, url in cards.items()}
    plan["half"] = cards
    sources["half"] = {"available": len(cards), "scope": "Indexed portrait cards for records without body artwork"}
    skin_count = len(skins & set(images["body"]))
    target = ROOT / "data/art"
    save(target / "index.json", {"version": 1, "images": images})
    save(target / "coverage.json", {
        "mirrorCommit": args.mirror_ref,
        "upstream": {UNITY_REPO: UNITY_COMMIT, H5_REPO: H5_COMMIT, "SeerAPI/config-sources": CONFIG_COMMIT},
        "images": sources,
        "listedPetBodies": {"available": len(listed & set(images["body"])), "requested": len(listed)},
        "skinAppearances": {"available": len(skins & (set(images["body"]) | set(cards))), "requested": len(skins)},
        "skinBodies": {"available": skin_count, "requested": len(skins),
                       "missing": sorted(skins - set(images["body"]))},
    })
    if args.plan:
        save(args.plan, plan)
    print({k: len(v) for k, v in images.items()}, "skin bodies", skin_count, "/", len(skins))


if __name__ == "__main__":
    main()
