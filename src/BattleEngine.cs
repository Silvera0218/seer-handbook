using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

public sealed class BattleFighter
{
    public readonly BattleBuild Build;
    public readonly BattlePet Pet;
    public readonly int[] Stats, Pp;
    public readonly int[] Stage = new int[6]; // Attack, Defense, SpA, SpD, Speed, Accuracy
    public int Hp, NextSlot;

    public BattleFighter(BattleCatalog db, BattleBuild build)
    {
        Stats = db.Stats(build);
        Hp = Stats[5];
        Build = build;
        Pet = db.Pets[build.PetId];
        Pp = build.MoveIds.Select(id => id == 0 ? 0 : db.Moves[id].Pp).ToArray();
    }

    public int EffectiveStat(int index)
    {
        int stage = Stage[index];
        return Math.Max(1, stage < 0 ? Stats[index] * 2 / (2 - stage) : Stats[index] * (2 + stage) / 2);
    }

    public int Hurt(int amount)
    {
        int loss = Math.Min(Hp, Math.Max(0, amount));
        Hp -= loss;
        return loss;
    }

    public int Heal(int amount)
    {
        if (Hp == 0) return 0;
        int healed = Math.Min(Stats[5] - Hp, Math.Max(0, amount));
        Hp += healed;
        return healed;
    }
}

public enum BattlePolicy { Selected, Rotation }

public sealed class BattleResult
{
    public int LeftHp, RightHp, Rounds;
    public string Outcome;
    public readonly List<string> Log = new List<string>();
}

public static class BattleEngine
{
    static readonly string[] StageNames = { "攻击", "防御", "特攻", "特防", "速度", "命中" };
    static readonly double[] NegativeAccuracy = { 1, 0.85, 0.70, 0.55, 0.45, 0.35, 0.25 };
    static readonly Dictionary<int, int> ParameterCounts = new Dictionary<int, int> {
        {1,0}, {2,0}, {3,0}, {4,3}, {5,3}, {6,1}, {8,0}, {29,1}, {31,2}, {33,0}, {37,2}, {43,1}
    };

    public static bool Supports(int[] effect)
    {
        int size;
        if (effect.Length == 0 || !ParameterCounts.TryGetValue(effect[0], out size) || size + 1 != effect.Length) return false;
        switch (effect[0])
        {
            case 4: case 5: return effect[1] >= 0 && effect[1] < 6 && effect[2] >= 0 && effect[2] <= 100;
            case 6: case 43: return effect[1] > 0;
            case 31: return effect[1] >= 1 && effect[2] >= effect[1] && effect[2] <= 100;
            case 37: return effect[1] > 0 && effect[2] > 0;
            default: return true;
        }
    }

    public static double Accuracy(BattleFighter user, BattleSkill move)
    {
        if (move.MustHit) return 100;
        int stage = user.Stage[5];
        double multiplier = stage < 0 ? NegativeAccuracy[-stage] : 1 + 0.5 * stage;
        return Math.Min(100, move.Hit * multiplier);
    }

    public static int[] HitRange(BattleSkill move)
    {
        var count = move.Effects.FirstOrDefault(e => Supports(e) && e[0] == 31);
        return count == null ? new[] { 1, 1 } : new[] { count[1], count[2] };
    }

    public static int Damage(BattleCatalog db, BattleFighter source, BattleFighter target,
                             BattleSkill move, int roll, bool critical, int hits)
    {
        if (!move.IsAttack || move.Power <= 0) return 0;
        decimal power = move.Power;
        foreach (var effect in move.Effects.Where(Supports))
        {
            if (effect[0] == 2 && target.Hp * 2 < target.Stats[5]) power *= 2;
            if (effect[0] == 37 && (long)source.Hp * effect[1] < source.Stats[5]) power *= effect[2];
        }
        int attack = move.Category == 1 ? 0 : 2;
        decimal baseDamage = (source.Build.Level * 0.4m + 2) * power * source.EffectiveStat(attack)
                           / target.EffectiveStat(attack + 1) / 50 + 2;
        decimal typedDamage = baseDamage * (decimal)db.SameType(source.Pet.Type, move.Type)
                            * (decimal)db.Factor(move.Type, target.Pet.Type);
        // Tested order for basic red damage: truncate after typing, after the roll,
        // and before multiplying by the fixed number of critical/multiple hits.
        int perHit = (int)(decimal.Floor(typedDamage) * roll / 255);
        int red = perHit * (critical ? 2 : 1) * hits;
        if (move.Effects.Any(e => Supports(e) && e[0] == 8))
            return Math.Min(red, Math.Max(0, target.Hp - 1));
        return red;
    }

    public static string UnknownEffects(BattleSkill move)
    {
        var labels = move.Effects.Where(e => !Supports(e) && e.Length > 0)
            .Select(e => Math.Abs(e[0]).ToString()).Distinct().ToList();
        if (move.Hidden) labels.Add("隐藏效果");
        return string.Join("、", labels);
    }

    static int PickSlot(BattleFighter fighter, BattlePolicy policy, int selected)
    {
        if (policy == BattlePolicy.Selected) return selected >= 0 && selected < 5 && fighter.Pp[selected] > 0 ? selected : -1;
        for (int offset = 0; offset < 5; offset++)
        {
            int slot = (fighter.NextSlot + offset) % 5;
            if (fighter.Pp[slot] > 0)
            {
                fighter.NextSlot = (slot + 1) % 5;
                return slot;
            }
        }
        return -1;
    }

    static bool LeftActsFirst(BattleSkill leftMove, BattleSkill rightMove, BattleFighter left, BattleFighter right, bool leftOwnsRoom)
    {
        if (rightMove == null) return true;
        if (leftMove == null) return false;
        if (leftMove.Priority != rightMove.Priority) return leftMove.Priority > rightMove.Priority;
        int a = left.EffectiveStat(4), b = right.EffectiveStat(4);
        return a != b ? a > b : leftOwnsRoom;
    }

