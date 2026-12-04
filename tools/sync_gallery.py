"""Refresh the skin catalogue and additions to the APK from pinned public game data."""
import argparse
import json
import sqlite3
from pathlib import Path
from urllib.request import urlopen

ROOT = Path(__file__).resolve().parents[1]
CONFIG = "701e7d111cfb890acba261106237b49919617270"
API = "25f5935fddb6d5c15a708ba00d86485fa873022d"


def fetch(cache, name, repo, revision, path):
    local = cache / name
    if not local.is_file():
        url = f"https://raw.githubusercontent.com/{repo}/{revision}/{path}"
        with urlopen(url, timeout=90) as response:
            content = response.read()
        json.loads(content)
        local.write_bytes(content)
    return json.loads(local.read_bytes())


def export(name, rows):
    target = ROOT / "data" / "gallery"
    target.mkdir(parents=True, exist_ok=True)
    (target / name).write_text("[\n" + ",\n".join(
        json.dumps(r, ensure_ascii=False, separators=(",", ":")) for r in rows) + "\n]\n", encoding="utf-8")


def moves_format(group):
    keys = {"move": "Move", "sp_move": "SpMove", "adv_move": "AdvMove"}
    def normalize(item):
        return {"ID": item["id"], "LearningLv": item.get("learning_lv", 0),
                "Rec": item.get("rec", 0), "Tag": item.get("tag", 0)}
    return str({label: [normalize(x) for x in group.get(key, [])] for key, label in keys.items()}) if group else "{}"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--cache", type=Path, default=ROOT / "build" / CONFIG)
    cache = parser.parse_args().cache
    cache.mkdir(parents=True, exist_ok=True)
    def unity(name):
        return fetch(cache, name, "SeerAPI/config-sources", CONFIG, "unity/"+name)
    skins = unity("petSkin.json")["pet_skins"]["skin"]
    detail = fetch(cache, "skin-detail.json", "SeerAPI/api-data", API,
                   "data/v1/sharded_data/pet_skin/id/shards/0000.json")
    catalogue = []
    for s in skins:
        sid = s["id"]
        extra = detail.get(str(sid), {})
        if extra and extra["pet"]["id"] != s["mon_id"]:
            raise ValueError(f"Conflicting skin owner for {sid}")
        kind = s["skin_kind"][0] if s["skin_kind"] else {}
        catalogue.append({"id": sid, "owner": s["mon_id"], "name": s["name"].strip(),
                          "art": extra.get("resource_id") or 1400000+sid,
                          "type": s["type"], "year": kind.get("year", 0)})
    export("skins.json", catalogue)
    with sqlite3.connect(ROOT / "data/pets.db") as db:
        existing = dict(db.execute("select id, name from pets"))
    book = {p["id"]: p["features"] for p in unity("petbook.json")["root"]["monster"]}
    owners = {s["owner"] for s in catalogue}
    additions = []
    for p in unity("monsters.json")["monsters"]["monster"]:
        i = p["id"]
        if i in existing or (i not in owners and (i >= 10000 or i not in book)):
            continue
        row = {field: p[key] for field, key in (("ID","id"),("Name","def_name"),("Type","type"),
               ("Gender","gender"),("Atk","atk"),("SpAtk","sp_atk"),("Def","def"),("SpDef","sp_def"),
               ("Spd","spd"),("HP","hp"),("RealId","real_id"),("PetClass","pet_class"))}
        row.update(isBook=int(i in book), Height=None, Weight=None, des=book.get(i, ""))
        for field, key in (("LearnableMoves","learnable_moves"), ("ExtraMoves","extra_moves"),
                           ("SpExtraMoves","sp_extra_moves"), ("ShowExtraMoves","show_extra_moves")):
            row[field] = moves_format(p[key])
        for field in ("NewAtk","NewDef","NewSpAtk","NewSpDef","NewSpd","NewHP"):
            row[field] = None
        additions.append(row)
    export("pets-extra.json", additions)
    with sqlite3.connect(ROOT/"data/moves.db") as db:
        known = set(db.execute("select id,mon_id from moves"))
    moves = []
    for m in unity("moves.json")["root"]["moves"]["move"]:
        if (m["id"], m["mon_id"]) in known:
            continue
        row = {key: str(val) if isinstance(val, list) else val for key,val in m.items() if key!="soercemove"}
        row.update(EffectText="", hide="")
        moves.append(row)
    export("moves-extra.json", moves)
    with sqlite3.connect(ROOT/"data/skillTypes.db") as db:
        known_types = {r[0] for r in db.execute("select id from skillTypes")}
    export("types-extra.json", [t for t in unity("skillType.json")["root"]["item"] if t["id"] not in known_types])
    print(f"{len(catalogue)} skins, {len(additions)} additional pets, {len(moves)} additional moves")


if __name__ == "__main__":
    main()
