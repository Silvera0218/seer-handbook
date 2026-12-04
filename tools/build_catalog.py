"""Build the read-only Windows catalogue from the original SQLite tables."""
import ast
import json
import re
import sqlite3
import zipfile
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
STATS = dict(HP="体力", Atk="攻击", Def="防御", SpAtk="特攻", SpDef="特防", Spd="速度")
MOVE_GROUPS = dict(LearnableMoves="等级技能", ExtraMoves="额外技能", SpExtraMoves="特殊技能", ShowExtraMoves="展示技能")


def read_tables():
    result = {}
    for path in sorted((ROOT / "data").glob("*.db")):
        with sqlite3.connect(path.as_uri() + "?mode=ro", uri=True) as db:
            assert db.execute("pragma integrity_check").fetchone() == ("ok",), path
            db.row_factory = sqlite3.Row
            for (table,) in db.execute("select name from sqlite_master where type='table' and name not like 'sqlite_%'"):
                result[table] = [dict(row) for row in db.execute('select * from "' + table + '"')]
    return result


def effects(value):
    try:
        parts = ast.literal_eval(value)
    except (ValueError, SyntaxError, TypeError):
        return str(value or "")
    return "；".join(str(p[0]) if isinstance(p, list) and p else str(p) for p in parts)


def walk_moves(node):
    if isinstance(node, dict):
        if "ID" in node:
            yield node
        else:
            for child in node.values():
                yield from walk_moves(child)
    elif isinstance(node, list):
        for child in node:
            yield from walk_moves(child)


def main():
    tables = read_tables()
    types = {r["id"]: r["cn"] for r in tables["skillTypes"]}
    moves = {(r["id"], r["mon_id"]): r for r in tables["moves"]}
    by_id = {r["id"]: r for r in tables["moves"]}
    target = ROOT / "build"
    target.mkdir(exist_ok=True)
    with zipfile.ZipFile(target / "catalog.zip", "w", zipfile.ZIP_DEFLATED) as out:
        def save(name, value):
            out.writestr(name, json.dumps(value, ensure_ascii=False, separators=(",", ":")))
        index = []
        for table in LABELS:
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
                if table == "pets":
                    subtitle = types.get(raw["Type"], str(raw["Type"])) + "系"
                    lines = [raw["des"] or "", "种族值", "     ".join(f"{v}  {raw[k]}" for k,v in STATS.items()),
                             "合计  " + str(sum(int(raw[k] or 0) for k in STATS))]
                    for key, label in MOVE_GROUPS.items():
                        try:
                            group = list(walk_moves(ast.literal_eval(str(raw[key]))))
                        except (ValueError, SyntaxError):
                            group = []
                        if group:
                            lines.append(label)
                        for obj in group:
                            mid = obj["ID"]
                            move = moves.get((mid,raw["ID"])) or moves.get((mid,0)) or by_id.get(mid, {})
                            lines.append(f"Lv.{obj.get('LearningLv', '—')}　{move.get('name') or mid}　　威力 {move.get('power', '—')}　 PP {move.get('max_pp','—')}")
                            effect = effects(move.get("EffectText"))
                            if effect:
                                lines.append(effect)
                else:
                    for k,v in raw.items():
                        if k == "dbid" or v in (None, "", "[]", "{}"):
                            continue
                        lines.append(f"{FIELDS.get(k.lower(), k)}　{effects(v) if k.lower()=='effecttext' else v}")
                rows.append([number, title, subtitle, "\n".join(lines)])
            save(table + ".json", rows)
            index.append([table,LABELS[table],str(len(rows))])
        save("index.json", index)
        out.write(ROOT/"assets/1.png", "1.png")
        out.write(ROOT/"data/关于.txt", "credits.txt")
    print(len(index), "tables,",sum(len(v) for v in tables.values()),"records")


if __name__ == "__main__":
    main()
