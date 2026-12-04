"""Bundle the game's achievement emblems used by the title picker."""
import argparse
from concurrent.futures import ThreadPoolExecutor
import hashlib
import io
import json
from pathlib import Path
from time import sleep
import urllib.request
import zipfile

from PIL import Image
import battle_equipment

ROOT = Path(__file__).resolve().parents[1]
REPO = "SeerAPI/seer-unity-assets"
REF = "9492f351c9170d7b27b142d02d30c76311376ea4"
FOLDER = "newseer/assets/art/ui/assets/achieve"


def build(output):
    cache = ROOT / "build/title-icons"
    cache.mkdir(exist_ok=True, parents=True)
    headers = {"User-Agent":"SeerHandbook-Catalogue"}
    tree_path = cache / (REF + "-all.json")
    if not tree_path.is_file():
        req = urllib.request.Request(f"https://api.github.com/repos/{REPO}/git/trees/{REF}:{FOLDER}?recursive=1", headers=headers)
        with urllib.request.urlopen(req, timeout=30) as response:
            tree_path.write_bytes(response.read())
    tree = json.loads(tree_path.read_bytes())
    if tree.get("truncated"):
        raise ValueError("Incomplete game achievement icon directory")
    by_path = {e["path"]:e for e in tree["tree"] if e["type"]=="blob"}
    rows = battle_equipment.build()["Titles"]
    requested = {f"{group}/{r[field]}.png" for r in rows
                 for group,field in (("icon","AchievementIconId"),("title","TitleArtId")) if r[field]}
    missing = requested - by_path.keys()
    if any(f"icon/{r['AchievementIconId']}.png" not in by_path and f"title/{r['TitleArtId']}.png" not in by_path for r in rows):
        raise ValueError("Title missing both its game emblem and its achievement fallback")
    def fetch(key):
        info = by_path[key]; path = cache / (key.split("/")[1] if key.startswith("icon/") else key)
        path.parent.mkdir(exist_ok=True,parents=True)
        def valid(b):return hashlib.sha1(f"blob {len(b)}\0".encode()+b).hexdigest() == info["sha"]
        if path.is_file():
            data = path.read_bytes()
            if valid(data):return key,data
        url = f"https://raw.githubusercontent.com/{REPO}/{REF}/{FOLDER}/{key}"
        for attempt in range(3):
            try:
                with urllib.request.urlopen(urllib.request.Request(url,headers=headers), timeout=25) as res:
                    data = res.read()
                if not valid(data):raise ValueError("Game icon hash mismatch for " + key)
                with Image.open(io.BytesIO(data)) as im:
                    if im.format != "PNG":raise ValueError("Invalid game icon")
                    im.verify()
                path.write_bytes(data)
                return key,data
            except OSError:
                if attempt==2:raise
                sleep(attempt+1)
    temporary = output.with_suffix(".zip.tmp")
    with zipfile.ZipFile(temporary,"w",zipfile.ZIP_STORED) as z, ThreadPoolExecutor(max_workers=12) as pool:
        for key,data in pool.map(fetch, sorted(requested - missing)):
            filename=key.replace("icon/","achieve/",1) if key.startswith("icon/") else key
            z.writestr(zipfile.ZipInfo(filename), data)
    temporary.replace(output)
    print("Verified game title and achievement emblems",len(requested)-len(missing),"unavailable",sorted(missing),flush=True)


if __name__ == "__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output",type=Path,default=ROOT/"assets/title-icons.zip")
    build(parser.parse_args().output)
