"""Compile the handbook's three equipment slots from pinned, public game tables."""

import json
import urllib.request
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT / "data/battle/equipment-source.json"
API_REV = "25f5935fddb6d5c15a708ba00d86485fa873022d"
CONFIG_REV = "701e7d111cfb890acba261106237b49919617270"
API = f"https://raw.githubusercontent.com/SeerAPI/api-data/{API_REV}/data/v1/sharded_data"
CONFIG = f"https://raw.githubusercontent.com/SeerAPI/config-sources/{CONFIG_REV}/html5/xml/equip.json"
ACHIEVEMENTS = f"https://raw.githubusercontent.com/SeerAPI/config-sources/{CONFIG_REV}/unity/achievements.json"
STATS = ("atk", "def", "sp_atk", "sp_def", "spd", "hp")
LABELS = ("攻击", "防御", "特攻", "特防", "速度", "体力")
SCOPES = {0: "", 1: "仅玩家对战", 2: "仅 BOSS 战"}


def _fetch(url):
    with urllib.request.urlopen(url, timeout=30) as response:
        return json.load(response)


def _pack(attr):
    if attr and any(attr.get(k) for k in STATS):
        return [int(attr["percent"]), *(attr[k] for k in STATS)]
    return []

def achievement_titles(config):
    """Use the title and its originating achievement together; two historic titles share ID 79."""
    result = {}
    for category in config["achievement_rules"]["type"]:
        for group in category["branches"]:
            for branch in group["branch"]:
                for rule in branch["rule"]:
                    if rule["spe_name_bonus"] and rule["title"]:
                        key = (rule["spe_name_bonus"], rule["title"].replace("|", ""))
                        result[key] = rule
    return result


def title_rule(rules, title_id, name):
    # api-data gives the second historical #79 a disambiguating directory key (10079).
    source_id = 79 if title_id == 10079 else title_id
    return rules[source_id, name.replace("|", "")]


def title_art_id(rule):
    return rule["spe_name_bonus"] if int(rule["title_color"] or "0", 16) else 0


def refresh():
    def rows(kind):
        entries = _fetch(f"{API}/{kind}/id/shards/0000.json")
        return sorted((v for k, v in entries.items() if k.isdigit()), key=lambda v: v["id"])

    raw_equips = _fetch(CONFIG)["Equips"]["Equip"]
    suit_scopes = {e["SuitID"]: e["Occasion"] for e in raw_equips if e.get("SuitID")}
    result = {"suits": [], "parts": [], "titles": []}
    for item in rows("suit"):
        b = item["bonus"]
        if b:
            desc = b["desc"].strip()
            scope = suit_scopes.get(item["id"], 1 if "PVE无效" in desc or "仅限赛尔与赛尔" in desc
                                    else 2 if "仅限赛尔与BOSS" in desc else 0)
            result["suits"].append([item["id"], desc, _pack(b["attribute"]), scope,
                                    [p["id"] for p in b["effective_pets"]]])
    for item in rows("equip"):
        b = item["bonus"]
        if b and b["desc"]:
            other = b["other_attribute"] or {}
            result["parts"].append([item["id"], b["desc"].strip(), _pack(b["attribute"]),
                                    (item["occasion"] or {}).get("id", 0),
                                    [other.get(k, 0) for k in ("hit_rate", "dodge_rate", "crit_rate")]])
    achievements = achievement_titles(_fetch(ACHIEVEMENTS))
    for item in rows("title"):
        # This table uses the title ID (APK spe_name_bonus), independent of costume items.
        rule = title_rule(achievements, item["id"], item["name"])
        if bool(rule["ability_title"]) != item["is_ability_bonus"]:
            raise ValueError(f"Ability classification mismatch for title {item['id']}")
        result["titles"].append([item["id"], item["name"], item["ability_desc"] or "",
                                 _pack(item["attr_bonus"]), bool(rule["ability_title"]),
                                 rule["desc"], rule["proicon"], title_art_id(rule)])
    with SOURCE.open("w", encoding="utf-8", newline="\n") as out:
        out.write("{\n")
        for i, (name, records) in enumerate(result.items()):
            if i:
                out.write(",\n")
            out.write(f'"{name}":[\n')
            out.write(",\n".join(json.dumps(row, ensure_ascii=False, separators=(",", ":")) for row in records))
            out.write("\n]")
        out.write("\n}\n")


