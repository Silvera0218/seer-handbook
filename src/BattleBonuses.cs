using System;
using System.Collections.Generic;
using System.Linq;

public enum BattleMode { PvP, PvE, Boss }

public sealed class BattleBonusChoice
{
    public int Id { get; set; }
    public int ArtId { get; set; }
    public string Name { get; set; }
    public string Description { get; set; }
    public string Source { get; set; }
    public bool IsAbility { get; set; }
    public string Achievement { get; set; }
    public int AchievementIconId { get; set; }
    public int TitleArtId { get; set; }
    public int RequiredSuitId { get; set; }
    public int[] PreviewBoosts { get; set; }
    public string Applied { get; set; }
    public string Pending { get; set; }
    public int Scope { get; set; } // equip_effective_occasion: 0 all, 1 player duel, 2 boss only
    public int[] Owners { get; set; }
    public int[] PartIds { get; set; }
    public int EyePart { get; set; }
    public int[] Flat { get; set; }
    public int[] Percent { get; set; }
    public Dictionary<string,int> Rules { get; set; }

    public bool IsActive(int petId, BattleMode mode)
    {
        return (Scope == 0 || Scope == 1 && mode == BattleMode.PvP || Scope == 2 && mode == BattleMode.Boss)
            && (Owners.Length == 0 || Owners.Contains(petId));
    }
}

// Keeps conditional state on the equipped fighter so both sides use identical hooks.
// A change of forecast or starting a second simulation always starts a fresh instance.
public sealed class BattleGear
{
    readonly Dictionary<string,int> rules = new Dictionary<string,int>();
    public readonly List<string> Notes = new List<string>();
    internal int AttackUses, AttackHits, StatusUses, NextRed, RoundNumber, HpAtStart;
    internal int HealLossThisRound, HealLossFromOpponent, DefenseLoss, SpeedLoss;
    internal int OtherRed, OpeningBarrierBoost, BarrierlessReduction, VictoryLayers, VenomRoundBoost;
    internal bool IsFirst, TookHit, QuietNext, DodgeNext, UsedMove, UsedAttack;
    internal int? PreviewSuitBoost;
    internal readonly BattleBonusChoice Suit;
    internal readonly bool SuitActive;
    internal readonly string InactiveSuitReason;
    public int Shield { get; internal set; }
    public int Barrier { get; internal set; }

    internal BattleGear(IEnumerable<BattleBonusChoice> selected, BattleMode mode, int petId, bool playerControlled, BattleBonusChoice suit)
    {
        Suit = suit;
        SuitActive = suit != null && playerControlled && suit.IsActive(petId, mode);
        if (suit != null && !SuitActive)
        {
            if (!playerControlled) InactiveSuitReason = "野怪与 BOSS 对手没有玩家装备加成";
            else if (suit.Scope == 1 && mode != BattleMode.PvP) InactiveSuitReason = "仅玩家对战";
            else if (suit.Scope == 2 && mode != BattleMode.Boss) InactiveSuitReason = "仅 BOSS 战";
            else InactiveSuitReason = "当前精灵未满足套装的专属条件";
        }
        foreach (var bonus in selected)
        {
            if (!playerControlled)
            {
                if (!string.IsNullOrEmpty(bonus.Applied) || !string.IsNullOrEmpty(bonus.Pending))
                    Notes.Add(bonus.Name + "：非玩家对手没有玩家装备加成");
                continue;
            }
            if (!bonus.IsActive(petId, mode))
            {
                Notes.Add(bonus.Name + "：当前战斗场景或精灵未满足生效条件");
                continue;
            }
            foreach (var rule in bonus.Rules)
            {
                string key = rule.Key;
                if (key == "PvpCritBp")
                {
                    if (mode != BattleMode.PvP) continue;
                    key = "CritBp";
                }
                rules[key] = Get(key) + rule.Value;
                if (key == "Red" && !object.ReferenceEquals(bonus, suit)) OtherRed += rule.Value;
            }
            if (!string.IsNullOrWhiteSpace(bonus.Pending)) Notes.Add(bonus.Name + " · 未计入：" + bonus.Pending);
        }
        Shield = Get("OpeningShield");
    }

    public int Get(string key)
    {
        int value;
        return rules.TryGetValue(key, out value) ? value : 0;
    }

    internal int ActiveVictoryLayers
    {
        get
        {
            int step = Get("VictoryStep");
            return step > 0 && PreviewSuitBoost.HasValue ? PreviewSuitBoost.Value / step : VictoryLayers;
        }
    }
    internal int ExtraDamageReduction { get { return BarrierlessReduction + 2 * ActiveVictoryLayers; } }

    internal void BeginRound(int round, int hp, int maxHp)
    {
        RoundNumber = round;
        HpAtStart = hp;
        TookHit = false;
        UsedMove = false;
        UsedAttack = false;
        HealLossThisRound = 0;
        VenomRoundBoost = 0;
        int lostFifteenths = (int)((long)(maxHp - hp) * 100 / (15L * maxHp));
        BarrierlessReduction = Get("OpeningBarrierUnit") > 0 && Barrier == 0 ? Math.Min(25, 5 + 5 * lostFifteenths) : 0;
    }
}

public sealed class BattleDamageModifiers
{
    public int SuitAttackPercent, OtherAttackPercent, SuitDefensePercent, CriticalDamagePercent, FixedReductionPercent;
    public string AttackCondition, DefenseCondition;
}
