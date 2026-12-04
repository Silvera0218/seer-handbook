"""Capture original files from the skin catalogue and verify a published Git snapshot.

capture uses the catalogue website's PNG artwork and WebP portraits, official
PNG portraits and the H5 client's original PNG cards. Original bytes are only
read. webHeadDisplay contains separate lossless PNG decodes for Windows.
verify compares every recorded source fingerprint against the GitHub tree.
An existing work directory resumes captured files. For a new source snapshot,
start in an empty work directory.
"""
import argparse
import base64
import concurrent.futures
import gzip
import hashlib
import http.client
import io
import json
import os
import re
import threading
import time
import urllib.error
import urllib.request
import zipfile
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
PUBLIC_REPO = "Silvera0218/seer-handbook"
UNITY_REPO = "SeerAPI/seer-unity-assets"
UNITY_REF = "9492f351c9170d7b27b142d02d30c76311376ea4"
H5_REPO = "DawnNights/seerh5"
H5_REF = "761439b5dbd67532d3aaba41b3f0dc14475d092e"
CONFIG_REF = "701e7d111cfb890acba261106237b49919617270"
ENDPOINTS = {
    "body": "https://img.yuyuqaq.cn/seer-pet/body/{}.png",
    "head": "https://newseer.61.com/web/monster/head/{}.png",
    "webHead": "https://img.yuyuqaq.cn/seer-pet/head/{}.webp",
}
EXTENSIONS = {"body": "png", "head": "png", "half": "png", "webHead": "webp", "webHeadDisplay": "png"}
# The skin page corrects six swapped filenames. Only a source ID can be
# remapped, never a catalogue row or an unrelated skin.
BODY_FILE_IDS = {3490:3492, 3492:3490, 1290:1288, 1288:1290, 1287:1289, 1289:1287}


def blob_id(data):
    return hashlib.sha1(b"blob " + str(len(data)).encode("ascii") + b"\0" + data).hexdigest()


def read(path):
    return json.loads(path.read_bytes())


def write(path, data):
    path.parent.mkdir(parents=True, exist_ok=True)
    content = (json.dumps(data, ensure_ascii=False, separators=(",", ":")) + "\n").encode("utf8")
    tmp = path.with_name(path.name + ".tmp")
    tmp.write_bytes(content)
    tmp.replace(path)


def get(url):
    headers = {"User-Agent": "SeerHandbook-Catalogue", "Accept-Encoding": "identity"}
    if url.startswith("https://api.github.com/") and os.environ.get("GH_TOKEN"):
        headers["Authorization"] = "Bearer " + os.environ["GH_TOKEN"]
        headers["Accept-Encoding"] = "gzip"
    for attempt in range(4):
        try:
            with urllib.request.urlopen(urllib.request.Request(url, headers=headers), timeout=30) as response:
                data = response.read(32 * 1024 * 1024 + 1)
                if len(data) > 32 * 1024 * 1024:
                    raise ValueError("Unexpected file size: " + url)
                if response.headers.get("Content-Encoding") == "gzip":
                    data = gzip.decompress(data)
                return data
        except urllib.error.HTTPError as err:
            if err.code == 404:
                return None
            if err.code not in (408, 429, 500, 502, 503, 504) or attempt == 3:
                raise
            time.sleep(min(60, int(err.headers.get("Retry-After", 2 ** attempt))))
        except (OSError, EOFError, http.client.IncompleteRead):
            if attempt == 3:
                raise
            time.sleep(1 + attempt)


def git_tree(cache, repo, ref, folder, recursive=False):
    spec = ref + (":" + folder if folder else "")
    path = cache / (ref + "-" + (folder.replace("/", "_") or "root") + ".json")
    if not path.is_file():
        url = f"https://api.github.com/repos/{repo}/git/trees/{spec}" + ("?recursive=1" if recursive else "")
        data = get(url)
        if not data:
            raise ValueError("Missing Git tree: " + url)
        write(path, json.loads(data))
    tree = read(path)
    if tree.get("truncated"):
        raise ValueError("Incomplete Git inventory for " + spec)
    return {entry["path"]: entry for entry in tree["tree"] if entry["type"] == "blob"}