# Values are percentages unless a name includes Bp (basis points), a count or a denominator.
# Each entry pairs machine-readable conditions with the exact part of the description
# that the duel can evaluate. Persist the unmodeled clauses for the UI and battle log.
SUIT_RULES = {
    355: ({"EndHeal": 50}, "每回合结束回复50点体力"),
    356: ({"Hit": 7}, "命中率+7%"),
    357: ({"ReflectDivisor": 10}, "受到攻击反弹实际伤害的1/10"),
    365: ({"Red": 30, "FirstRed": 30}, "攻击伤害+30%，先出手时合计+60%"),
    371: ({"Reduce": 10}, "受到攻击伤害减少10%"),
    372: ({"Dodge": 30}, "闪避率+30%"),
    376: ({"ReflectDivisor": 4}, "受到攻击反弹实际伤害的1/4"),
    377: ({"Red": 40, "CritBp": 1250}, "攻击伤害+40%，暴击率+1/8"),
    378: ({}, ""),
    379: ({"IncomingHitLoss": 15}, "对手技能命中率下降15%"),
    380: ({"EndDefStages": 1}, "每回合结束防御、特防等级+1"),
    381: ({"EndAtkStages": 1}, "每回合结束攻击、特攻等级+1"),
    382: ({"RisingFixedHp": 5, "RisingRedStatus": 10}, "攻击命中追加对手最大体力的5%至30%，属性技能生效累计攻击增伤10%至30%"),
    383: ({"FixedOnAttack": 200, "FixedChance": 20}, "攻击命中有20%概率追加200点固定伤害"),
    387: ({"IgnoreDefense": 15}, "攻击忽略对手防御、特防值的15%"),
    389: ({"Red": 30, "CritLowTargetBp": 2500}, "攻击伤害+30%，对手体力低于一半时暴击率+1/4"),
    391: ({"DrainOnHitDivisor": 5}, "受到攻击时吸取对手当前体力的1/5"),
    392: ({"CritBp": 700}, "暴击率+7%"),
    393: ({"CritRed": 15, "RisingCritBp": 625, "BeforeNoncritHp": 13},
          "暴击伤害+15%，攻击暴击率从+1/16逐次升至+4/16，未暴击时伤害前追加自身最大体力的13%"),
    400: ({"Hit": 5, "NextRangeMin": 15}, "命中率+5%，攻击命中后可试算下回合增伤的15%及30%端点"),
    401: ({"FirstRed": 70}, "先出手时攻击伤害+70%"),
    402: ({"GrowingAttackRed": 15}, "首次攻击增伤15%，以后每次增加5个百分点，最高30%"),
    404: ({"EnemyDefenseLoss": 15, "EnemySpeedLoss": 10, "EnemyHealLoss": 30,
           "VenomChance": 30, "VenomHealthPercent": 15, "VenomMissRed": 30},
          "使对手双防降低15%、速度降低10%、回复减少30%。使用攻击技能有30%概率追加对手最大体力15%的百分比伤害，对手未受到该附伤时本回合攻击增伤30%"),
    411: ({"EndHeal": 50}, "每回合结束回复50点体力"),
    413: ({"FixedOnAttack": 2020, "FixedChance": 1}, "攻击命中有1%概率追加2020点固定伤害"),
    415: ({"CritBp": 500, "Hit": 5}, "命中率+5%，暴击率+5%"),
    421: ({"CritRed": 15, "CritBp": 625}, "暴击伤害+15%，攻击暴击率+1/16"),
    423: ({"Hit": 4}, "命中率+4%"),
    425: ({"FixedOnAttack": 120, "DoubleFixedPet": 4237}, "攻击命中追加120点固定伤害，乾古通兽追加240点"),
    427: ({"OpeningDodge": 1, "LowEndDodgeDivisor": 6, "OpeningMissedDodgeReduce": 20},
          "登场回合闪避率提升至100%，未能闪避的攻击减伤20%；回合结束体力低于1/6时，下回合闪避率提升至100%"),
    428: ({"ReduceHighHp": 15}, "体力高于一半时受到的攻击伤害减少15%"),
    429: ({"SmallHitReturn": 300, "NextHitRed": 40, "OpeningHealDivisor": 4, "QuietNextHp": 15},
          "受到低于300的攻击伤害反击300点，否则下次攻击增伤40%；登场回合受击后回复1/4，整回合未受击则下回合攻击追加自身最大体力15%"),
    430: ({"FirstRed": 13}, "先出手时攻击伤害+13%"),
    431: ({"FirstRed": 13}, "先出手时攻击伤害+13%"),
    437: ({"Heal": 15, "HealLowStart": 15}, "回复效果提升15%，回合开始体力低于一半时提升30%"),
    438: ({"CritBp": 1400}, "攻击暴击率+14%"),
    442: ({"FullStartRed": 20, "InjuredStartCritBp": 625}, "回合开始时满血则攻击增伤20%，否则暴击率+1/16"),
    446: ({"OpeningCrit": 1, "OnCritHealLoss": 75, "NoncritMissingHp": 25},
          "登场当回合攻击必暴；暴击后对手当回合回复减少75%，普通攻击后追加对手已损失体力的25%，未造成伤害时两项同时生效"),
    447: ({"Red": 10, "HighRed": 10, "FixedOnAttack": 100, "HighFixed": 100,
           "Reduce": 10, "ReduceLowHp": 10, "HealOnHit": 100, "HealOnHitLow": 100},
          "攻击增伤10%并追加100固定伤害，体力高于一半时翻倍；受到攻击减伤10%并回复100，体力低于一半时翻倍"),
    448: ({"Red": 40, "FirstAttackCrit": 1, "OpeningShield": 300},
          "攻击增伤40%，首发获得300点护盾，首次攻击必暴"),
    458: ({"Red": 15, "CriticalExtraRed": 15}, "普通攻击增伤15%，暴击时增伤30%"),
    435: ({"VictoryStep": 4}, "每层胜天之力攻击增伤4%、受到固定及百分比伤害减少2%，最多10层。使用技能后回合末获得1层，对手未使用则翻倍；攻击低于300按层吸取对手最大体力的2%，达到300则按层追加实际伤害的4%"),
    462: ({"Red": 40, "OpeningBarrierUnit": 50}, "攻击伤害+40%；首回合存活时每损失10%体力获得50护罩（最多300），每50护罩使本次在场额外增伤10%（最多40%）；回合开始无护罩时固定和百分比减伤5%至25%"),
    465: ({"CritRed": 35, "CritBp": 2500}, "暴击伤害+35%，暴击率+1/4"),
    474: ({"Reduce": 10, "ReduceCrit": 10}, "受到普通攻击减伤10%，受到暴击减伤20%"),
    477: ({"Red": 25, "LowTargetAutoCrit": 1}, "攻击伤害+25%，对手体力低于一半时必暴"),
}

