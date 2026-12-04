"""Build the links shown on each pet's dossier, with game IDs for every jump."""

import argparse
from collections import defaultdict
import hashlib
import json
from pathlib import Path
import re
import sqlite3
from urllib.request import urlopen
from xml.etree import ElementTree

import equipment
from gallery import clean
from sync_gallery import API, CONFIG


ROOT = Path(__file__).resolve().parents[1]
DATA = ROOT / "data" / "pet-links"
CONFIG_BASE = f"https://raw.githubusercontent.com/SeerAPI/config-sources/{CONFIG}"
API_BASE = f"https://raw.githubusercontent.com/SeerAPI/api-data/{API}/data/v1/sharded_data"
# Original Git blobs, including the two complete ID shards from api-data.
SOURCES = {
    "monsters.json": (CONFIG_BASE + "/unity/monsters.json", "c7de194c0abb2f7bc09c44d8c9e52f5524299220"),
    "effectIcon.json": (CONFIG_BASE + "/unity/effectIcon.json", "95de00165e882e42ce7a47e7a8d8e0fe1192fdf3"),
    "evolve.xml": (CONFIG_BASE + "/flash/config.xml.EvolveXMLInfo.xml", "e4f1c0af094b28b4e7c7a7381bd3e39ae4b315fc"),
    "super_evolve.json": (CONFIG_BASE + "/html5/xml/super_evolve.json", "37a2f755a09e425542eda249fb9ffe124921126a"),
    "evolution_items.json": (CONFIG_BASE + "/html5/xml/items.json", "c0a815baa09f2a6698df667acfa7185e1d40f28f"),
    "factor.json": (API_BASE + "/factor/id/shards/0000.json", "9b84168cbe3ddee1a20778cde0cde5f4b43b083f"),
    "skill_activation_item.json": (API_BASE + "/skill_activation_item/id/shards/0000.json", "1e7c97bbf420393521f10a6914ef1872d7fba7f5"),
}
STATS = ("攻击", "防御", "特攻", "特防", "速度", "体力")


def snapshot(name):
    return json.loads((DATA / f"{name}.json").read_text(encoding="utf-8"))


def save(name, rows):
    DATA.mkdir(parents=True, exist_ok=True)
    with (DATA / f"{name}.json").open("w", encoding="utf-8", newline="\n") as out:
        out.write("[\n" + ",\n".join(json.dumps(r, ensure_ascii=False, separators=(",", ":"))
                                      for r in rows) + "\n]\n")


def plain(value):
    text = clean(value)
    text = re.sub(r"\[/?(?:color(?:=[^\]]+)?|sprite(?: [^\]]+)?)\]", "", text, flags=re.I)
    return text.replace("|", "\n").strip()


