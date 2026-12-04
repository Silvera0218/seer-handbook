"""Build the monster gallery's original-art index. Requires Python 3.10+ and Pillow.

prepare writes a self-contained job plan from the installed game catalogue and
the pinned public Git inventories. worker reads the two gallery PNGs, both
portraits and original H5 cards. Equal Git blobs reuse their immutable source.
Only new bytes are stored in this repository. finish verifies published receipt
files and Git tree objects before writing data/art/pet-originals.json.

Per image: path is relative to the pet snapshot unless github names a different
immutable GitHub raw URL. source is the observed origin. sources are fallback
HTTPS URLs for the exact expected blob. The lookup key is the catalogue ID.
sourceId is the physical resource ID, including website swaps and RealId aliases.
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
from pathlib import Path
import re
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
SWAPS = {3490:3492,3492:3490,1290:1288,1288:1290,1287:1289,1289:1287}
GROUPS = ("body", "alternateBody", "half", "head", "webHead", "webHeadDisplay")
BRANCH = "pet-originals"
PARTS = 12
WEB = {"body":"https://newseer.61.com/web/monster//body/{}.png",
       "alternateBody":"https://img.yuyuqaq.cn/seer-pet/body/{}.png",
       "webHead":"https://img.yuyuqaq.cn/seer-pet/head/{}.webp",
       "head":"https://newseer.61.com/web/monster//head/{}.png"}
GIT_DIRS = {"alternateBody":(UNITY,UNITY_SHA,"newseer/assets/art/ui/assets/pet/body"),
            "head":(UNITY,UNITY_SHA,"newseer/assets/art/ui/assets/pet/head"),
            "half":(H5,H5_SHA,"pet/half"),"h5head":(H5,H5_SHA,"pet/head")}
ROOT = Path(__file__).resolve().parents[1]
WORK = ROOT / "build/pet-originals"


def raw(repo, sha, path):
    return f"https://raw.githubusercontent.com/{repo}/{sha}/{path}"


def read(path):
    data = Path(path).read_bytes()
    return json.loads(gzip.decompress(data) if str(path).endswith(".gz") else data)


def encode(doc):
    return (json.dumps(doc,ensure_ascii=False,sort_keys=True,separators=(",",":"))+"\n").encode()


def write(path, doc):
    path = Path(path); path.parent.mkdir(parents=True,exist_ok=True)
    data = encode(doc)
    new = path.with_suffix(path.suffix+".tmp")
    new.write_bytes(gzip.compress(data,mtime=0) if path.suffix==".gz" else data)
    new.replace(path)


def digest(data):
    return hashlib.sha1(b"blob "+str(len(data)).encode()+b"\0"+data).hexdigest()


def urlget(url, timeout=22):
    headers = {"User-Agent":"SeerHandbook-OriginalArt/1", "Accept-Encoding":"identity"}
    if url.startswith("https://api.github.com/") and os.getenv("GH_TOKEN"):
        headers["Authorization"] = "Bearer "+os.environ["GH_TOKEN"]
        headers["Accept-Encoding"] = "gzip"
    for attempt in range(3):
        try:
            with urllib.request.urlopen(urllib.request.Request(url,headers=headers), timeout=timeout) as r:
                b = r.read()
                return gzip.decompress(b) if r.headers.get("Content-Encoding")=="gzip" else b
        except urllib.error.HTTPError as e:
            if e.code==404: return None
            if e.code not in (408,429,500,502,503,504) or attempt==2: raise
            time.sleep(min(90,int(e.headers.get("Retry-After",2**attempt))))
        except (OSError,EOFError,http.client.IncompleteRead):
            if attempt==2: raise
            time.sleep(attempt+1)


def prepare(out):
    from sync_skin_originals import git_tree, get
    out.mkdir(parents=True,exist_ok=True)
    cache = ROOT/"build/art-cache"
    config = cache/(CONFIG+"-monsters.json")
    if not config.exists(): write(config,json.loads(get(raw("SeerAPI/config-sources",CONFIG,"unity/monsters.json"))))
    game = {r["id"]:r for r in read(config)["monsters"]["monster"]}
    with sqlite3.connect(ROOT/"data/pets.db") as con:
        pets = {i:(n,a,bool(b)) for i,n,a,b in con.execute("SELECT ID, Name, RealId, isBook FROM pets")}
    for r in read(ROOT/"data/gallery/pets-extra.json"):
        pets[r["ID"]] = (r["Name"],r.get("RealId") or 0,bool(r["isBook"]))
    skin = read(ROOT/"data/art/skin-originals.json")
    skin_ids = {r["art"] for r in read(ROOT/"data/gallery/skins.json")}
    ids = set(game)|set(pets)|skin_ids
    rows = {}
    for i in sorted(ids):
        row=game.get(i,{})
        name,legacy_alias,book=pets.get(i,("",0,False))
        chain=[i]
        # Older APK builds use the 5xxx IDs for some challenge variants. Their
        # current 15xxx rows are accepted only when the game name also matches.
        newer=game.get(i+10000)
        if not row and name and newer and newer["def_name"].strip()==name.strip():
            chain.append(i+10000);row=newer
        alias=row.get("real_id") or legacy_alias
        while alias and alias not in chain:
            chain.append(alias);alias=game.get(alias,{}).get("real_id")
        rows[str(i)]={"ids":chain,"book":book,"skin":i in skin_ids}
    raw_ids = sorted({i for r in rows.values() if not r["skin"] for i in r["ids"] if i not in skin_ids})
    inputs={}; hashes={}
    for group,(repo,ref,folder) in GIT_DIRS.items():
        files=git_tree(cache,repo,ref,folder)
        local={}
        for i in raw_ids:
            e=files.get(str(i)+".png")
            if not e:continue
            loc = raw(repo,ref,folder+"/"+str(i)+".png")
            local[str(i)]={"blob":e["sha"],"size":e["size"],"github":loc}
            hashes.setdefault(e["sha"],loc)
        inputs[group]=local
    for group, records in skin["files"].items():
        for v in records.values():
            hashes.setdefault(v["blob"],raw(REPO,skin["commit"],v["path"]))
    plan={"schema":1,"config":CONFIG,"parts":PARTS,"rows":rows,"ids":raw_ids,"inputs":inputs,
          "hashes":hashes,"skinCommit":skin["commit"],"skin":skin["files"]}
    write(out/"plan.json.gz",plan)
    print("Lookups",len(rows),"book",sum(r["book"] for r in rows.values()),"skin",len(skin_ids),
          "physical lookup IDs",len(raw_ids),flush=True)


def image_receipt(data, suffix):
    with Image.open(io.BytesIO(data)) as im:
        if im.format!=("WEBP" if suffix=="webp" else "PNG") or min(im.size)<4:
            raise ValueError("Invalid image format or dimensions")
        width,height=im.size
        if "A" in im.getbands() and not im.getchannel("A").getbbox(): raise ValueError("Empty image canvas")
        im.load()
    return {"blob":digest(data),"sha256":hashlib.sha256(data).hexdigest(),"width":width,"height":height,"size":len(data)}


def worker(plan_path,folder,part,workers):
    plan=read(plan_path)
    fragment=f"parts/{part:02d}"
    result={k:{} for k in GROUPS}
    failures=[]; hashes=plan["hashes"]; lock=threading.Lock()
    ids=[i for i in plan["ids"] if i%plan["parts"]==part]
    def record(kind,i,data,source,evidence,suffix,**additional):
        receipt=image_receipt(data,suffix)
        sha=receipt["blob"]
        path=f"{fragment}/originals/{sha}.{suffix}"
        github=hashes.get(sha)
        if not github:
            dest=folder/path
            with lock:
                if not dest.exists():
                    dest.parent.mkdir(parents=True,exist_ok=True);dest.write_bytes(data)
        receipt.update(path=path,sourceId=i,source=source,evidence=evidence,**additional)
        if github: receipt["github"]=github
        return receipt
    def best(kind,i):
        s=str(i)
        preferred=plan["inputs"].get(kind,{}).get(s)
        if kind=="half" and not preferred: return None,None
        url=WEB[kind].format(i) if kind in WEB else preferred["github"]
        if kind=="half": candidates=[(url,preferred,"pinned-h5-card")]
        else:
            candidates=[(url,None,"gallery-native")]
            if kind in ("alternateBody","head") and preferred:
                candidates.append((preferred["github"],preferred,"pinned-game-original"))
            if kind=="head" and s in plan["inputs"]["h5head"]:
                other=plan["inputs"]["h5head"][s];candidates.append((other["github"],other,"pinned-game-original"))
        fail=[]
        for address,expected,evidence in candidates:
            try:
                data=urlget(address)
                if data is None: continue
                if expected and (digest(data)!=expected["blob"] or len(data)!=expected["size"]):
                    raise ValueError("Pinned Git checksum mismatch: "+address)
                suffix="webp" if kind=="webHead" else "png"
                receipt=record(kind,i,data,address,evidence,suffix)
                if expected and expected["github"]!=receipt.get("github"):receipt["sources"]=[expected["github"]]
                return receipt,data
            except (OSError,EOFError,http.client.IncompleteRead,ValueError) as err:
                fail.append([address,str(err)])
        if fail:
            with lock:failures.append([kind,i,fail])
        return None,None
    tasks=[(kind,i) for i in ids for kind in ("body","alternateBody","half","head","webHead")]
    def fetch(task):
        kind,i=task
        item,data=best(kind,i)
        if item:result[kind][str(i)]=item
        if item and kind=="webHead":
            with Image.open(io.BytesIO(data)) as im:
                rgba=im.convert("RGBA"); pixels=rgba.tobytes(); stream=io.BytesIO()
                options={"icc_profile":im.info["icc_profile"]} if im.info.get("icc_profile") else {}
                rgba.save(stream,format="PNG",**options)
            png=stream.getvalue()
            with Image.open(io.BytesIO(png)) as im:
                if im.convert("RGBA").tobytes()!=pixels: raise ValueError("PNG display pixels differ")
            result["webHeadDisplay"][str(i)]=record("webHeadDisplay",i,png,"","lossless-webp-display","png",
                sourceBlob=item["blob"],pixelSha256=hashlib.sha256(pixels).hexdigest())
    with concurrent.futures.ThreadPoolExecutor(max_workers=workers) as pool:
        for number,_ in enumerate(pool.map(fetch,tasks),1):
            if number%300==0:print("Part",part,number,"/",len(tasks),"unavailable after network errors",len(failures),flush=True)
    if failures:
        write(folder/f"{fragment}/transport.json.gz",failures)
    write(folder/f"{fragment}/receipts.json.gz",{"plan":hashlib.sha256(Path(plan_path).read_bytes()).hexdigest(),"files":result})
    print("Part",part,{k:len(v) for k,v in result.items()},"transport errors",len(failures),flush=True)


def git(cwd,*args,**kwargs):
    return subprocess.run(["git","-C",str(cwd),*args],check=True,**kwargs)


def publish_part(folder,part):
    prefix=f"parts/{part:02d}/"
    files=[p for p in (folder/prefix).rglob("*") if p.is_file()]
    if not files or not (folder/prefix/"receipts.json.gz").is_file():raise ValueError("Missing verified receipt")
    with tempfile.TemporaryDirectory() as temp:
        repo=Path(temp)
        git(repo,"init","-q");git(repo,"remote","add","origin","https://github.com/"+REPO+".git")
        git(repo,"config","remote.origin.promisor","true");git(repo,"config","remote.origin.partialclonefilter","blob:none")
        git(repo,"config","credential.helper","!gh auth git-credential")
        git(repo,"config","user.name","github-actions[bot]");git(repo,"config","user.email","41898282+github-actions[bot]@users.noreply.github.com")
        entries=[]
        for p in files:
            sha=git(repo,"hash-object","-w","--",str(p.resolve()),capture_output=True,text=True).stdout.strip()
            entries.append("100644 "+sha+"\t"+p.relative_to(folder).as_posix())
        update=("\n".join(entries)+"\n").encode()
        for attempt in range(24):
            git(repo,"fetch","-q","--filter=blob:none","--depth=1","--no-tags","origin","refs/heads/"+BRANCH)
            base=git(repo,"rev-parse","FETCH_HEAD",capture_output=True,text=True).stdout.strip()
            git(repo,"read-tree",base)
            git(repo,"update-index","--index-info",input=update)
            tree=git(repo,"write-tree",capture_output=True,text=True).stdout.strip()
            commit=git(repo,"commit-tree",tree,"-p",base,"-m",f"Archive original pet artwork part {part+1:02d}",capture_output=True,text=True).stdout.strip()
            r=subprocess.run(["git","-C",str(repo),"-c","pack.window=0","-c","pack.threads=2","push","origin",commit+":refs/heads/"+BRANCH],
                             capture_output=True,text=True)
            if r.returncode==0: return
            if attempt>=23: raise RuntimeError(r.stderr[-1200:])
            time.sleep(min(45,4+attempt*2+part))


def finish(plan_path,ref,output):
    from sync_skin_originals import git_tree
    if not re.fullmatch("[0-9a-f]{40}",ref):raise ValueError("Expected immutable Git commit")
    plan=read(plan_path);tree=git_tree(WORK/"trees",REPO,ref,"",recursive=True)
    by_kind={k:{} for k in GROUPS}; transport=[]
    for p in range(plan["parts"]):
        for suffix in ("receipts","transport"):
            path=f"parts/{p:02d}/{suffix}.json.gz"
            if path not in tree:
                if suffix=="transport":continue
                raise ValueError("Missing shard "+path)
            data=urlget(raw(REPO,ref,path))
            if digest(data)!=tree[path]["sha"]: raise ValueError("Unexpected remote receipt")
            values=json.loads(gzip.decompress(data))
            if suffix=="transport":transport+=values;continue
            if values["plan"]!=hashlib.sha256(Path(plan_path).read_bytes()).hexdigest():raise ValueError("Shard used a different job plan")
            for kind,rows in values["files"].items():
                for i,file in rows.items():
                    if i in by_kind[kind]:raise ValueError("Duplicate shard key")
                    loc=file.get("github")
                    if loc:
                        if plan["hashes"].get(file["blob"])!=loc:raise ValueError("Unknown external Git object")
                    else:
                        published=tree[file["path"]]
                        if published["sha"]!=file["blob"] or published["size"]!=file["size"]:raise ValueError("Published file differs")
                    by_kind[kind][i]=file
    all_files={k:{} for k in GROUPS};missing={k:[] for k in GROUPS}
    for i,row in plan["rows"].items():
        for kind in GROUPS:
            selected=None
            for source_id in row["ids"]:
                file_id=SWAPS.get(source_id,source_id) if kind in ("body","alternateBody") else source_id
                skin_source=plan["skin"].get(kind,{}).get(str(source_id))
                if skin_source:
                    selected=dict(skin_source,github=raw(REPO,plan["skinCommit"],skin_source["path"]),evidence="verified-skin-snapshot");break
                physical=by_kind[kind].get(str(file_id))
                if physical:selected=physical;break
            if not selected and kind=="body":  # The gallery tries its other full artwork before a portrait.
                for source_id in row["ids"]:
                    file_id=SWAPS.get(source_id,source_id)
                    physical=by_kind["alternateBody"].get(str(file_id))
                    if physical:selected=dict(physical,evidence="full-artwork-fallback");break
            if selected:
                if kind=="alternateBody" and all_files["body"].get(i,{}).get("blob")==selected["blob"]:continue
                all_files[kind][i]=selected
            else:missing[kind].append(int(i))
    doc={"version":1,"commit":ref,"configCommit":CONFIG,"files":all_files,"missing":missing,
         "transportErrors":transport,"label":"Monster gallery originals"}
    write(output,doc)
    book=[i for i,r in plan["rows"].items() if r["book"]]
    print("All", {k:len(v) for k,v in all_files.items()},"Book",{k:sum(i in v for i in book) for k,v in all_files.items()},"network errors",len(transport))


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


def git_api(path, payload=None, method=None):
    token=os.environ["GH_TOKEN"]
    request=urllib.request.Request("https://api.github.com/repos/"+REPO+"/"+path,
        data=None if payload is None else json.dumps(payload).encode(),method=method,
        headers={"Authorization":"Bearer "+token,"User-Agent":"SeerHandbook-OriginalArt","Accept":"application/vnd.github+json"})
    with urllib.request.urlopen(request,timeout=80) as response:return json.load(response)


def seed(plan):
    try:base=git_api("git/ref/heads/"+BRANCH)["object"]["sha"]
    except urllib.error.HTTPError as ex:
        if ex.code!=404:raise
        base=None
    entries=[]
    for path,data in (("tools/sync_pet_originals.py",Path(__file__).read_bytes()),("plan.json.gz",plan.read_bytes()),
                      (".github/workflows/originals.yml",WORKFLOW.encode())):
        sha=git_api("git/blobs",{"encoding":"base64","content":base64.b64encode(data).decode()})["sha"]
        if sha!=digest(data):raise ValueError("Published input hash differs")
        entries.append({"path":path,"mode":"100644","type":"blob","sha":sha})
    update={"tree":entries}
    if base: update["base_tree"]=git_api("git/commits/"+base)["tree"]["sha"]
    tree=git_api("git/trees",update)["sha"]
    sha=git_api("git/commits",{"message":"Prepare pinned sources for original monster artwork","parents":[base] if base else [],"tree":tree})["sha"]
    if base:git_api("git/refs/heads/"+BRANCH,{"sha":sha,"force":False},"PATCH")
    else:git_api("git/refs",{"ref":"refs/heads/"+BRANCH,"sha":sha})
    print("Prepared pet-originals",sha,flush=True)


if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("command",choices=["prepare","seed","worker","publish-part","finish"])
    parser.add_argument("--folder",type=Path,default=WORK)
    parser.add_argument("--plan",type=Path,default=WORK/"plan.json.gz")
    parser.add_argument("--part",type=int)
    parser.add_argument("--jobs",type=int,default=8)
    parser.add_argument("--ref")
    parser.add_argument("--output",type=Path,default=ROOT/"data/art/pet-originals.json")
    arg=parser.parse_args()
    if arg.command=="prepare": prepare(arg.folder)
    elif arg.command=="seed": seed(arg.plan)
    elif arg.command=="worker": worker(arg.plan,arg.folder,arg.part,arg.jobs)
    elif arg.command=="publish-part": publish_part(arg.folder,arg.part)
    else: finish(arg.plan,arg.ref,arg.output)