PENDING = {
    375: "攻击附带害怕需要异常状态与抗性判定",
    378: "7%抵挡的伤害种类及与多段攻击的交互尚未核实",
    387: "受到攻击后的麻痹及未触发时扣减最大体力",
    391: "异常免疫、未触发后的逐次累积与三类伤害减免",
    400: "下回合攻击增伤15%至30%的分布未公开",
    403: "队友阵亡后的 BOSS 瞬杀需要多人队伍",
    427: "对手处于异常状态时的追加伤害",
    429: "换宠继承下次攻击增伤",
    435: "单挑没有场下队友的阵亡与换宠",
    447: "无异常状态时忽略对手10点速度",
    476: "单项抗性触发、异常持续时间与递减回复",
}

TITLE_RULES = {
    152: ({"CritBp": 1000}, "按手册说明暴击率+10%"),
    244: ({"CritBp": 1400}, "按手册说明暴击率+14%"),
    304: ({"PvpCritBp": 1500}, "玩家对战暴击率+15%"),
    307: ({"SpeedStageOnHit": 1}, "受到攻击伤害时速度等级+1"),
    311: ({"Red": 50}, "月玲珑攻击增伤50%"),
    312: ({"TitleFixed": 66}, "攻击命中追加66点固定伤害"),
    327: ({"PvpCritBp": 1600}, "玩家对战暴击率+16%"),
}

# Historical conditions cannot be represented by the preview's first turn alone.
# For Tianzun the text publishes only two bounds. Its sampling rule is unknown.
PREVIEW_BOOSTS = {
    382: [0, 10, 20, 30], 400: [0, 15, 30], 402: [15, 20, 25, 30], 404: [0, 30],
    429: [0, 40], 435: list(range(0, 41, 4)), 462: [40, 50, 60, 70, 80],
}


