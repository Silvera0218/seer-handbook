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
    public readonly BattleGear Gear;

    public BattleFighter(BattleCatalog db, BattleBuild build) : this(db, build, BattleMode.PvP, true) {}
    public BattleFighter(BattleCatalog db, BattleBuild build, bool pvp)
        : this(db, build, pvp ? BattleMode.PvP : BattleMode.PvE, true) {}
    public BattleFighter(BattleCatalog db, BattleBuild build, BattleMode mode) : this(db, build, mode, true) {}
    public BattleFighter(BattleCatalog db, BattleBuild build, BattleMode mode, bool playerControlled)
    {
        Stats = db.Stats(build, mode, playerControlled);
        Hp = Stats[5];
        Build = build;
        Pet = db.Pets[build.PetId];
        Pp = build.MoveIds.Select(id => id == 0 ? 0 : db.Moves[id].Pp).ToArray();
        BattleBonusChoice suit;
        db.Suits.TryGetValue(build.SuitId, out suit);
        Gear = new BattleGear(db.SelectedBonuses(build), mode, build.PetId, playerControlled, suit);
        Gear.BeginRound(1, Hp, Stats[5]);
    }

    public int EffectiveStat(int index)
    {
        int stage = Stage[index];
        int reduction = index == 4 ? Gear.SpeedLoss : (index == 1 || index == 3) ? Gear.DefenseLoss : 0;
        int value = Stats[index] * (100 - reduction) / 100;
        return Math.Max(1, stage < 0 ? value * 2 / (2 - stage) : value * (2 + stage) / 2);
    }

    internal double DamageStat(int index)
    {
        double value = Stats[index];
        if (index == 1 || index == 3) value *= (100 - Gear.DefenseLoss) / 100d;
        int stage = Stage[index];
        double multiplier = stage < 0 ? 2d / (2 - stage) : (2 + stage) / 2d;
        return Math.Max(1d, value * multiplier);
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
        int boost = Gear.Get("Heal");
        if (Gear.HpAtStart * 2 < Stats[5]) boost += Gear.Get("HealLowStart");
        int reduction = Math.Max(Gear.HealLossFromOpponent, Gear.HealLossThisRound);
        int healed = Math.Min(Stats[5] - Hp, Math.Max(0, amount * (100 + boost) * (100 - reduction) / 10000));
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
        return Accuracy(user, null, move);
    }

    public static double Accuracy(BattleFighter user, BattleFighter target, BattleSkill move)
    {
        if (move.MustHit) return 100;
        if (target != null && (target.Gear.DodgeNext ||
            target.Gear.RoundNumber == 1 && target.Gear.Get("OpeningDodge") != 0)) return 0;
        int stage = user.Stage[5];
        double multiplier = stage < 0 ? NegativeAccuracy[-stage] : 1 + 0.5 * stage;
        double hit = (move.Hit + user.Gear.Get("Hit")) * multiplier;
        if (target != null) hit -= target.Gear.Get("IncomingHitLoss") + target.Gear.Get("Dodge");
        return Math.Max(0, Math.Min(100, hit));
    }

    public static double CriticalChance(BattleFighter source, BattleFighter target, BattleSkill move)
    {
        if (!move.IsAttack || move.Power <= 0) return 0;
        var gear = source.Gear;
        bool lowTarget = target.Hp * 2 < target.Stats[5];
        if (gear.Get("LowTargetAutoCrit") != 0 && lowTarget ||
            gear.Get("FirstAttackCrit") != 0 && gear.AttackUses == 0 ||
            gear.Get("OpeningCrit") != 0 && gear.RoundNumber == 1) return 100;
        int extra = gear.Get("CritBp") + gear.Get("RisingCritBp") * Math.Min(4, gear.AttackUses + 1);
        if (lowTarget) extra += gear.Get("CritLowTargetBp");
        if (gear.HpAtStart < source.Stats[5]) extra += gear.Get("InjuredStartCritBp");
        return Math.Max(0, Math.Min(100, move.Crit * 6.25 + extra / 100.0));
    }

    public static int[] HitRange(BattleSkill move)
    {
        var count = move.Effects.FirstOrDefault(e => Supports(e) && e[0] == 31);
        return count == null ? new[] { 1, 1 } : new[] { count[1], count[2] };
    }

    public static int[] SuitBoostSteps(BattleFighter fighter)
    {
        var gear = fighter.Gear;
        return gear.SuitActive && gear.Suit.PreviewBoosts != null ? (int[])gear.Suit.PreviewBoosts.Clone() : new int[0];
    }

    public static void SetSuitPreview(BattleFighter fighter, int? percent)
    {
        if (percent.HasValue && !SuitBoostSteps(fighter).Contains(percent.Value))
            throw new ArgumentOutOfRangeException("percent", "当前套装和战斗场景没有该增伤档位。");
        fighter.Gear.PreviewSuitBoost = percent;
    }

    public static void SetPreviewVitality(BattleFighter fighter, int percent)
    {
        if (percent < 1 || percent > 100)
            throw new ArgumentOutOfRangeException("percent", "体力百分比范围为 1–100。");
        fighter.Hp = Math.Max(1, (int)((long)fighter.Stats[5] * percent / 100));
        fighter.Gear.BeginRound(fighter.Gear.RoundNumber, fighter.Hp, fighter.Stats[5]);
    }

    public static BattleDamageModifiers DamageModifiers(BattleFighter source, BattleFighter target, bool critical)
    {
        return Modifiers(source, target, critical, true);
    }

    static BattleDamageModifiers Modifiers(BattleFighter source, BattleFighter target, bool critical, bool describe)
    {
        var gear = source.Gear;
        var guard = target.Gear;
        int boost = gear.Get("Red") - gear.OtherRed + gear.NextRed + gear.StatusUses * gear.Get("RisingRedStatus");
        if (gear.IsFirst) boost += gear.Get("FirstRed");
        if (gear.HpAtStart == source.Stats[5]) boost += gear.Get("FullStartRed");
        if (source.Hp * 2 > source.Stats[5]) boost += gear.Get("HighRed");
        int startingBoost = gear.Get("GrowingAttackRed");
        if (startingBoost > 0) boost += Math.Min(30, startingBoost + 5 * gear.AttackUses);
        if (critical) boost += gear.Get("CriticalExtraRed");
        boost += gear.OpeningBarrierBoost + gear.VictoryLayers * gear.Get("VictoryStep") + gear.VenomRoundBoost;
        var result = new BattleDamageModifiers {
            SuitAttackPercent = gear.PreviewSuitBoost ?? boost,
            OtherAttackPercent = gear.OtherRed,
            CriticalDamagePercent = critical ? gear.Get("CritRed") : 0,
            FixedReductionPercent = guard.ExtraDamageReduction,
            SuitDefensePercent = guard.Get("Reduce")
        };
        if (guard.RoundNumber == 1) result.SuitDefensePercent += guard.Get("OpeningMissedDodgeReduce");
        if (critical) result.SuitDefensePercent += guard.Get("ReduceCrit");
        if (target.Hp * 2 > target.Stats[5]) result.SuitDefensePercent += guard.Get("ReduceHighHp");
        if (target.Hp * 2 < target.Stats[5]) result.SuitDefensePercent += guard.Get("ReduceLowHp");
        if (describe)
        {
            result.AttackCondition = DamageCondition(source, true, critical);
            result.DefenseCondition = DamageCondition(target, false, critical);
        }
        return result;
    }

    static string DamageCondition(BattleFighter fighter, bool attacking, bool critical)
    {
        var gear = fighter.Gear;
        var suit = gear.Suit;
        if (suit == null) return "未穿套装";
        if (!gear.SuitActive) return suit.Name + " · " + gear.InactiveSuitReason;
        string state = "";
        if (gear.Get("OpeningBarrierUnit") > 0)
            state = attacking ? "基础40%，首回合存活后每50护罩增加10%，额外至多40%" :
                "回合开始无护罩时固定与百分比减伤5%，每损失15%体力增加5%，最高25%";
        else if (gear.Get("VictoryStep") > 0) state = "胜天之力每层增伤4%、固定与百分比减伤2%，至多10层";
        else if (attacking && gear.Get("RisingRedStatus") > 0) state = "属性技能生效后每次增伤10%，至多3层";
        else if (attacking && gear.Get("GrowingAttackRed") > 0) state = "首次攻击15%，每次增加5个百分点，最高30%";
        else if (attacking && gear.Get("NextHitRed") > 0) state = "受攻击伤害达到300时下次攻击增伤40%";
        else if (attacking && gear.Get("NextRangeMin") > 0) state = "命中后下回合增伤15%至30%。试算可选上下限，自动模拟仅计算已知的命中率加成";
        else if (attacking && gear.Get("VenomChance") > 0) state = "攻击有30%概率追加百分比伤害。未造成这笔附伤时，本回合攻击增伤30%";
        else if (attacking && gear.Get("FirstRed") > 0) state = gear.IsFirst ? "本次先出手，先手加成生效" : "本次后出手";
        else if (attacking && gear.Get("FullStartRed") > 0)
            state = gear.HpAtStart == fighter.Stats[5] ? "回合开始时满体力" : "回合开始时体力未满";
        else if ((attacking && gear.Get("HighRed") > 0) || (!attacking && (gear.Get("ReduceHighHp") > 0 || gear.Get("ReduceLowHp") > 0)))
        {
            int difference = 2 * fighter.Hp - fighter.Stats[5];
            state = difference == 0 ? "当前体力正好一半" : difference > 0 ? "当前体力高于一半" : "当前体力低于一半";
        }
        else if ((attacking && (gear.Get("CritRed") > 0 || gear.Get("CriticalExtraRed") > 0)) || (!attacking && gear.Get("ReduceCrit") > 0))
            state = critical ? "本次为致命攻击" : "本次为普通攻击";
        else if (!attacking && gear.Get("OpeningMissedDodgeReduce") > 0) state = "登场回合未闪避的攻击伤害减少20%";
        else if (!attacking && gear.Get("DrainOnHitDivisor") > 0)
            state = "未触发异常免疫时，下次伤害可减免30%。此处展示该减免尚未触发时的结果";
        else if (!attacking && suit.Id == 378)
            state = "有7%概率完全抵挡一次伤害。此处展示未抵挡时的结果，多段攻击的抵挡范围待核实";
        if (attacking && gear.PreviewSuitBoost.HasValue) state += " · 试算 " + gear.PreviewSuitBoost.Value + "%";
        return string.IsNullOrEmpty(state) ? suit.Name : suit.Name + " · " + state;
    }

    public static int Damage(BattleCatalog db, BattleFighter source, BattleFighter target,
                             BattleSkill move, int roll, bool critical, int hits)
    {
        if (!move.IsAttack || move.Power <= 0) return 0;
        double power = move.Power;
        foreach (var effect in move.Effects.Where(Supports))
        {
            if (effect[0] == 2 && target.Hp * 2 < target.Stats[5]) power *= 2;
            if (effect[0] == 37 && (long)source.Hp * effect[1] < source.Stats[5]) power *= effect[2];
        }
        int attack = move.Category == 1 ? 0 : 2;
        double defense = target.DamageStat(attack + 1);
        int ignoredDefense = source.Gear.Get("IgnoreDefense");
        if (ignoredDefense > 0) defense = Math.Max(1d, defense * ((100d - ignoredDefense) / 100d));
        double levelFactor = (source.Build.Level * 0.4d + 2d) / 50d;
        double baseDamage = levelFactor * power * source.DamageStat(attack) / defense + 2d;
        var mods = Modifiers(source, target, critical, false);
        double criticalFactor = critical ? 2d * (100 + mods.CriticalDamagePercent) / 100d : 1d;
        double typed = baseDamage * db.SameType(source.Pet.Type, move.Type) * criticalFactor * db.Factor(move.Type, target.Pet.Type);
        // _calculateDamage multiplies before dividing in the attack group, but
        // divides before multiplying in the defense group. The binary64 rounding
        // at these operations determines some of the integer cutoff cases.
        double attackMax = Math.Floor(Math.Floor(typed) * (100d + mods.SuitAttackPercent + mods.OtherAttackPercent) / 100d);
        double defenseFactor = (100d - mods.SuitDefensePercent) / 100d;
        double guardedMax = Math.Ceiling(attackMax * defenseFactor);
        int red = (int)Math.Floor(guardedMax * roll / 255d) * hits;
        if (move.Effects.Any(e => Supports(e) && e[0] == 8))
            return Math.Min(red, Math.Max(0, target.Hp + target.Gear.Shield - 1));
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

    public static void PreparePreview(BattleFighter source, BattleFighter target, BattleSkill sourceMove, BattleSkill targetMove, bool sourceOwnsRoom)
    {
        PrepareRound(source, target, sourceMove, targetMove, sourceOwnsRoom, 1);
    }

    static bool PrepareRound(BattleFighter left, BattleFighter right, BattleSkill lm, BattleSkill rm, bool leftOwnsRoom, int round)
    {
        PrepareSide(left, right, round);
        PrepareSide(right, left, round);
        bool first = LeftActsFirst(lm, rm, left, right, leftOwnsRoom);
        left.Gear.IsFirst = first;
        right.Gear.IsFirst = !first;
        return first;
    }

    static void PrepareSide(BattleFighter fighter, BattleFighter opponent, int round)
    {
        var gear = fighter.Gear;
        gear.DefenseLoss = opponent.Gear.Get("EnemyDefenseLoss");
        gear.SpeedLoss = opponent.Gear.Get("EnemySpeedLoss");
        gear.HealLossFromOpponent = opponent.Gear.Get("EnemyHealLoss");
        gear.BeginRound(round, fighter.Hp, fighter.Stats[5]);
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
                case 29: ExtraDamage(target, effect[1], "固定伤害", notes); break;
                case 33:
                    for (int i = 0; i < 6; i++) target.Stage[i] = Math.Min(0, target.Stage[i]);
                    notes.Add("消除对手强化"); break;
            }
            if (recovered > 0) notes.Add("回复 " + recovered);
        }
    }

    static int ExtraDamage(BattleFighter target, int amount, string label, List<string> notes)
    {
        if (amount <= 0 || target.Hp <= 0) return 0;
        var guard = target.Gear;
        int reduced = (int)((long)amount * (100 - guard.ExtraDamageReduction) / 100);
        int absorbed = Math.Min(guard.Barrier, reduced);
        guard.Barrier -= absorbed;
        int loss = target.Hurt(reduced - absorbed);
        notes.Add(label + " " + loss);
        if (reduced < amount) notes.Add("固定与百分比减伤 " + (amount - reduced));
        if (absorbed > 0) notes.Add("护罩抵挡 " + absorbed + "，剩余 " + guard.Barrier);
        return loss;
    }

    static void HealFromGear(BattleFighter fighter, int amount, List<string> notes)
    {
        if (amount <= 0) return;
        int healed = fighter.Heal(amount);
        if (healed > 0) notes.Add(fighter.Pet.Name + "装备回复 " + healed);
    }

    static void AfterAttack(BattleFighter user, BattleFighter target, int actual, bool critical, bool highHpBefore,
                            bool targetLowBefore, Random rng, List<string> notes)
    {
        var gear = user.Gear;
        var defender = target.Gear;
        defender.TookHit = true;
        int fixedDamage = gear.Get("FixedOnAttack");
        if (highHpBefore) fixedDamage += gear.Get("HighFixed");
        if (user.Pet.Id == gear.Get("DoubleFixedPet")) fixedDamage *= 2;
        int chance = gear.Get("FixedChance");
        if (fixedDamage > 0 && (chance == 0 || rng.Next(100) < chance))
            ExtraDamage(target, fixedDamage, "套装固定伤害", notes);
        ExtraDamage(target, gear.Get("TitleFixed"), "称号固定伤害", notes);
        int rising = gear.Get("RisingFixedHp");
        if (rising > 0) ExtraDamage(target, target.Stats[5] * rising * Math.Min(6, gear.AttackHits+1) / 100, "套装百分比伤害", notes);
        if (gear.QuietNext) ExtraDamage(target, user.Stats[5] * gear.Get("QuietNextHp") / 100, "套装百分比伤害", notes);
        if (critical || actual == 0) defender.HealLossThisRound = Math.Max(defender.HealLossThisRound, gear.Get("OnCritHealLoss"));
        if (!critical || actual == 0)
            ExtraDamage(target, (target.Stats[5]-target.Hp) * gear.Get("NoncritMissingHp") / 100, "套装百分比伤害", notes);
        int layers = gear.ActiveVictoryLayers;
        if (layers > 0 && target.Hp > 0)
        {
            if (actual < 300)
            {
                int drained = ExtraDamage(target, target.Stats[5] * 2 * layers / 100, "胜天之力吸取", notes);
                HealFromGear(user, drained, notes);
            }
            else ExtraDamage(target, actual * 4 * layers / 100, "胜天之力百分比伤害", notes);
        }
        gear.NextRed = 0;
        gear.AttackHits++;
        if (actual > 0 && defender.Get("SpeedStageOnHit") > 0 && target.Hp > 0)
        {
            target.Stage[4] = Math.Min(6, target.Stage[4] + defender.Get("SpeedStageOnHit"));
            notes.Add(target.Pet.Name + "受到攻击，速度等级 " + target.Stage[4].ToString("+0;-0;0"));
        }
        int reflect = defender.Get("ReflectDivisor");
        if (reflect > 0) ExtraDamage(user, actual / reflect, "套装反弹", notes);
        int threshold = defender.Get("SmallHitReturn");
        if (threshold > 0 && target.Hp > 0)
        {
            if (actual < threshold) ExtraDamage(user, threshold, "套装反击", notes);
            else defender.NextRed = defender.Get("NextHitRed");
        }
        if (target.Hp > 0)
        {
            int divisor = defender.Get("DrainOnHitDivisor");
            if (divisor > 0 && user.Hp > 0)
            {
                int drained = ExtraDamage(user, user.Hp / divisor, "套装吸取", notes);
                HealFromGear(target, drained, notes);
            }
            HealFromGear(target, defender.Get("HealOnHit") + (targetLowBefore ? defender.Get("HealOnHitLow") : 0), notes);
        }
    }

    static void RoundEnd(BattleFighter fighter, BattleFighter opponent, List<string> notes)
    {
        if (fighter.Hp <= 0) return;
        var gear = fighter.Gear;
        if (gear.Get("VictoryStep") > 0)
        {
            int gain = gear.UsedMove ? (opponent.Gear.UsedMove ? 1 : 2) : 0;
            if (opponent.Hp == 0 && gear.UsedAttack) gain++;
            int before = gear.VictoryLayers;
            gear.VictoryLayers = Math.Min(10, before + gain);
            if (gear.VictoryLayers > before)
                notes.Add(fighter.Pet.Name + "胜天之力 " + gear.VictoryLayers + " 层");
        }
        int unit = gear.Get("OpeningBarrierUnit");
        if (unit > 0 && gear.RoundNumber == 1)
        {
            int lostTenths = (int)((long)(fighter.Stats[5] - fighter.Hp) * 10 / fighter.Stats[5]);
            int gained = unit * Math.Min(6, lostTenths);
            gear.Barrier += gained;
            // The game text grants this increase for the whole stay on the field.
            gear.OpeningBarrierBoost = Math.Min(40, 10 * (gear.Barrier / unit));
            notes.Add(fighter.Pet.Name + "首回合存活，获得" + gained + "点护罩，本次在场攻击增伤"
                + (gear.Get("Red") - gear.OtherRed + gear.OpeningBarrierBoost) + "%");
        }
        if (opponent.Hp <= 0) return;
        HealFromGear(fighter, gear.Get("EndHeal"), notes);
        int divisor = gear.Get("OpeningHealDivisor");
        if (divisor > 0 && gear.RoundNumber == 1 && gear.TookHit) HealFromGear(fighter, fighter.Stats[5] / divisor, notes);
        gear.QuietNext = gear.Get("QuietNextHp") > 0 && !gear.TookHit;
        int dodgeDivisor = gear.Get("LowEndDodgeDivisor");
        gear.DodgeNext = dodgeDivisor > 0 && fighter.Hp * dodgeDivisor < fighter.Stats[5];
        for (int i = 0; i < 4; i++)
        {
            int increase = gear.Get(i % 2 == 0 ? "EndAtkStages" : "EndDefStages");
            if (increase > 0)
            {
                fighter.Stage[i] = Math.Min(6, fighter.Stage[i]+increase);
                notes.Add(fighter.Pet.Name + StageNames[i] + "等级 " + fighter.Stage[i].ToString("+0;-0;0"));
            }
        }
    }

    static string Act(BattleCatalog db, BattleFighter user, BattleFighter target, int slot, Random rng)
    {
        if (slot < 0) return user.Pet.Name + "　PP 已耗尽";
        var move = db.Moves[user.Build.MoveIds[slot]];
        user.Gear.UsedMove = true;
        user.Gear.UsedAttack = move.IsAttack;
        user.Pp[slot]--;
        string label = user.Pet.Name + " · " + move.Name;
        var notes = new List<string>();
        if (move.IsAttack && user.Gear.Get("VenomChance") > 0)
        {
            // The effect says 使用, before this attack deals its red damage.
            int extra = 0;
            if (rng.Next(100) < user.Gear.Get("VenomChance"))
                extra = ExtraDamage(target, target.Stats[5] * user.Gear.Get("VenomHealthPercent") / 100, "毒液百分比伤害", notes);
            if (extra == 0)
            {
                user.Gear.VenomRoundBoost = user.Gear.Get("VenomMissRed");
                notes.Add("毒液未造成百分比伤害，本回合攻击增伤" + user.Gear.VenomRoundBoost + "%");
            }
            if (target.Hp == 0) return label + "　" + string.Join(" · ", notes);
        }
        if (rng.NextDouble() * 100 >= Accuracy(user, target, move))
        {
            if (move.IsAttack) user.Gear.AttackUses++;
            notes.Add("未命中");
            return label + "　" + string.Join(" · ", notes);
        }
        int[] range = HitRange(move);
        int hits = range[0] == range[1] ? range[0] : rng.Next(range[0], range[1] + 1);
        bool critical = move.IsAttack && move.Power > 0 && rng.NextDouble() * 100 < CriticalChance(user, target, move);
        bool highHp = user.Hp * 2 > user.Stats[5], targetLow = target.Hp * 2 < target.Stats[5];
        if (move.IsAttack && !critical)
            ExtraDamage(target, user.Stats[5] * user.Gear.Get("BeforeNoncritHp") / 100, "伤害前套装追加", notes);
        int red = Damage(db, user, target, move, rng.Next(217, 256), critical, hits);
        int absorbed = Math.Min(red, target.Gear.Shield);
        target.Gear.Shield -= absorbed;
        int actual = target.Hurt(red-absorbed);
        if (move.IsAttack)
        {
            string hit = (critical ? "暴击 " : "红伤 ") + red;
            if (hits > 1) hit += "（" + hits + "击合计）";
            notes.Add(hit);
            if (absorbed > 0) notes.Add("护盾抵挡 " + absorbed + "，剩余 " + target.Gear.Shield);
            int defense = move.Category == 1 ? 1 : 3;
            if (critical && actual > 0 && target.Stage[defense] > 0) target.Stage[defense] = 0;
        }
        ApplyEffects(user, target, move, actual, rng, notes);
        if (move.IsAttack)
        {
            AfterAttack(user, target, actual, critical, highHp, targetLow, rng, notes);
            user.Gear.AttackUses++;
        }
        else user.Gear.StatusUses = Math.Min(3, user.Gear.StatusUses+1);
        if (move.Hidden || move.Effects.Any(e => !Supports(e))) notes.Add("部分特效未计");
        if (notes.Count == 0) notes.Add("无面板伤害");
        return label + "　" + string.Join(" · ", notes);
    }

    public static BattleResult Simulate(BattleCatalog db, BattleBuild a, BattleBuild b,
                                       int slotA, int slotB, BattlePolicy policy, int seed, bool leftOwnsRoom)
    {
        return Simulate(db, a, b, slotA, slotB, policy, seed, leftOwnsRoom, BattleMode.PvP);
    }

    public static BattleResult Simulate(BattleCatalog db, BattleBuild a, BattleBuild b,
                                       int slotA, int slotB, BattlePolicy policy, int seed, bool leftOwnsRoom, bool pvp)
    {
        return Simulate(db, a, b, slotA, slotB, policy, seed, leftOwnsRoom, pvp ? BattleMode.PvP : BattleMode.PvE);
    }

    public static BattleResult Simulate(BattleCatalog db, BattleBuild a, BattleBuild b,
                                       int slotA, int slotB, BattlePolicy policy, int seed, bool leftOwnsRoom, BattleMode mode)
    {
        var left = new BattleFighter(db, a, mode, true);
        var right = new BattleFighter(db, b, mode, mode == BattleMode.PvP);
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
            bool first = PrepareRound(left, right, lm, rm, leftOwnsRoom, round);
            var opening = first ? left : right;
            var reply = first ? right : left;
            var entry = new StringBuilder();
            entry.AppendLine("第 " + round + " 回合");
            entry.AppendLine((first ? "我方　" : "对方　") + Act(db, opening, reply, first ? ls : rs, rng));
            if (opening.Hp > 0 && reply.Hp > 0)
                entry.AppendLine((first ? "对方　" : "我方　") + Act(db, reply, opening, first ? rs : ls, rng));
            var end = new List<string>();
            RoundEnd(opening, reply, end);
            RoundEnd(reply, opening, end);
            if (end.Count != 0) entry.AppendLine("回合结束　" + string.Join(" · ", end));
            if (round == 1)
            {
                foreach (var note in left.Gear.Notes) entry.AppendLine("我方　" + note);
                foreach (var note in right.Gear.Notes) entry.AppendLine("对方　" + note);
            }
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