def confirmed_source_trees(cache):
    dirs = [(UNITY_REPO, UNITY_REF, "newseer/assets/art/ui/assets/pet/body"),
            (UNITY_REPO, UNITY_REF, "newseer/assets/art/ui/assets/pet/head"),
            (H5_REPO, H5_REF, "pet/head"), (H5_REPO, H5_REF, "pet/half"),
            (H5_REPO, H5_REF, "fightResource/pet")]
    by_blob, cards = {}, {}
    for repo, ref, folder in dirs:
        for name, item in git_tree(cache,repo,ref,folder).items():
            if not name.endswith(".png"):
                continue
            loc = {"repo":repo, "ref":ref, "path":folder + "/" + name}
            by_blob.setdefault(item["sha"], loc)
            if folder == "pet/half" and name[:-4].isdigit():
                cards[int(name[:-4])] = (loc, item)
    return by_blob, cards


def image_info(data, extension):
    with Image.open(io.BytesIO(data)) as im:
        expected = "PNG" if extension == "png" else "WEBP"
        if im.format != expected or min(im.size) < 4:
            raise ValueError("Unexpected " + str(im.format) + " for " + extension)
        size = im.size
        im.verify()
    return size


def capture(args):
    work = args.work.resolve()
    http = (getattr(args, "http_cache", None) or work / "source").resolve()
    http.mkdir(parents=True, exist_ok=True)
    config = ROOT / "build/art-cache" / (CONFIG_REF + "-monsters.json")
    if not config.exists():
        url = f"https://raw.githubusercontent.com/SeerAPI/config-sources/{CONFIG_REF}/unity/monsters.json"
        write(config, json.loads(get(url)))
    mons = read(config)["monsters"]["monster"]
    aliases = {m["id"]: m["real_id"] for m in mons if m.get("real_id")}
    skins = read(ROOT / "data/gallery/skins.json")
    groups = {k:{} for k in EXTENSIONS}
    errors, misses = [], []
    locks = [threading.Lock() for _ in range(271)]
    by_blob, cards = confirmed_source_trees(ROOT / "build/art-cache")
    evidence, blobs = {}, work / "files"
    blobs.mkdir(parents=True, exist_ok=True)

    def original(kind, ident):
        suffix = EXTENSIONS[kind]
        directory = http / kind
        directory.mkdir(exist_ok=True)
        path = directory / f"{ident}.{suffix}"
        empty = directory / f"{ident}.404"
        with locks[hash((kind, ident)) % len(locks)]:
            if path.is_file():
                return path.read_bytes()
            if empty.is_file():
                return None
            data = get(ENDPOINTS[kind].format(ident))
            if data is None:
                empty.touch();return None
            image_info(data, suffix)
            tmp = path.with_name(path.name + ".tmp")
            tmp.write_bytes(data);tmp.replace(path)
            return data

    def one(task):
        kind, row = task
        art = row["art"]
        source_id, visited = art, set()
        while source_id and source_id not in visited:
            visited.add(source_id)
            file_id = BODY_FILE_IDS.get(source_id, source_id) if kind == "body" else source_id
            data = original(kind, file_id)
            if data is not None:
                break
            source_id = aliases.get(source_id)
        else:
            return kind, art, None, None
        w,h = image_info(data, EXTENSIONS[kind])
        file_path = f"{kind}/{art}.{EXTENSIONS[kind]}"
        sha = blob_id(data)
        item = {"path":file_path, "blob":sha, "sha256":hashlib.sha256(data).hexdigest(), "size":len(data),
                "width":w,"height":h,"source":ENDPOINTS[kind].format(file_id),"sourceId":file_id}
        if sha not in by_blob:
            dest=blobs / sha
            if not dest.exists():
                dest.write_bytes(data)
        display = None
        if kind == "webHead":
            with Image.open(io.BytesIO(data)) as im:
                rgba = im.convert("RGBA")
                pix = rgba.tobytes()
                buf = io.BytesIO()
                kwargs = {"icc_profile":im.info["icc_profile"]} if im.info.get("icc_profile") else {}
                rgba.save(buf, format="PNG", **kwargs)
                png = buf.getvalue()
            with Image.open(io.BytesIO(png)) as im:
                assert im.size == (w,h) and im.convert("RGBA").tobytes() == pix
            digest = blob_id(png)
            (blobs / digest).write_bytes(png)
            display = {"path":f"webHeadDisplay/{art}.png", "blob":digest, "size":len(png),"width":w,"height":h,
                       "sha256":hashlib.sha256(png).hexdigest(),"sourceBlob":sha,
                       "pixelSha256":hashlib.sha256(pix).hexdigest(),"sourceId":file_id,"source":""}
        return kind, art, item, display

    tasks=[(k,s) for s in skins for k in ENDPOINTS]
    with concurrent.futures.ThreadPoolExecutor(max_workers=args.jobs) as pool:
        jobs={pool.submit(one,t):t for t in tasks}
        for n, job in enumerate(concurrent.futures.as_completed(jobs),1):
            try:
                kind, art, item, display=job.result()
                if item is None:
                    misses.append((kind,art))
                else:
                    groups[kind][str(art)]=item
                    if item["blob"] in by_blob:
                        evidence[item["blob"]]=by_blob[item["blob"]]
                    if display:
                        groups["webHeadDisplay"][str(art)]=display
            except Exception as exc:
                kind,row=jobs[job]
                errors.append((kind,row["art"],str(exc)))
            if n % 150 == 0:
                print("Captured",n,"/",len(tasks),"unavailable",len(misses),"errors",len(errors),flush=True)
    if errors:
        write(work/"errors.json",errors)
        raise RuntimeError(f"{len(errors)} source reads failed (see errors.json); successful reads are cached")
    (work/"errors.json").unlink(missing_ok=True)
    for row in skins:
        art = row["art"]
        if art not in cards:
            raise ValueError(f"Missing card for skin {row['id']}")
        loc, git = cards[art]
        sha=git["sha"];evidence[sha]=loc
        groups["half"][str(art)]={"path":f"half/{art}.png","blob":sha,"size":git["size"],"sourceId":art,
                                  "source":f'https://raw.githubusercontent.com/{loc["repo"]}/{loc["ref"]}/{loc["path"]}'}
    if set(str(s["art"]) for s in skins) != set(groups["half"]):
        raise ValueError("Skin coverage mismatch")
    groups={k:dict(sorted(v.items(),key=lambda e:int(e[0]))) for k,v in groups.items()}
    doc={"version":1,"files":groups,"missing":sorted(misses),"configCommit":CONFIG_REF}
    write(work/"capture.json",doc);write(work/"git-sources.json",evidence)
    print({k:len(v) for k,v in groups.items()},"source blobs",len(evidence),"local MiB",
          round(sum(f.stat().st_size for f in blobs.iterdir())/1024**2,1),flush=True)


