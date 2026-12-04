"""Link notebook entries to appearances, skills, stories and species attributes."""
import ast
from collections import defaultdict
import html
import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
RARITY = {0:"经典",1:"英雄",2:"史诗",3:"传说",4:"周年限定",5:"万圣限定",6:"中秋限定",
          7:"春节限定",8:"圣诞限定",9:"青春校园",11:"周年限定",12:"周年限定",13:"异元时空",
          14:"神话",15:"七夕限定",16:"限定",17:"限定",18:"限定",19:"限定"}
GROUPS = [("LearnableMoves","等级技能"),("ExtraMoves","额外技能"),
          ("SpExtraMoves","特殊技能"),("ShowExtraMoves","展示技能")]
STATS = ["HP","Atk","Def","SpAtk","SpDef","Spd"]


def snapshot(name):
    return json.loads((ROOT / "data/gallery" / name).read_bytes())


def supplement(tables):
    # The APK assigns the same ID to its final two appearance rows. The skin
    # table and the game config independently identify the second one as 868.
    by_name = {s["name"]: s["art"] for s in snapshot("skins.json")}
    for row in tables["pets"]:
        if row["ID"] == 1400867 and row["Name"].strip() in by_name:
            row["ID"] = by_name[row["Name"].strip()]
    for table, file in (("pets","pets-extra.json"),("moves","moves-extra.json"), ("skillTypes","types-extra.json")):
        dbid = max(r["dbid"] for r in tables[table])
        for index, row in enumerate(snapshot(file), 1):
            tables[table].append(dict(row, dbid=dbid+index))
    tables["pets"].sort(key=lambda p: p["ID"])


def clean(value):
    if value is None:
        return ""
    text = str(value).replace("\\n","\n").replace("\r\n","\n")
    text = re.sub(r"<br\s*/?>","\n",text,flags=re.I)
    text = re.sub(r"</?(?:b|i|color|size|sprite|indent|line-height|align)(?:=[^>]+|\s+[^>]+)?>","",text,flags=re.I)
    return html.unescape(text).strip()


def links(value):
    if isinstance(value, dict):
        if "ID" in value:
            yield value
        else:
            for child in value.values():
                yield from links(child)
    elif isinstance(value, list):
        for child in value:
            yield from links(child)


def effect_text(row):
    text = row.get("EffectText")
    if not text:
        return clean(row.get("info"))
    try:
        bits = ast.literal_eval(text)
    except (ValueError, SyntaxError):
        return clean(text)
    return "\n".join(clean(p[0]) if isinstance(p,list) and p else clean(p) for p in bits)


def build(tables, save):
    from pet_links import build as related_entries
    related = related_entries(tables)
    types = {r["id"]:r["cn"] for r in tables["skillTypes"]}
    save("elements.json", [dict(Id=r["id"], Name=r["cn"],
         Parts=[int(p) for p in r["att"].split()] or [r["id"]]) for r in tables["skillTypes"]])
    pets = {r["ID"]:r for r in tables["pets"]}
    apk_skins = {r["ID"]:r for r in tables["pet_skin"]}
    skins = []
    for s in snapshot("skins.json"):
        old = apk_skins.get(s["id"], {})
        series = old.get("SkinKindSkinType", "")
        if not series or str(series).isdigit():
            series = ""
        skins.append(dict(s, ownerName=pets[s["owner"]]["Name"].strip(),
                          rarity=RARITY.get(s["type"],"未标注品质"), series=series))
    if set(apk_skins).difference(s["id"] for s in skins):
        raise ValueError("The skin snapshot is missing a legacy record")
    save("appearances.json", skins)
    skin_rows = [[str(s["id"]),s["name"],s["ownerName"],s["rarity"],"body",str(s["art"])] for s in skins]
    moves = {(m["id"],m["mon_id"]):m for m in tables["moves"]}
    common = {m["id"]:m for m in tables["moves"]}
    effects = {key:effect_text(m) for key,m in moves.items()}
    souls = defaultdict(list)
    stories = defaultdict(list)
    for s in tables["story"]:
        stories[s["monid"]].append({"name":clean(s["classname"]), "text":clean(s["txt"])})
    for r in tables["petEffectIcon"]:
        text = clean(r["text"])
        if text and text not in souls[r["id"]]:
            souls[r["id"]].append(text)
    pet_rows = []
    for p in pets.values():
        pid = p["ID"]
        type_name = types.get(p["Type"], str(p["Type"]))+"系"
        profile = dict(description=clean(p["des"]), typeId=p["Type"], height=clean(p["Height"]),
                       weight=clean(p["Weight"]), gender=p["Gender"], alias=p["RealId"],
                       stats=[p[k] for k in STATS], advanced=[p["New"+k] or 0 for k in STATS],
                       skills=[], stories=stories[pid], souls=souls[pid], links=related.get(pid, []))
        seen = set()
        for key,label in GROUPS:
            try:
                tree = ast.literal_eval(p[key] or "{}")
            except (SyntaxError,ValueError):
                continue
            for ref in links(tree):
                mid = ref["ID"]
                level = ref.get("LearningLv",0)
                if (mid,label,level) in seen:
                    continue
                seen.add((mid,label,level))
                m = moves.get((mid,pid)) or moves.get((mid,0)) or common.get(mid)
                if not m:
                    profile["skills"].append(dict(id=mid,name=f"技能 {mid}",group=label,level=level))
                    continue
                profile["skills"].append(dict(id=mid,name=m["name"],level=level,group=label,
                    element=types.get(m["type"],""),category={1:"物理",2:"特殊",4:"属性"}.get(m["category"],""),
                    power=m["power"],pp=m["max_pp"],priority=m["priority"],accuracy=m["accuracy"],
                    description=effects[(mid,m["mon_id"])]))
        save(f"p/{pid}.json",profile)
        pet_rows.append([str(pid),clean(p["Name"]),type_name,"","head",str(pid),str(int(bool(p["isBook"]))),str(p["Type"])])
    return {"pets":pet_rows,"pet_skin":skin_rows}
