"""Stage and publish the byte-preserving skin asset snapshot.

Run sync_skin_originals.py capture first. Stage writes a self-contained Git
branch seed into an empty directory. Its one-shot GitHub job imports exact,
pinned upstream Git blobs; it can also be run locally with the materialize
command. The Windows program does not need these build tools.
"""
import argparse
import base64
import collections
import gzip
import hashlib
import io
import json
import os
from pathlib import Path
import re
import shutil
import struct
import subprocess
import tempfile
import urllib.request
import zipfile

ALLOWED_REPOSITORIES = {"DawnNights/seerh5", "SeerAPI/seer-unity-assets"}
GROUPS = {"body", "head", "webHead", "half", "webHeadDisplay"}
PNG_SIGNATURE = b"\x89PNG\r\n\x1a\n"


def sha_blob(data):
    return hashlib.sha1(b"blob " + str(len(data)).encode() + b"\0" + data).hexdigest()


def read(path):
    return json.loads(path.read_bytes())


def git(cwd, *cmd, **kwargs):
    return subprocess.run(["git", "-C", str(cwd), *cmd],check=True,**kwargs)


def check_entry(group, art, item):
    ext = "webp" if group == "webHead" else "png"
    if group not in GROUPS or not re.fullmatch("[0-9]+",art) or item["path"] != f"{group}/{art}.{ext}":
        raise ValueError("Invalid asset key")
    if not re.fullmatch("[0-9a-f]{40}",item["blob"]):
        raise ValueError("Invalid Git blob")


def verify_bytes(item, data):
    if len(data) != item["size"] or sha_blob(data) != item["blob"]:
        raise ValueError("Git hash or size mismatch: " + item["path"])
    sha256 = hashlib.sha256(data).hexdigest()
    if item.get("sha256") and item["sha256"] != sha256:
        raise ValueError("Source SHA-256 mismatch: " + item["path"])
    if item["path"].endswith(".png"):
        if data[:8] != PNG_SIGNATURE or data[12:16] != b'IHDR':
            raise ValueError("Not a PNG: " + item["path"])
        width,height = struct.unpack(">II",data[16:24])
        if item.get("width",width) != width or item.get("height",height) != height:
            raise ValueError("Dimensions differ: " + item["path"])
        return {"width":width,"height":height,"sha256":sha256}
    elif data[:4] != b"RIFF" or data[8:12] != b"WEBP":
        raise ValueError("Not a WebP: " + item["path"])
    return {"width":item["width"],"height":item["height"],"sha256":sha256}


def stage(work, dest):
    doc = read(work/"capture.json")
    sources = read(work/"git-sources.json")
    if dest.exists() and any(dest.iterdir()):
        raise ValueError("Stage into a fresh directory")
    dest.mkdir(parents=True, exist_ok=True)
    for group, rows in doc["files"].items():
        (dest/group).mkdir(exist_ok=True)
        for art, item in rows.items():
            check_entry(group,art,item)
            if item["blob"] in sources:
                continue
            data=(work/"files"/item["blob"]).read_bytes()
            verify_bytes(item,data)
            (dest/item["path"]).write_bytes(data)
    plan={"capture":doc,"upstream":sources}
    (dest/"sources.json.gz").write_bytes(gzip.compress(json.dumps(plan,separators=(",",":")).encode(),mtime=0))
    (dest/".gitattributes").write_text("*.png -text\n*.webp -text\n*.gz -text\n",encoding="utf8")
    pipeline=dest/".github/workflows"
    pipeline.mkdir(parents=True)
    shutil.copyfile(__file__,dest/"publish_snapshot.py")
    (pipeline/"build.yml").write_text(WORKFLOW,encoding="utf8")
    print("Staged byte-preserving inputs at",dest,flush=True)


def read_source_blobs(repo, ref, objects, temp, dest, files, cards):
    if repo not in ALLOWED_REPOSITORIES or not re.fullmatch("[0-9a-f]{40}",ref):
        raise ValueError("Unknown upstream")
    storage=temp/repo.split("/")[0]
    storage.mkdir()
    git(storage,"init","-q")
    git(storage,"remote","add","origin","https://github.com/"+repo+".git")
    git(storage,"config","remote.origin.promisor","true")
    git(storage,"config","remote.origin.partialclonefilter","blob:none")
    git(storage,"fetch","--quiet","--depth=1","--filter=blob:none","--no-tags","origin",ref)
    folders=sorted({p.rsplit("/",1)[0] for p in objects.values()})
    output=git(storage,"ls-tree","-r",ref,"--",*folders,capture_output=True).stdout
    source_paths={}
    for line in output.decode("utf8").splitlines():
        attributes,path=line.split("\t",1)
        source_paths[path]=attributes.split(" ")[2]
    if any(source_paths.get(path)!=sha for sha,path in objects.items()):
        raise ValueError("Upstream file path and Git blob no longer agree")
    shas=sorted(objects)
    for start in range(0,len(shas),120):
        group=shas[start:start+120]
        stdin=("\n".join(group)+"\n").encode()
        git(storage,"-c","fetch.negotiationAlgorithm=noop","fetch","--quiet","--no-tags",
            "--no-write-fetch-head","--stdin","origin",input=stdin)
        result=git(storage,"cat-file","--batch",input=stdin,capture_output=True)
        stream=io.BytesIO(result.stdout)
        for sha in group:
            header=stream.readline().decode().split()
            if len(header)!=3 or header[:2]!=[sha,"blob"]:
                raise ValueError("Invalid Git blob: " + sha)
            data=stream.read(int(header[2]));stream.read(1)
            for item in files[sha]:
                metadata=verify_bytes(item,data)
                if metadata is not None:
                    cards[sha]=metadata
                path=dest/item["path"];path.parent.mkdir(exist_ok=True)
                path.write_bytes(data)
        if start%600==0:print(repo,start+len(group),"/",len(shas),flush=True)


