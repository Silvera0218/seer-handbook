using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;

public sealed class BattleBuild
{
    public int PetId { get; set; }
    public int Level { get; set; }
    public int Iv { get; set; }
    public int NatureId { get; set; }
    public int[] Effort { get; set; }
    public int[] MarkIds { get; set; }
    public int[] MoveIds { get; set; }
    public bool Awaken { get; set; }
    public int SuitId { get; set; }
    public int TitleId { get; set; }
    public int EyewearId { get; set; }
}

public sealed class BattlePet
{
    public int Id { get; set; }
    public string Name { get; set; }
    public int Type { get; set; }
    public int[] Base { get; set; }
    public int[] Advanced { get; set; }
    public int[] Regular { get; set; }
    public int[] AdvancedMoves { get; set; }
    public int[] Fifth { get; set; }
    public int[] Recommended { get; set; }
}

public sealed class BattleSkill
{
    public int Id { get; set; }
    public string Name { get; set; }
    public int Type { get; set; }
    public int Category { get; set; }
    public int Power { get; set; }
    public int Pp { get; set; }
    public int Hit { get; set; }
    public bool MustHit { get; set; }
    public int Crit { get; set; } // numerator out of 16
    public int Priority { get; set; }
    public int[][] Effects { get; set; }
    public bool Hidden { get; set; }
    public bool IsAttack { get { return Category == 1 || Category == 2; } }
    public int Accuracy { get { return MustHit ? 100 : Hit; } }
}

public sealed class BattleMark
{
    public int Id { get; set; }
    public string Name { get; set; }
    public int[] Stats { get; set; }
    public int[] Owners { get; set; }
    public int Limit { get; set; }
    public int Type { get; set; }
    public int Quality { get; set; }
    public int Horns { get; set; }
    public int? StatEntries { get; set; }
    public int[] HiddenEntries { get; set; }
    public int Copies { get; set; }
    public bool Fits(int petId, int level)
    {
        return level >= Limit && (Owners.Length == 0 || Owners.Contains(petId));
    }
}

public sealed class BattleType
{
    public int Id { get; set; }
    public string Name { get; set; }
    public int[] Parts { get; set; }
    public double[] Factors { get; set; }
}

public sealed class BattleData
{
    public BattlePet[] Pets { get; set; }
    public BattleSkill[] Moves { get; set; }
    public BattleMark[] Marks { get; set; }
    public BattleType[] Types { get; set; }
    public BattleBonusChoice[] Suits { get; set; }
    public BattleBonusChoice[] Titles { get; set; }
    public BattleBonusChoice[] Eyewear { get; set; }
}

public sealed class BattleCatalog
{
    public static readonly string[] Names = { "攻击", "防御", "特攻", "特防", "速度", "体力" };
    public static readonly string[] Natures = {
        "孤独", "固执", "调皮", "勇敢", "大胆", "顽皮", "无虑", "悠闲",
        "保守", "稳重", "马虎", "冷静", "沉着", "温顺", "慎重", "狂妄",
        "胆小", "急躁", "开朗", "天真", "害羞", "实干", "坦率", "浮躁", "认真"
    };
    static BattleCatalog cached;
    static string cachedJson;
    public readonly Dictionary<int, BattlePet> Pets;
    public readonly Dictionary<int, BattleSkill> Moves;
    public readonly Dictionary<int, BattleMark> Marks;
    public readonly Dictionary<int, BattleBonusChoice> Suits, Titles, Eyewear, AbilityTitles;
    readonly Dictionary<int, BattleType> types;
    readonly Dictionary<int, int> typeIndex;

    public BattleCatalog(BattleData data)
    {
        Pets = data.Pets.ToDictionary(x => x.Id);
        Moves = data.Moves.ToDictionary(x => x.Id);
        Marks = data.Marks.ToDictionary(x => x.Id);
        Suits = (data.Suits ?? new BattleBonusChoice[0]).ToDictionary(x => x.Id);
        Titles = (data.Titles ?? new BattleBonusChoice[0]).ToDictionary(x => x.Id);
        AbilityTitles = Titles.Values.Where(x => x.IsAbility).ToDictionary(x => x.Id);
        Eyewear = (data.Eyewear ?? new BattleBonusChoice[0]).ToDictionary(x => x.Id);
        types = data.Types.ToDictionary(x => x.Id);
        typeIndex = new Dictionary<int, int>();
        for (int i = 0; i < data.Types.Length; i++) typeIndex.Add(data.Types[i].Id, i);
    }