def refresh(cache):
    cache.mkdir(parents=True, exist_ok=True)
    source = {}
    for name, (url, expected) in SOURCES.items():
        path = cache / name
        if not path.is_file():
            with urlopen(url, timeout=90) as response:
                raw = response.read()
        else:
            raw = path.read_bytes()
        digest = hashlib.sha1(b"blob " + str(len(raw)).encode() + b"\0" + raw).hexdigest()
        if digest != expected:
            raise ValueError(f"Unexpected source version: {path}")
        if not path.is_file():
            path.write_bytes(raw)
        source[name] = ElementTree.fromstring(raw) if name.endswith(".xml") else json.loads(raw)

    # MonTo resolves the exceptional branches where evolves_to is zero.
    flags = {int(e.get("ID")): e.findall("Branch") for e in source["evolve.xml"].findall("Evolve")}
    evolutions = []
    for pet in source["monsters.json"]["monsters"]["monster"]:
        pid, level = pet["id"], pet["evolving_lv"]
        branches = {int(b.get("MonTo")): [[int(b.get("EvolvItem")), int(b.get("EvolvItemCount", "1"))]]
                    if b.get("EvolvItem") else [] for b in flags.get(pet["evolv_flag"], [])}
        if pet["evolves_to"]:
            branches.setdefault(pet["evolves_to"], [])
        for target, costs in branches.items():
            evolutions.append([pid, target, "进化", level, costs])
    # A purchase flag and each activity step can have their own SuperEvolve row for
    # the same pair. Origin/Target identify the form; In.Item is not a crafting recipe.
    super_pairs = {(int(parent), entry["Target"])
                   for entry in source["super_evolve.json"]["SuperEvolves"]["SuperEvolve"]
                   for parent in str(entry["Origin"]).split()}
    evolutions.extend([origin, target, "超进化", 0, []] for origin, target in sorted(super_pairs))
    save("evolutions", evolutions)
    wanted = {iid for *_, costs in evolutions for iid, _ in costs}
    materials = {}
    for category in source["evolution_items.json"]["Items"]["Cat"]:
        rows = category.get("Item", [])
        for item in rows if isinstance(rows, list) else [rows]:
            if isinstance(item, dict) and item.get("ID") in wanted:
                materials[item["ID"]] = item["Name"]
    save("evolution-items", sorted(materials.items()))

    with sqlite3.connect(ROOT / "data/petEffectIcon.db") as db:
        formatted = {pid for pid, text in db.execute("select id, text from petEffectIcon") if plain(text)}
    fallback = []
    for effect in source["effectIcon.json"]["root"]["effect"]:
        owners = [pid for pid in effect["pet_id"] if pid not in formatted]
        if owners and effect["tips"].strip():
            fallback.append(dict(id=effect["id"], pets=owners, text=plain(effect["tips"]),
                                 condition=plain(effect["come"]), advanced=bool(effect["is_adv"]),
                                 enhancement=effect["intensify"]))
    save("soul-tips", fallback)

    def ref(row, key):
        return (row.get(key) or {}).get("id", 0)
    factors = []
    for key, r in source["factor.json"].items():
        if key.isdecimal():
            factors.append(dict(id=r["id"], name=r["name"], pet=ref(r, "pet"), need=ref(r, "need_pet"),
                                pet_cost=r["pet_consume"], skill=ref(r, "skill"), skill_cost=r["skill_consume"],
                                soul_cost=r["soulmark_consume"]))
    save("factors", factors)
    save("skill-items", [dict(id=r["id"], name=r["name"], pet=ref(r, "pet"), skill=ref(r, "skill"),
                              count=r["item_number"]) for k, r in source["skill_activation_item.json"].items()
                         if k.isdecimal()])


def mark_text(mark):
    if mark["type"] != 3 or len(mark["max_attri_value"]) != 6:
        return plain(mark["effect_des"])
    hidden = mark["extra_attri_value"] or [0] * 6
    totals = [a + b for a, b in zip(mark["max_attri_value"], hidden)]
    values = "、".join(f"{name} +{n}" for name, n in zip(STATS, totals) if n)
    return ("满级（含隐藏）" if any(hidden) else "满级") + "　" + values


