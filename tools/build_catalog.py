"""Build the read-only Windows catalogue from the original SQLite tables."""
import hashlib
import json
import re
import sqlite3
import zipfile
import battle
import battle_equipment
import equipment
import gallery
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
LABELS = dict(pets="精灵", moves="技能", items="道具", MintMark="刻印", pet_skin="皮肤",
              achievements="成就", cloth="套装与服装", story="精灵故事", book="档案章节",
              buff="状态", effectDes="效果说明", effectIcon="效果图标", effect="效果参数",
              param_type="参数类型", effectag="效果标签", effectbuff="增益效果",
              gems="宝石", jb="羁绊", MintMarkClass="刻印分类", new_moves="技能学习",
              petEffectIcon="精灵效果", pvp="巅峰记录", rich_text_tree="效果文本",
              skillTypes="属性", skill_effect="技能效果", stone="技能石", te_xing="特性",
              time="时间配置", yin_zi="因子", rank="精灵榜单")
FIELDS = dict(name="名称", id="编号", type="类型", info="说明", desc="描述", des="描述",
              power="威力", accuracy="命中", priority="先制", max_pp="PP", effecttext="效果",
              mon_id="所属精灵", category="类别", crit_rate="暴击率", must_hit="必中",
              catname="分类", max="上限", time="期次", text="文本", txt="正文",
              skillkind="技能类型", ach_name="成就名称", title="称号")

def read_tables():
    result = {}
    for path in sorted((ROOT / "data").glob("*.db")):
        with sqlite3.connect(path.as_uri() + "?mode=ro", uri=True) as db:
            assert db.execute("pragma integrity_check").fetchone() == ("ok",), path
            db.row_factory = sqlite3.Row
            for (table,) in db.execute("select name from sqlite_master where type='table' and name not like 'sqlite_%'"):
                result[table] = [dict(row) for row in db.execute('select * from "' + table + '"')]
    return result


