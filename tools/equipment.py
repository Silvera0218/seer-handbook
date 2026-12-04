"""Prepare the equipment pages from the pinned Unity data and the APK snapshot."""

import argparse
import hashlib
import json
from mark_fields import horn_count, stat_entry_count
import urllib.request
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
DATA = ROOT / "data" / "equipment"
REVISION = "701e7d111cfb890acba261106237b49919617270"
UPSTREAM = f"https://raw.githubusercontent.com/SeerAPI/config-sources/{REVISION}/unity"
FILES = {
    "suit": "a9e83d3c2633e6e938a791b64026456df95efd64",
    "equip": "80c7599a8655b28754aade44b56051762c33c951",
    "itemsOptimizeCatItems1": "ae412a532bb1807a0a5fb91332280f41caa60b85",
    "itemsOptimizeCatItems13": "480768084f43ec11ccac5d0da2f32904f3871893",
    "mintmark": "6c1facca4c3a366da326037f8cc51d3dbf2cad30",
}
SLOTS = dict(head="头部", eye="眼部", hand="手部", waist="腰部", foot="足部", bg="背景", mount="坐骑")
MARK_TYPES = {0: "能力刻印", 1: "技能刻印", 3: "全能刻印", 4: "刻印碎片"}


def refresh(source_dir=None):
    """Verify the five upstream blobs before exporting the offline snapshot."""
    sources = {}
    for name, expected in FILES.items():
        if source_dir:
            raw = (Path(source_dir) / (name + ".json")).read_bytes()
        else:
            with urllib.request.urlopen(f"{UPSTREAM}/{name}.json", timeout=60) as response:
                raw = response.read()
        digest = hashlib.sha1(b"blob " + str(len(raw)).encode() + b"\0" + raw).hexdigest()
        if digest != expected:
            raise ValueError(f"Unexpected upstream blob for {name}: {digest}")
        sources[name] = json.loads(raw)

    suits = [{"id": s["id"], "name": s["name"], "description": s["suitdes"], "parts": s["cloths"]}
             for s in sources["suit"]["root"]["item"]]
    equipment = {e["item_id"]: e for e in sources["equip"]["equips"]["equip"]}
    parts = []
    for category in ("itemsOptimizeCatItems1", "itemsOptimizeCatItems13"):
        for item in sources[category]["root"]["items"]:
            entry = {"id": item["id"], "name": item["name"], "slot": item["type"]}
            bonus = equipment.get(item["id"])
            if bonus:
                entry.update(effect=bonus["desc"], bonus_suit=bonus["suit_id"],
                             ranks=[rank["desc"] for rank in bonus["rank"] if rank["desc"]])
            parts.append(entry)
    marks = sources["mintmark"]["mint_marks"]
    DATA.mkdir(parents=True, exist_ok=True)
    for name, rows in (("suits", suits), ("parts", parts), ("marks", marks["mint_mark"]),
                       ("series", marks["mintmark_class"])):
        with (DATA / f"{name}.json").open("w", encoding="utf-8", newline="\n") as out:
            out.write("[\n")
            out.write(",\n".join(json.dumps(row, ensure_ascii=False, separators=(",", ":"))
                                 for row in sorted(rows, key=lambda row: row["id"])))
            out.write("\n]\n")


def snapshot(name):
    return json.loads((DATA / f"{name}.json").read_text(encoding="utf-8"))


def nullable_list(value):
    if isinstance(value, str):
        return json.loads(value) if value else None
    return value


def list_value(value):
    return nullable_list(value) or []


def old_mark(row):
    # The APK has already added the hidden bonus to its MaxAttriValue column.
    cap = list_value(row["MaxAttriValue"])
    extra = list_value(row["ExtraAttriValue"])
    if cap and extra:
        cap = [a - b for a, b in zip(cap, extra)]
    return dict(id=row["ID"], des=row["Des"], type=row["Type"], effect_des=row["EffectDes"],
                max_attri_value=cap, base_attri_value=nullable_list(row["BaseAttriValue"]),
                extra_attri_value=extra, arg=nullable_list(row["AttriValue"]), move_id=[],
                monster_id=list_value(row["MonsterID"]), mintmark_class=row["MintmarkClass"],
                quality=row["Quality"], max=row["Max"], level=row["Level"], connect=row["Connect"])


def unique_text(values):
    return list(dict.fromkeys(text.strip() for text in values if text and text.strip()))