def icons(args):
    """Build offline list thumbnails from the already verified portrait bytes."""
    from portrait_icons import thumbnail
    capture = read(args.work / "capture.json")
    rows = capture["files"]["webHeadDisplay"]
    web_heads = capture["files"]["webHead"]
    expected = {str(s["art"]) for s in read(ROOT / "data/gallery/skins.json")}
    if set(rows) != expected or set(web_heads) != expected:
        raise ValueError("All catalogue portraits must be captured before building offline icons")
    output = args.output or ROOT / "assets/skin-icons.zip"
    output.parent.mkdir(parents=True, exist_ok=True)
    temporary = output.with_name(output.name + ".tmp")
    http_cache = args.http_cache or args.work / "source"
    with zipfile.ZipFile(temporary, "w", compression=zipfile.ZIP_STORED) as z:
        for art in sorted(expected, key=int):
            display = rows[art]
            web = web_heads[art]
            if display["sourceBlob"] != web["blob"]:
                raise ValueError("The display PNG belongs to a different portrait: " + art)
            path = args.work / "files" / display["blob"]
            source = display
            if not path.is_file():
                path = http_cache / "webHead" / f'{web["sourceId"]}.webp'
                source = web
            data = path.read_bytes()
            if blob_id(data) != source["blob"] or hashlib.sha256(data).hexdigest() != source["sha256"]:
                raise ValueError("Cached portrait differs from the verified source: " + art)
            with Image.open(io.BytesIO(data)) as im:
                rgba = im.convert("RGBA")
                if rgba.size != (display["width"], display["height"]):
                    raise ValueError("Unexpected portrait dimensions: " + art)
                if hashlib.sha256(rgba.tobytes()).hexdigest() != display["pixelSha256"]:
                    raise ValueError("Portrait pixels differ: " + art)
                data = thumbnail(rgba)
            z.writestr(zipfile.ZipInfo(art + ".png"), data)
    with zipfile.ZipFile(temporary) as z:
        if z.testzip() is not None or set(z.namelist()) != {art + ".png" for art in expected}:
            raise ValueError("Invalid offline icon archive")
        for name in z.namelist():
            with z.open(name) as entry:
                header = entry.read(26)
                if (int.from_bytes(header[16:20], "big") != 80 or int.from_bytes(header[20:24], "big") != 80
                        or header[24:26] != bytes((8, 6))):
                    raise ValueError("Expected an 80 x 80 full-colour RGBA PNG: " + name)
    temporary.replace(output)
    print(f"{len(expected)} verified offline icons, {output.stat().st_size:,} bytes: {output}")