    public static BattleCatalog Load(string battleJson)
    {
        if (cached == null || cachedJson != battleJson)
        {
            var serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            cached = new BattleCatalog(serializer.Deserialize<BattleData>(battleJson));
            cachedJson = battleJson;
        }
        return cached;
    }

    public string TypeName(int id) { return types.ContainsKey(id) ? types[id].Name : "属性未收录"; }

    public double Factor(int attackType, int defenseType)
    {
        if (!types.ContainsKey(attackType) || !types.ContainsKey(defenseType))
            throw new FormatException("当前属性缺少克制数据。");
        return types[attackType].Factors[typeIndex[defenseType]];
    }

    public double SameType(int petType, int moveType)
    {
        return petType == moveType || types[petType].Parts.Contains(moveType) ? 1.5 : 1;
    }

    // Nature ordering follows the public calculator: for each raised stat, the other
    // four stats are lowered in stat order. The last five natures are neutral.
    public static int NaturePercent(int nature, int stat)
    {
        if (nature >= 20 || stat == 5) return 100;
        int up = nature / 4, down = nature % 4;
        if (down >= up) down++;
        return stat == up ? 110 : stat == down ? 90 : 100;
    }

    public string NatureLabel(int nature)
    {
        if (nature >= 20) return Natures[nature] + " · 均衡";
        var changes = Enumerable.Range(0, 5).OrderByDescending(i => NaturePercent(nature, i)).ToArray();
        return Natures[nature] + " · " + Names[changes[0]] + "↑ " + Names[changes[4]] + "↓";
    }

    public BattleBuild Default(int petId)
    {
        var build = new BattleBuild {
            PetId = petId, Level = 100, Iv = 31, NatureId = 21,
            MoveIds = new int[5], MarkIds = new int[3], Effort = new int[6]
        };
        BattlePet pet;
        if (!Pets.TryGetValue(petId, out pet)) return build;
        var candidates = pet.Recommended.Intersect(pet.Regular)
            .Concat(pet.Regular.OrderByDescending(id => Moves[id].Power)).Distinct().Take(4).ToArray();
        Array.Copy(candidates, build.MoveIds, candidates.Length);
        build.MoveIds[4] = pet.Fifth.FirstOrDefault();
        return build;
    }

    public IEnumerable<int> RegularMoves(BattleBuild build)
    {
        var pet = Pets[build.PetId];
        return build.Awaken ? pet.Regular.Concat(pet.AdvancedMoves).Distinct() : pet.Regular;
    }