def build(tables):
    pets = {r["ID"]: r for r in tables["pets"]}
    names = {k: r["Name"].strip() for k, r in pets.items()}
    items = {r["ID"]: r for r in tables["items"]}
    moves = {r["id"]: r["name"] for r in tables["moves"]}
    marks = {r["id"]: r for r in equipment.snapshot("marks")}
    result = defaultdict(list)

    def add(pid, group, title, text, section="", key=""):
        if pid not in pets:
            return
        row = dict(group=group, title=title, text=text, section=section, id=str(key))
        if row not in result[pid]:
            result[pid].append(row)

    def item_name(i):
        return items[i]["Name"] if i in items else material_names.get(i, f"道具 {i}")

    material_names = dict(snapshot("evolution-items"))
    for origin, target, kind, level, materials in snapshot("evolutions"):
        # Enemy copies reuse the owner's evolution parameters. Scope chains to the playable book.
        if origin == target or not all(pid in pets and pets[pid]["isBook"] for pid in (origin, target)):
            continue
        requirements = ([f"{level} 级"] if level > 0 else [])
        requirements.extend(f"{item_name(i)} ×{n}" for i, n in materials)
        description = f"{names[origin]} → {names[target]}" + ("　" + "、".join(requirements) if requirements else "")
        add(origin, "进化路线", f"{kind}形态 · {names[target]}", description, "pets", target)
        add(target, "进化路线", f"前置形态 · {names[origin]}", description, "pets", origin)

    formatted = {r["id"] for r in tables["petEffectIcon"] if plain(r["text"])}
    for soul in snapshot("soul-tips"):
        label = "特训魂印" if soul["advanced"] else "魂印效果"
        if soul["enhancement"]:
            label += f" · 强化 {soul['enhancement']}"
        text = "\n".join(filter(None, (soul["condition"], soul["text"])))
        for pid in soul["pets"]:
            if pid not in formatted:
                add(pid, "魂印", label, text)

    for mark in marks.values():
        for pid in mark["monster_id"]:
            add(pid, "专属刻印", mark["des"], mark_text(mark), "MintMark", mark["id"])

    # Some activities teach a move without an item. Their zero IDs are intentionally kept
    # separate by (pet, skill, item), and their links go to the skill itself.
    activators = {(r["pet"], r["skill"], r["id"]): r for r in snapshot("skill-items")}
    for old in tables["new_moves"]:
        key = (old["monster"], old["moves"], old["id"])
        a = activators.setdefault(key, dict(pet=old["monster"], skill=old["moves"], id=old["id"],
                                            name=old["name"], count=old["number"]))
        a.update(shop=old["ps"], money=old["coinid"], price=old["price"], skill_name=old["movesname"])
    for a in activators.values():
        pid, mid, iid = a["pet"], a["skill"], a["id"]
        title = a.get("skill_name") or moves.get(mid, f"技能 {mid}")
        lines = []
        if a.get("shop"):
            lines.append(str(a["shop"]))
        if iid:
            qty = f" ×{a['count']}" if a["count"] else ""
            lines.append(a["name"] + qty)
        if a.get("money") and a.get("price"):
            lines.append(f"兑换需要{item_name(a['money'])} ×{a['price']}")
        if iid in items:
            add(pid, "技能学习", title, "　·　".join(lines), "items", iid)
        elif mid in moves:
            add(pid, "技能学习", title, "　·　".join(lines), "moves", mid)
        else:
            add(pid, "技能学习", title, "　·　".join(lines))

    old_factors = {r["reward_item"]: r for r in tables["yin_zi"]}
    for f in snapshot("factors"):
        costs = []
        if f["pet_cost"]:
            costs.append(f"精灵 {f['pet_cost']} 个")
        if f["soul_cost"]:
            costs.append(f"魂印 {f['soul_cost']} 个")
        if f["skill_cost"]:
            skill = moves.get(f["skill"], "专属技能")
            costs.append(f"{skill} {f['skill_cost']} 个")
        old = old_factors.get(f["id"], {})
        if old.get("consume_mintmark"):
            title = marks.get(old["reward_mintmark"], {}).get("des", "专属刻印")
            costs.append(f"{title} {old['consume_mintmark']} 个")
        text = "兑换所需因子　" + "，".join(costs) if costs else ""
        if f["need"]:
            text += "\n前置精灵　" + names.get(f["need"], str(f["need"]))
        # A pet can have multiple factors. The item ID identifies the exact one.
        section = "items" if f["id"] in items else ""
        add(f["pet"], "精灵因子", f["name"], text.strip(), section, f["id"] if section else "")

    classes = defaultdict(list)
    for pet in pets.values():
        if pet["PetClass"] and pet["isBook"]:
            classes[pet["PetClass"]].append(pet["ID"])
    for i in items.values():
        for class_id in re.findall(r"\d+", str(i["LimitPetClass"] or "")):
            for pid in classes[int(class_id)]:
                add(pid, "专属道具", i["Name"], plain(i["des"]), "items", i["ID"])
    for group in tables["jb"]:
        partners = equipment.list_value(group["partnerMonsterId"])
        text = "、".join(names.get(pid, str(pid)) for pid in partners)
        for pid in partners:
            add(pid, "精灵羁绊", group["partnerName"], text, "jb", group["dbid"])
    return dict(result)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description="Refresh the pinned pet dossier link data")
    parser.add_argument("--cache", type=Path, default=ROOT / "build" / "research")
    refresh(parser.parse_args().cache)