def verify(args):
    if not re.fullmatch("[0-9a-f]{40}",args.ref or ""):
        raise ValueError("verify requires --ref <full Git SHA>")
    capture = read(args.work / "capture.json")
    skin_ids = {str(s["art"]) for s in read(ROOT / "data/gallery/skins.json")}
    missing = {(kind, str(art)) for kind, art in capture["missing"]}
    for kind in ("body", "half", "head", "webHead"):
        expected = skin_ids - {art for group, art in missing if group == kind}
        if set(capture["files"][kind]) != expected:
            raise ValueError("Incomplete capture for " + kind)
    if set(capture["files"]["webHeadDisplay"]) != set(capture["files"]["webHead"]):
        raise ValueError("Windows PNG does not cover every website portrait")
    tree=git_tree(args.work/"trees", PUBLIC_REPO, args.ref, "", recursive=True)
    expected_paths = {entry["path"] for rows in capture["files"].values() for entry in rows.values()}
    published_paths = {p for p in tree if p.split("/", 1)[0] in EXTENSIONS}
    if expected_paths != published_paths:
        raise ValueError("Published files differ from the exact capture inventory")
    sha=tree["checksums.json"]["sha"]
    receipt=get(f"https://api.github.com/repos/{PUBLIC_REPO}/git/blobs/{sha}")
    if not receipt:
        raise ValueError("Missing file checksum receipts")
    data=base64.b64decode(json.loads(receipt)["content"])
    if blob_id(data)!=sha:
        raise ValueError("Invalid file checksum receipts")
    fingerprints=json.loads(data)
    for group, rows in capture["files"].items():
        for art, item in rows.items():
            obj=tree[item["path"]]
            if obj["sha"] != item["blob"] or obj["size"] != item["size"]:
                raise ValueError("Published asset differs: "+item["path"])
            if group=="webHeadDisplay":
                web=capture["files"]["webHead"][art]
                if (item["sourceBlob"]!=web["blob"] or item["width"]!=web["width"]
                        or item["height"]!=web["height"] or not re.fullmatch("[0-9a-f]{64}",item["pixelSha256"])):
                    raise ValueError("Unverified Windows display copy: "+art)
                item.setdefault("source","")
            rec=fingerprints[item["blob"]]
            for field in ("width","height","sha256"):
                if field in item and item[field]!=rec[field]:
                    raise ValueError("Published checksum or dimensions differ: "+item["path"])
                item[field]=rec[field]
    capture["commit"]=args.ref
    capture["groups"]={
        "body":"Original PNG requested by the skin detail page",
        "head":"Original official game PNG portrait",
        "half":"Original H5 game card PNG",
        "webHead":"Original WebP requested by the skin list page",
        "webHeadDisplay":"Separate lossless RGBA-to-PNG decode of webHead for Windows",
    }
    write(ROOT/"data/art/skin-originals.json",capture)
    print("Checked published tree",args.ref,{g:len(v) for g,v in capture["files"].items()})


if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action",choices=["capture","verify","icons"])
    parser.add_argument("--work",type=Path,default=ROOT/"build/skin-originals")
    parser.add_argument("--jobs",type=int,default=6)
    parser.add_argument("--http-cache",type=Path,help="Reuse validated HTTP downloads across capture runs")
    parser.add_argument("--ref")
    parser.add_argument("--output",type=Path,help="Output ZIP for the icons command")
    opts=parser.parse_args()
    {"capture":capture, "verify":verify, "icons":icons}[opts.action](opts)