def build(tables):
    """Keep APK-only records and apply Unity values keyed by the actual game IDs."""
    suits = {}
    parts = {}
    for r in tables["cloth"]:
        if r["is_suit"]:
            suits[r["id"]] = dict(id=r["id"], name=r["name"], parts=list_value(r["cloths"]),
                                  description=r["suitdes"])
        else:
            parts[r["item_id"]] = dict(id=r["item_id"], name=r["name"], slot=r["type"],
                                       effect=r["desc"], bonus_suit=r["suit_id"], ranks=[r["rank_desc"]])
    suits.update((x["id"], x) for x in snapshot("suits"))
    parts.update((x["id"], x) for x in snapshot("parts"))
    marks = {r["ID"]: old_mark(r) for r in tables["MintMark"]}
    marks.update((x["id"], x) for x in snapshot("marks"))
    series = {r["ID"]: r["ClassName"] for r in tables["MintMarkClass"]}
    series.update((x["id"], x["class_name"]) for x in snapshot("series"))

    rows = {"cloth": [], "MintMark": [], "MintMarkClass": []}
    details = {"Suits": {}, "Parts": {}, "Marks": {}}
    owners = {}
    for sid, suit in sorted(suits.items()):
        part_ids = list(suit["parts"])
        effects = []
        for pid in part_ids:
            owners[pid] = sid
            part = parts.get(pid, {})
            if part.get("bonus_suit") == sid:
                effects.append(part.get("effect"))
        # The suit page uses one representative equip description. Cosmetic variations
        # in the member descriptions must not make the same set bonus appear twice.
        details["Suits"][str(sid)] = dict(Description=suit["description"], Parts=part_ids,
                                          Effects=unique_text(effects)[:1])
        rows["cloth"].append([str(sid), suit["name"], f"套装  ·  {len(part_ids)} 件", "", "suit"])

    for pid, part in sorted(parts.items()):
        slot = SLOTS.get(part["slot"], part["slot"]) or "装扮"
        suit_id = owners.get(pid, part.get("bonus_suit") or 0)
        suit_name = suits[suit_id]["name"] if suit_id in suits else ""
        # Rank describes the piece. Desc on a suit-bound equip is the set-wide bonus.
        effects = list(part.get("ranks", ()))
        if not part.get("bonus_suit"):
            effects.insert(0, part.get("effect"))
        details["Parts"][str(pid)] = dict(Name=part["name"], Slot=slot, Owner=suit_id,
                                          OwnerName=suit_name, Effects=unique_text(effects))
        rows["cloth"].append([str(pid), part["name"], "  ·  ".join(filter(None, (slot, suit_name))), "", "cloth"])

    pet_names = {r["ID"]: r["Name"] for r in tables["pets"]}
    move_names = {r["id"]: r["name"] for r in tables["moves"]}
    members = {cid: [] for cid in series}
    for mid, mark in sorted(marks.items()):
        category = MARK_TYPES.get(mark["type"], "刻印")
        cid = mark["mintmark_class"]
        series_name = series.get(cid, "")
        base = cap = hidden = []
        if mark["type"] == 0:
            cap = mark["arg"] or []
        elif mark["type"] == 3:
            base, cap, hidden = (mark[k] or [] for k in ("base_attri_value", "max_attri_value", "extra_attri_value"))
        if cid in members:
            members[cid].append((mark["des"], mid))
        target = mark["connect"]
        refs = []
        for field, section, names, role in (("monster_id", "pets", pet_names, "适用精灵"),
                                            ("move_id", "moves", move_names, "适用技能")):
            for ref in mark[field]:
                if ref:
                    refs.append(dict(Section=section, Id=ref, Name=names.get(ref, str(ref)), Role=role))
        if target in marks:
            refs.append(dict(Section="MintMark", Id=target, Name=marks[target]["des"], Role="关联刻印"))
        details["Marks"][str(mid)] = dict(Type=category, Horns=horn_count(mark["type"],mark.get("base_attri_value"),mark.get("arg")),
                                          StatEntries=stat_entry_count(mark["type"],mark.get("base_attri_value"),mark.get("arg")),
                                          Series=series_name, Description=mark["effect_des"],
                                          Quality=mark["quality"], Limit=mark["max"], Level=mark["level"],
                                          Base=base, Max=cap, Hidden=hidden, References=refs)
        rows["MintMark"].append([str(mid), mark["des"], "  ·  ".join(filter(None, (category, series_name))), ""])
    for cid, name in sorted(series.items()):
        items = members[cid]
        rows["MintMarkClass"].append([str(cid), name, f"{len(items)} 枚刻印",
                                      "\n".join(f"{title}　{mid}" for title, mid in items)])
    return rows, details


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description="Refresh the pinned equipment snapshot")
    parser.add_argument("--source-dir", help="Directory containing the five original Unity JSON files")
    refresh(parser.parse_args().source_dir)