def receive_staged_files(dest, plan):
    """Unpack byte-verified transfers submitted through the GitHub Git Data API."""
    transit=dest/"transit.json"
    if not transit.is_file():
        return
    files=collections.defaultdict(list)
    for group,rows in plan["capture"]["files"].items():
        for art,item in rows.items():
            check_entry(group,art,item)
            files[item["blob"]].append(item)
    for chunk in read(transit)["chunks"]:
        sha=chunk["blob"]
        if not re.fullmatch("[0-9a-f]{40}",sha):
            raise ValueError("Invalid transit blob")
        url=f"https://api.github.com/repos/Silvera0218/seer-handbook/git/blobs/{sha}"
        headers={"User-Agent":"SeerHandbook-Originals","Accept":"application/vnd.github+json"}
        if os.environ.get("GH_TOKEN"):
            headers["Authorization"]="Bearer "+os.environ["GH_TOKEN"]
        with urllib.request.urlopen(urllib.request.Request(url,headers=headers),timeout=90) as r:
            packed=base64.b64decode(json.load(r)["content"])
        if sha_blob(packed)!=sha:
            raise ValueError("Transfer archive checksum differs")
        with zipfile.ZipFile(io.BytesIO(packed)) as z:
            if set(z.namelist())!=set(chunk["files"]):
                raise ValueError("Unexpected transfer archive contents")
            for member in chunk["files"]:
                data=z.read(member)
                if member not in files or sha_blob(data)!=member:
                    raise ValueError("Invalid transfer member")
                for item in files[member]:
                    verify_bytes(item,data)
                    target=dest/item["path"];target.parent.mkdir(exist_ok=True)
                    target.write_bytes(data)
    transit.unlink()


def materialize(dest):
    plan=json.loads(gzip.decompress((dest/"sources.json.gz").read_bytes()))
    receive_staged_files(dest,plan)
    files=collections.defaultdict(list)
    cards={}
    seen=set()
    for group,rows in plan["capture"]["files"].items():
        for art,item in rows.items():
            check_entry(group,art,item)
            files[item["blob"]].append(item)
            path=dest/item["path"]
            if path.is_file():
                data=path.read_bytes()
                if sha_blob(data)==item["blob"]:
                    metadata=verify_bytes(item,data)
                    if metadata is not None:
                        cards[item["blob"]]=metadata
                    seen.add(item["path"])
                    continue
            if item["blob"] not in plan["upstream"]:
                raise ValueError("Missing stage input: "+item["path"])
    groups=collections.defaultdict(dict)
    for sha,loc in plan["upstream"].items():
        if sha not in files:
            raise ValueError("Unreferenced source object")
        if any(item["path"] not in seen for item in files[sha]):
            groups[(loc["repo"],loc["ref"])][sha]=loc["path"]
    with tempfile.TemporaryDirectory() as temp:
        for (repo,ref),objects in groups.items():
            read_source_blobs(repo,ref,objects,Path(temp),dest,files,cards)
    (dest/"checksums.json").write_text(json.dumps(cards,sort_keys=True,separators=(",",":"))+"\n",encoding="utf8")
    card_fingerprints={item["blob"]:cards[item["blob"]] for item in plan["capture"]["files"]["half"].values()}
    (dest/"cards.json").write_text(json.dumps(card_fingerprints,sort_keys=True,separators=(",",":"))+"\n",encoding="utf8")
    total=sum(len(v) for v in plan["capture"]["files"].values())
    print("Verified",total,"files against source hashes",flush=True)


WORKFLOW = """name: Publish original skin artwork
on:
  push:
    branches: [skin-originals]
    paths: [sources.json.gz]
permissions:
  contents: read
jobs:
  original-files:
    runs-on: ubuntu-latest
    timeout-minutes: 75
    permissions:
      contents: write
    steps:
      - uses: actions/checkout@11bd71901bbe5b1630ceea73d27597364c9af683
        with:
          persist-credentials: false
      - name: Materialize and verify original Git blobs
        env:
          GH_TOKEN: ${{ github.token }}
        run: python publish_snapshot.py materialize
      - name: Publish original files
        env:
          GH_TOKEN: ${{ github.token }}
        run: |
          git config user.name 'github-actions[bot]'
          git config user.email '41898282+github-actions[bot]@users.noreply.github.com'
          git config pack.threads 2
          git config pack.window 0
          git add -A -- .
          git diff --cached --quiet && exit 0
          git commit --quiet -m 'Publish original skin files with verified source fingerprints'
          git -c credential.helper='!gh auth git-credential' push origin HEAD:refs/heads/skin-originals
"""


if __name__=="__main__":
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("action",choices=["stage","materialize"])
    p.add_argument("--work",type=Path,default=Path("build/skin-originals"))
    p.add_argument("--dest",type=Path)
    a=p.parse_args()
    if a.action=="stage":
        stage(a.work,a.dest or a.work/"branch")
    else:
        materialize((a.dest or Path.cwd()).resolve())