    static void ApplyEffects(BattleFighter user, BattleFighter target, BattleSkill move,
                             int actualDamage, Random rng, List<string> notes)
    {
        foreach (var effect in move.Effects.Where(Supports))
        {
            int recovered = 0;
            switch (effect[0])
            {
                case 1: recovered = user.Heal(actualDamage / 2); break;
                case 43: recovered = user.Heal(user.Stats[5] / effect[1]); break;
                case 3:
                    for (int i = 0; i < 6; i++) user.Stage[i] = Math.Max(0, user.Stage[i]);
                    notes.Add("解除自身弱化"); break;
                case 4: case 5:
                    var changed = effect[0] == 4 ? user : target;
                    if (changed.Hp > 0 && rng.Next(100) < effect[2])
                    {
                        int stat = effect[1];
                        changed.Stage[stat] = Math.Max(-6, Math.Min(6, changed.Stage[stat] + effect[3]));
                        notes.Add(changed.Pet.Name + StageNames[stat] + "等级 " + changed.Stage[stat].ToString("+0;-0;0"));
                    }
                    break;
                case 6: notes.Add("反伤 " + user.Hurt(actualDamage / effect[1])); break;
                case 29: notes.Add("固定伤害 " + target.Hurt(effect[1])); break;
                case 33:
                    for (int i = 0; i < 6; i++) target.Stage[i] = Math.Min(0, target.Stage[i]);
                    notes.Add("消除对手强化"); break;
            }
            if (recovered > 0) notes.Add("回复 " + recovered);
        }
    }

    static string Act(BattleCatalog db, BattleFighter user, BattleFighter target, int slot, Random rng)
    {
        if (slot < 0) return user.Pet.Name + "　PP 已耗尽";
        var move = db.Moves[user.Build.MoveIds[slot]];
        user.Pp[slot]--;
        string label = user.Pet.Name + " · " + move.Name;
        if (rng.NextDouble() * 100 >= Accuracy(user, move)) return label + "　未命中";
        int[] range = HitRange(move);
        int hits = range[0] == range[1] ? range[0] : rng.Next(range[0], range[1] + 1);
        bool critical = move.IsAttack && move.Power > 0 && rng.Next(16) < move.Crit;
        int red = Damage(db, user, target, move, rng.Next(217, 256), critical, hits);
        int actual = target.Hurt(red);
        var notes = new List<string>();
        if (move.IsAttack)
        {
            string hit = (critical ? "暴击 " : "红伤 ") + red;
            if (hits > 1) hit += "（" + hits + "击合计）";
            notes.Add(hit);
            int defense = move.Category == 1 ? 1 : 3;
            if (critical && actual > 0 && target.Stage[defense] > 0) target.Stage[defense] = 0;
        }
        ApplyEffects(user, target, move, actual, rng, notes);
        if (move.Hidden || move.Effects.Any(e => !Supports(e))) notes.Add("部分特效未计");
        if (notes.Count == 0) notes.Add("无面板伤害");
        return label + "　" + string.Join(" · ", notes);
    }

    public static BattleResult Simulate(BattleCatalog db, BattleBuild a, BattleBuild b,
                                       int slotA, int slotB, BattlePolicy policy, int seed, bool leftOwnsRoom)
    {
        var left = new BattleFighter(db, a);
        var right = new BattleFighter(db, b);
        if (left.Pp.All(v => v == 0) || right.Pp.All(v => v == 0))
            throw new FormatException("双方各需至少一个有 PP 的技能。");
        if (policy == BattlePolicy.Selected && (slotA < 0 || slotA >= 5 || left.Pp[slotA] == 0 ||
                                              slotB < 0 || slotB >= 5 || right.Pp[slotB] == 0))
            throw new FormatException("请为双方选择可用的出战技能。");
        var result = new BattleResult();
        var rng = new Random(seed);
        for (int round = 1; round <= 100; round++)
        {
            int ls = PickSlot(left, policy, slotA), rs = PickSlot(right, policy, slotB);
            if (ls < 0 && rs < 0) break;
            var lm = ls < 0 ? null : db.Moves[a.MoveIds[ls]];
            var rm = rs < 0 ? null : db.Moves[b.MoveIds[rs]];
            bool first = LeftActsFirst(lm, rm, left, right, leftOwnsRoom);
            var opening = first ? left : right;
            var reply = first ? right : left;
            var entry = new StringBuilder();
            entry.AppendLine("第 " + round + " 回合");
            entry.AppendLine((first ? "我方　" : "对方　") + Act(db, opening, reply, first ? ls : rs, rng));
            if (opening.Hp > 0 && reply.Hp > 0)
                entry.AppendLine((first ? "对方　" : "我方　") + Act(db, reply, opening, first ? rs : ls, rng));
            entry.AppendFormat("剩余体力　我方 {0}/{1}　对方 {2}/{3}", left.Hp, left.Stats[5], right.Hp, right.Stats[5]);
            result.Log.Add(entry.ToString());
            result.Rounds = round;
            if (left.Hp == 0 || right.Hp == 0) break;
        }
        result.LeftHp = left.Hp;
        result.RightHp = right.Hp;
        if (left.Hp == 0 && right.Hp == 0) result.Outcome = "双方倒下";
        else if (right.Hp == 0) result.Outcome = "我方获胜";
        else if (left.Hp == 0) result.Outcome = "对方获胜";
        else result.Outcome = result.Rounds == 100 ? "达到回合上限" : "可用 PP 耗尽";
        return result;
    }
}