def _make(kind, id_, name, desc, attr=(), scope=0, owners=(), parts=(), eye=0,
          rules=None, applied="", pending="", extra=None, ability=False, achievement="", icon=0, required_suit=0):
    values = list(attr[1:])
    labels = [label + "+" + str(value) + ("%" if attr[0] else "")
              for label, value in zip(LABELS, values) if value]
    if len(labels) == 6 and len(set(values)) == 1:
        labels = ["全属性+" + str(values[0]) + ("%" if attr[0] else "")]
    applied = "；".join(filter(None, ["、".join(labels), applied, extra]))
    if applied and scope:
        applied = SCOPES[scope] + " · " + applied
    if owners and applied:
        owner_names = {1791: "哈克萨斯", 300: "谱尼", 2931: "奇牙", 2967: "奇拉比",
                       2986: "奇拉美", 4032: "六界御神", 3681: "月玲珑"}
        applied = "／".join(owner_names.get(i, str(i)) for i in owners) + "专属 · " + applied
    return dict(Id=id_, Name=name.replace("|", ""), ArtId=0 if kind == "title" else id_,
                Description=desc, Source=f"https://api.seerapi.com/v1/{kind}/{id_}",
                IsAbility=ability, Achievement=achievement, AchievementIconId=icon, RequiredSuitId=required_suit,
                Applied=applied, Pending=pending, Scope=scope, Owners=owners, PartIds=parts, EyePart=eye,
                Flat=values if attr and not attr[0] else [], Percent=values if attr and attr[0] else [],
                Rules=rules or {})


def build():
    raw = json.loads(SOURCE.read_text("utf-8"))
    suits = {s[0]: s for s in raw["suits"]}
    bonuses = {p[0]: p for p in raw["parts"]}
    catalog = ROOT / "data/equipment"
    parts = {p["id"]: p for p in json.loads((catalog / "parts.json").read_text("utf-8"))}
    result = {"Suits": [], "Eyewear": [], "Titles": []}
    for s in json.loads((catalog / "suits.json").read_text("utf-8")):
        id_ = s["id"]
        eye = next((p for p in s["parts"] if parts[p]["slot"] == "eye"), 0)
        _, desc, attr, scope, owners = suits.get(id_, [id_, "外观套装", [], 0, []])
        rules, applied = SUIT_RULES.get(id_, ({}, ""))
        rules = rules.copy()
        extra = []
        for part_id in s["parts"]:
            # The head bonus belongs to the individual helmet, and wearing the
            # complete set activates it once. Other pieces repeat the set text.
            if part_id in bonuses:
                _, text, part_stats, part_scope, other = bonuses[part_id]
                if not any(other) and not part_stats:
                    continue
                if part_stats or part_scope not in (0, scope) or other[1:] != [0, 0]:
                    raise ValueError(f"Review independent outfit bonus {part_id}: {text}")
                rules["Hit"] = rules.get("Hit", 0) + other[0]
                extra.append(parts[part_id]["name"] + "命中率+" + str(other[0]) + "%")
        if id_ in suits and not (attr or rules or id_ in PENDING):
            raise ValueError(f"Unclassified suit bonus {id_}")
        suit = _make("suit", id_, s["name"], desc, attr, scope, owners,
                     s["parts"], eye, rules, applied, PENDING.get(id_, ""), "，".join(extra), ability=id_ in suits)
        suit["PreviewBoosts"] = PREVIEW_BOOSTS.get(id_, [])
        result["Suits"].append(suit)
    for id_, p in parts.items():
        if p["slot"] != "eye":
            continue
        _, desc, attr, scope, other = bonuses.get(id_, (id_, "外观目镜", [], 0, (0, 0, 0)))
        required_suit = p.get("bonus_suit", 0) if id_ not in bonuses else 0
        if required_suit:
            desc = "配齐" + next(s["Name"] for s in result["Suits"] if s["Id"] == required_suit) + "时生效"
        rules = {k: n for k, n in zip(("Hit", "Dodge", "CritBp"), (other[0], other[1], other[2]*100)) if n}
        result["Eyewear"].append(_make("equip", id_, p["name"], desc, attr, scope, rules=rules,
                                      applied=desc if any(other) else "", ability=id_ in bonuses or bool(required_suit),
                                      required_suit=required_suit))
    for id_, name, desc, attr, ability, achievement, icon, art_id in raw["titles"]:
        rules, applied = TITLE_RULES.get(id_, ({}, ""))
        pending = desc if ability and not (rules or attr) else ""
        if id_ == 244:
            pending = "不同端对 BOSS 的暴击率实测有差异"
        title = _make("title", id_, name, desc or "外观称号", attr, 1 if id_ == 312 else 0,
                      [3681] if id_ == 311 else [], rules=rules, applied=applied, pending=pending,
                      ability=ability, achievement=achievement, icon=icon)
        title["TitleArtId"] = art_id
        result["Titles"].append(title)
    return result


if __name__ == "__main__":
    import argparse
    parser = argparse.ArgumentParser()
    parser.add_argument("--refresh", action="store_true", help="download the two pinned upstream snapshots")
    if parser.parse_args().refresh:
        refresh()
    print({kind: len(rows) for kind, rows in build().items()})