def main():
    tables = read_tables()
    gallery.supplement(tables)
    target = ROOT / "build"
    target.mkdir(exist_ok=True)
    with zipfile.ZipFile(target / "catalog.zip", "w", zipfile.ZIP_DEFLATED) as out:
        def save(name, value):
            out.writestr(name, json.dumps(value, ensure_ascii=False, separators=(",", ":")))
        rows_by_table = gallery.build(tables, save)
        equipment_rows, details = equipment.build(tables)
        loadout_gear = battle_equipment.build()
        for item in loadout_gear["Suits"]:
            details["Suits"][str(item["Id"])]["IsAbility"] = item["IsAbility"]
        for item in loadout_gear["Eyewear"]:
            details["Parts"][str(item["Id"])].update(IsEyewear=True, IsAbility=item["IsAbility"])
        rows_by_table.update(equipment_rows)
        save("equipment.json", details)
        battle.write_battle(out, tables, loadout_gear)
        index = []
        for table in LABELS:
            if table in rows_by_table:
                rows = rows_by_table[table]
                save(table + ".json", rows)
                index.append([table, LABELS[table], str(len(rows))])
                continue
            rows = []
            for raw in tables[table]:
                r = {k.lower(): v for k, v in raw.items()}
                def pick(*keys):
                    return next((str(r[k]) for k in keys if r.get(k) not in (None, "")), "")
                number = pick("id", "gid", "monster_id", "eid", "dbid")
                title = pick("name", "ach_name", "monname", "chaptername", "classname", "partnername",
                             "cn", "movesname", "time", "spe_name_bonus", "des", "desc", "tag", "info", "intro")
                title = re.sub(r"\s+", " ", title)[:55] or (LABELS[table] + " " + number)
                subtitle = pick("catname", "classname", "kinddes", "desc", "des")[:65]
                lines = []
                if table == "moves":
                    kind = {1:"物理攻击",2:"特殊攻击",4:"属性技能"}.get(r["category"],"技能")
                    subtitle = kind
                    lines = [f"威力　{r['power']}　　 PP　{r['max_pp']}　　 先制　{r['priority']}",
                             f"命中　{r['accuracy']}", gallery.effect_text(raw)]
                else:
                    for k,v in raw.items():
                        if k == "dbid" or v in (None, "", "[]", "{}"):
                            continue
                        lines.append(f"{FIELDS.get(k.lower(), k)}　{gallery.clean(v)}")
                rows.append([number, title, subtitle, "\n".join(lines)])
            save(table + ".json", rows)
            index.append([table,LABELS[table],str(len(rows))])
        save("index.json", index)
        out.write(ROOT/"assets/1.png", "preview/head/1.png")
        for f in sorted((ROOT/"assets/previews").rglob("*.png")):
            out.write(f, "preview/" + f.relative_to(ROOT/"assets/previews").as_posix())
        with zipfile.ZipFile(ROOT/"assets/equipment-icons.zip") as icons:
            for filename in icons.namelist():
                out.writestr("icons/" + filename, icons.read(filename))
        with zipfile.ZipFile(ROOT/"assets/title-icons.zip") as icons:
            for filename in icons.namelist():
                out.writestr("icons/" + filename, icons.read(filename))
        with zipfile.ZipFile(ROOT/"assets/skin-icons.zip") as icons:
            for filename in icons.namelist():
                out.writestr("skin-icon/" + filename, icons.read(filename))
        portrait_blobs = set()
        for shard in sorted((ROOT/"assets/pet-icons").glob("*.zip")):
            with zipfile.ZipFile(shard) as icons:
                for filename in icons.namelist():
                    blob = filename.removesuffix(".png")
                    if not re.fullmatch("[0-9a-f]{40}", blob) or blob in portrait_blobs:
                        raise ValueError("Invalid or duplicate roster portrait " + filename)
                    portrait_blobs.add(blob)
                    out.writestr("pet-icon/" + filename, icons.read(filename))
        with zipfile.ZipFile(ROOT/"assets/types.zip") as types:
            for filename in types.namelist():
                out.writestr("type/" + filename, types.read(filename))
        for icon in sorted((ROOT/"assets/type-extra").glob("*.png")):
            out.write(icon,"type/" + icon.name)
        out.write(ROOT/"data/art/index.json","art-index.json")
        seeds = set()
        for kind in ("skin", "pet"):
            manifest = ROOT / f"data/art/{kind}-originals.json"
            source = json.loads(manifest.read_text("utf-8"))
            original_files = source["files"]
            if kind == "pet":
                skin_ids = {str(item["art"]) for item in json.loads((ROOT/"data/gallery/skins.json").read_bytes())}
                roster_ids = {str(p["ID"]) for p in tables["pets"]} - skin_ids
                expected = {item["blob"] for key in roster_ids
                            for item in [original_files["head"].get(key) or original_files["webHead"].get(key)] if item}
                if expected != portrait_blobs:
                    raise ValueError("Offline roster portraits differ from the original-art index")
            # The full public receipt includes dimensions and source audit data.
            # The viewer gets dimensions from the verified bytes it actually opens.
            fields = {"path", "blob", "size", "source", "sourceId", "github", "sources", "shared", "variantSource", "evidence"}
            client_files = {group: {key: {k: v for k, v in row.items() if k in fields}
                                    for key, row in entries.items()}
                            for group, entries in original_files.items()}
            save(manifest.name, {"version": source["version"], "commit": source["commit"], "files": client_files})
            for path in sorted((ROOT/f"assets/bundled-{kind}s").glob("*/*")):
                data = path.read_bytes()
                blob = hashlib.sha1(f"blob {len(data)}\0".encode() + data).hexdigest()
                if original_files[path.parent.name][path.stem]["blob"] != blob:
                    raise ValueError(f"Bundled original differs from its source: {path.name}")
                if blob not in seeds:
                    seeds.add(blob)
                    out.writestr("original/" + blob, data)
        out.write(ROOT/"data/关于.txt", "credits.txt")
    print(len(index), "tables,",sum(int(r[2]) for r in index),"records")


if __name__ == "__main__":
    main()
