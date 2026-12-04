"""Compile the shared loadout and 1v1 data. Input tables remain read-only."""
import ast
import json
from pathlib import Path
import battle_equipment
from mark_fields import horn_count, stat_entry_count


ROOT = Path(__file__).resolve().parents[1]
STATS = ("Atk", "Def", "SpAtk", "SpDef", "Spd", "HP")


def _values(value):
    if isinstance(value, (list, dict)):
        return value
    return ast.literal_eval(value or "[]")


def _combine(left, right):
    if left == right == 2:
        return 4
    return (left + right) / (4 if left == 0 or right == 0 else 2)


def _type_data(rows):
    source = json.loads((ROOT / "data/battle/type-relations.json").read_text("utf-8"))
    rows = sorted(rows, key=lambda row: row["id"])
    parts = [_values(row["en"]) for row in rows]

    def matchup(attack, defend):
        if len(attack) == 1:
            hits = [source[attack[0]][d] for d in defend]
            return hits[0] if len(hits) == 1 else _combine(*hits)
        hits = [_combine(source[attack[0]][d], source[attack[1]][d]) for d in defend]
        return sum(hits) / len(hits)

    return [
        dict(Id=row["id"], Name=row["cn"], Parts=[int(p) for p in row["att"].split()] or [row["id"]],
             Factors=[matchup(attack, defense) for defense in parts])
        for row, attack in zip(rows, parts)
    ]


def _learned(raw, column, skill_ids):
    values = _values(raw[column])
    for group, skills in values.items():
        if isinstance(skills, dict):
            skills = [skills]
        for skill in skills or []:
            if skill["ID"] in skill_ids:
                yield skill["ID"], skill["Rec"], group


def _pet_data(tables, skill_ids):
    result = []
    for row in tables["pets"]:
        base = [int(row[k] or 0) for k in STATS]
        if min(base) <= 0:
            continue  # Cosmetic rows have no independent battle stats.
        learn = list(_learned(row, "LearnableMoves", skill_ids))
        fifth = [i for col in ("ExtraMoves", "SpExtraMoves", "ShowExtraMoves")
                 for i, _, _ in _learned(row, col, skill_ids)]
        advance = [int(row["New" + k] or 0) for k in STATS]
        result.append(dict(Id=row["ID"], Name=row["Name"].strip(), Type=row["Type"], Base=base,
                           Advanced=advance if min(advance) > 0 else [],
                           Regular=list(dict.fromkeys(i for i, _, g in learn if g != "AdvMove")),
                           AdvancedMoves=list(dict.fromkeys(i for i, _, g in learn if g == "AdvMove")),
                           Fifth=list(dict.fromkeys(fifth)),
                           Recommended=list(dict.fromkeys(i for i, rec, _ in learn if rec))))
    return result


def _skill_data(tables):
    counts = {row["id"]:row["args_num"] for row in tables["effect"]}
    skills = []
    for row in tables["moves"]:
        ids, args = _values(row["side_effect"]), _values(row["side_effect_arg"])
        cursor = 0
        chunks = []
        for effect in ids:
            length = counts.get(effect)
            if length is None or cursor + length > len(args):
                # Keep effects visible as unresolved if their slices cannot be decoded.
                chunks = [[-abs(code)] for code in ids]
                break
            chunks.append([effect, *args[cursor:cursor + length]])
            cursor += length
        if ids and cursor != len(args):
            chunks = [[-abs(code)] for code in ids]
        skills.append(dict(Id=row["id"], Name=row["name"].strip(), Type=row["type"], Category=row["category"],
                           Power=row["power"], Pp=row["max_pp"], Hit=row["accuracy"],
                           MustHit=bool(row["must_hit"]), Crit=row["crit_rate"], Priority=row["priority"],
                           Effects=chunks, Hidden=bool(row.get("hide", ""))))
    return skills


def _marks(tables):
    # The raw APK's Type=3 MaxAttriValue already contains the hidden bonus.
    # The Unity dump stores max_attri_value and extra_attri_value separately.
    source = ROOT / "data/equipment/marks.json"
    if source.exists():
        rows = json.loads(source.read_text("utf-8-sig"))
        for row in rows:
            kind = row["type"]
            if kind == 0:
                stats = _values(row.get("arg"))
            elif kind == 3:
                full = _values(row.get("max_attri_value"))
                extra = _values(row.get("extra_attri_value")) or [0] * 6
                stats = [int(a) + int(b) for a, b in zip(full, extra)]
            else:
                continue
            if len(stats) == 6 and any(stats):
                base = row.get("base_attri_value")
                arg = row.get("arg")
                yield dict(Id=row["id"], Name=row["des"], Stats=stats, Limit=row.get("level", 100),
                           Owners=_values(row.get("monster_id")), Type=kind, Quality=row["quality"],
                           Horns=horn_count(kind, base, arg), StatEntries=stat_entry_count(kind, base, arg),
                           HiddenEntries=_hidden_entries(base, row.get("extra_attri_value"), stats), Copies=row.get("max", 99))
        return
    for row in tables["MintMark"]:
        if row["Type"] not in (0, 3):
            continue
        stats = _values(row["MaxAttriValue"] or "[]") or _values(row["AttriValue"])
        if len(stats) == 6 and any(stats):
            yield dict(Id=row["ID"], Name=row["Des"], Stats=stats, Limit=row["Level"],
                       Owners=_values(row["MonsterID"]), Type=row["Type"], Quality=row["Quality"],
                       Horns=horn_count(row["Type"],row["BaseAttriValue"],row["AttriValue"]),
                       StatEntries=stat_entry_count(row["Type"],row["BaseAttriValue"],row["AttriValue"]),
                       HiddenEntries=_hidden_entries(row["BaseAttriValue"],row["ExtraAttriValue"],stats), Copies=row["Max"])


def _hidden_entries(base, extra, stats):
    initial, hidden = _values(base), _values(extra)
    values = zip(initial, hidden, stats)
    return [i for i, (initial_value, hidden_value, full_value) in enumerate(values)
            if initial_value == 0 and hidden_value != 0 and hidden_value == full_value]


def write_battle(archive, tables, equipment=None):
    skills = _skill_data(tables)
    pets = _pet_data(tables, {s["Id"] for s in skills})
    usable = {i for p in pets for key in ("Regular", "AdvancedMoves", "Fifth") for i in p[key]}
    data = dict(Pets=pets, Moves=[s for s in skills if s["Id"] in usable],
                Marks=list(_marks(tables)), Types=_type_data(tables["skillTypes"]))
    data.update(battle_equipment.build() if equipment is None else equipment)
    archive.writestr("battle.json", json.dumps(data, ensure_ascii=False, separators=(",", ":")))