    public void Validate(BattleBuild build)
    {
        BattlePet pet;
        if (build == null || !Pets.TryGetValue(build.PetId, out pet))
            throw new FormatException("此条目缺少独立种族值，请选择对应的精灵本体。");
        if (build.Level < 1 || build.Level > 100) throw new FormatException("等级范围为 1 至 100。");
        if (build.Iv < 0 || build.Iv > 31) throw new FormatException("个体值范围为 0 至 31。");
        if (build.NatureId < 0 || build.NatureId >= Natures.Length) throw new FormatException("请选择性格。");
        if (build.Effort == null || build.Effort.Length != 6 || build.Effort.Any(v => v < 0 || v > 255))
            throw new FormatException("每项学习力可分配 0 至 255 点。");
        if (build.Effort.Sum() > 510) throw new FormatException("学习力总和超过 510 点。");
        if (build.Awaken && pet.Advanced.Length != 6) throw new FormatException("此精灵缺少觉醒种族值。");
        if (build.MarkIds == null || build.MarkIds.Length != 3) throw new FormatException("刻印配置需要三个槽位。");
        foreach (var group in build.MarkIds.Where(id => id != 0).GroupBy(id=>id))
        {
            BattleMark mark;
            if (!Marks.TryGetValue(group.Key, out mark)) throw new FormatException("刻印数据缺失，请重新选择。");
            if (!mark.Fits(pet.Id, build.Level)) throw new FormatException(mark.Name + " 的精灵或等级条件未满足。");
            if (mark.Copies>0 && group.Count()>mark.Copies)throw new FormatException(mark.Name+" 超过配置表中的数量上限。");
        }
        if (build.MoveIds == null || build.MoveIds.Length != 5) throw new FormatException("技能配置需要四个普通槽和一个第五技能槽。");
        var chosen = build.MoveIds.Where(id => id != 0).ToArray();
        if (chosen.Length != chosen.Distinct().Count()) throw new FormatException("每个技能只能装入一个槽位。");
        if (build.MoveIds.Take(4).Where(id => id != 0).Except(RegularMoves(build)).Any())
            throw new FormatException("存在当前形态无法装入普通槽的技能。");
        if (build.MoveIds[4] != 0 && !pet.Fifth.Contains(build.MoveIds[4]))
            throw new FormatException("第五技能与当前精灵不匹配。");
        if ((build.SuitId != 0 && !Suits.ContainsKey(build.SuitId)) ||
            (build.TitleId != 0 && !Titles.ContainsKey(build.TitleId)) ||
            (build.EyewearId != 0 && !Eyewear.ContainsKey(build.EyewearId)))
            throw new FormatException("所选的套装、目镜或称号缺少游戏数据。");
        if (!CanWearEyewear(build.SuitId, build.EyewearId))
            throw new FormatException("这套服装占用眼部。请使用套装自带的眼饰，或选择其他套装。");
    }

    public bool CanWearEyewear(int suitId, int eyewearId)
    {
        if (suitId != 0 && !Suits.ContainsKey(suitId) || eyewearId != 0 && !Eyewear.ContainsKey(eyewearId)) return false;
        return suitId == 0 || eyewearId == 0 || Suits[suitId].EyePart == 0 || Suits[suitId].EyePart == eyewearId;
    }

    internal IEnumerable<BattleBonusChoice> SelectedBonuses(BattleBuild build)
    {
        if (build.SuitId != 0) yield return Suits[build.SuitId];
        if (build.EyewearId != 0 && (build.SuitId == 0 || Suits[build.SuitId].EyePart != build.EyewearId))
            yield return Eyewear[build.EyewearId];
        if (build.TitleId != 0) yield return Titles[build.TitleId];
    }

    public int[] Stats(BattleBuild build) { return Stats(build, BattleMode.PvP); }
    public int[] Stats(BattleBuild build, bool pvp) { return Stats(build, pvp ? BattleMode.PvP : BattleMode.PvE); }
    public int[] Stats(BattleBuild build, BattleMode mode) { return Stats(build, mode, true); }

    public int[] Stats(BattleBuild build, BattleMode mode, bool playerControlled)
    {
        Validate(build);
        var pet = Pets[build.PetId];
        var species = build.Awaken ? pet.Advanced : pet.Base;
        var stats = new int[6];
        for (int stat = 0; stat < stats.Length; stat++)
        {
            // Keep EV/4 fractional through the nature multiplier. 254 and 252 can differ.
            decimal value = (2 * species[stat] + build.Iv + build.Effort[stat] / 4m) * build.Level / 100;
            value += stat == 5 ? build.Level + 10 : 5;
            stats[stat] = (int)Math.Floor(value * NaturePercent(build.NatureId, stat) / 100);
        }
        foreach (int id in build.MarkIds.Where(mark => mark != 0))
            for (int stat = 0; stat < 6; stat++) stats[stat] += Marks[id].Stats[stat];
        if (playerControlled)
        {
            var active = SelectedBonuses(build).Where(b => b.IsActive(build.PetId, mode)).ToList();
            for (int i = 0; i < stats.Length; i++)
            {
                int flat = active.Sum(b => b.Flat.Length == 6 ? b.Flat[i] : 0);
                int percent = active.Sum(b => b.Percent.Length == 6 ? b.Percent[i] : 0);
                stats[i] = (stats[i] + flat) * (100 + percent) / 100;
            }
        }
        return stats;
    }
}
