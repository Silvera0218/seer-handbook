using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;

public sealed class BattleRoundSide
{
    public readonly int PetId, Level, Hp, MaxHp, Shield, Barrier;
    public readonly ReadOnlyCollection<int> MoveIds, Pp, Stage;

    internal BattleRoundSide(BattleFighter fighter)
    {
        PetId = fighter.Pet.Id;
        Level = fighter.Build.Level;
        Hp = fighter.Hp;
        MaxHp = fighter.Stats[5];
        Shield = fighter.Gear.Shield;
        Barrier = fighter.Gear.Barrier;
        MoveIds = Array.AsReadOnly((int[])fighter.Build.MoveIds.Clone());
        Pp = Array.AsReadOnly((int[])fighter.Pp.Clone());
        Stage = Array.AsReadOnly((int[])fighter.Stage.Clone());
    }
}

public sealed class BattleRoundAction
{
    public readonly bool IsLeft, Critical, Missed;
    public readonly int Slot, MoveId, Hits;
    public readonly int? RedDamage;
    public readonly string PetName, MoveName;
    public readonly ReadOnlyCollection<string> Notes;

    internal BattleRoundAction(bool isLeft, BattleFighter user, int slot, BattleSkill move, List<string> notes,
                               int? redDamage = null, bool critical = false, int hits = 0, bool missed = false)
    {
        IsLeft = isLeft;
        PetName = user.Pet.Name;
        Slot = slot;
        MoveId = move == null ? 0 : move.Id;
        MoveName = move == null ? "" : move.Name;
        Notes = notes.AsReadOnly();
        RedDamage = redDamage;
        Critical = critical;
        Hits = hits;
        Missed = missed;
    }

    internal string LogLine()
    {
        string move = Slot < 0 ? "" : " · " + MoveName;
        return (IsLeft ? "我方　" : "对方　") + PetName + move + "　" + string.Join(" · ", Notes);
    }
}

public sealed class BattleRoundFrame
{
    public readonly int Round;
    public readonly BattleRoundSide Left, Right;
    public readonly bool? LeftFirst;
    public readonly string Outcome, Log;
    public readonly ReadOnlyCollection<BattleRoundAction> Actions;
    public readonly ReadOnlyCollection<string> EndNotes, EquipmentNotes;

    internal BattleRoundFrame(int round, BattleFighter left, BattleFighter right, bool? first, string outcome,
                              List<BattleRoundAction> actions, List<string> endNotes)
    {
        Round = round;
        Left = new BattleRoundSide(left);
        Right = new BattleRoundSide(right);
        LeftFirst = first;
        Outcome = outcome;
        Actions = actions.AsReadOnly();
        EndNotes = endNotes.AsReadOnly();
        var equipment = new List<string>();
        if (round == 1)
        {
            equipment.AddRange(left.Gear.Notes.Select(note => "我方　" + note));
            equipment.AddRange(right.Gear.Notes.Select(note => "对方　" + note));
        }
        EquipmentNotes = equipment.AsReadOnly();
        if (round == 0) { Log = ""; return; }
        var entry = new StringBuilder();
        entry.AppendLine("第 " + round + " 回合");
        foreach (var action in Actions) entry.AppendLine(action.LogLine());
        if (EndNotes.Count > 0) entry.AppendLine("回合结束　" + string.Join(" · ", EndNotes));
        foreach (string note in equipment) entry.AppendLine(note);
        entry.AppendFormat("剩余体力　我方 {0}/{1}　对方 {2}/{3}", Left.Hp, Left.MaxHp, Right.Hp, Right.MaxHp);
        Log = entry.ToString();
    }
}

public sealed class BattleSession
{
    readonly BattleCatalog db;
    readonly BattleFighter left, right;
    readonly Random random;
    readonly int seed;
    readonly bool leftOwnsRoom;
    readonly BattleMode mode;
    readonly List<BattleRoundFrame> frames = new List<BattleRoundFrame>();
    public readonly ReadOnlyCollection<BattleRoundFrame> History;
    public BattleRoundFrame Current { get { return frames[frames.Count - 1]; } }
    public bool Finished { get { return Current.Outcome.Length != 0; } }

    public BattleSession(BattleCatalog db, BattleBuild a, BattleBuild b, int seed, bool leftOwnsRoom, BattleMode mode)
    {
        this.db = db;
        this.seed = seed;
        this.leftOwnsRoom = leftOwnsRoom;
        this.mode = mode;
        random = new Random(seed);
        db.Validate(a);
        db.Validate(b);
        left = new BattleFighter(db, Copy(a), mode, true);
        right = new BattleFighter(db, Copy(b), mode, mode == BattleMode.PvP);
        if (!left.Pp.Any(pp => pp > 0) || !right.Pp.Any(pp => pp > 0))
            throw new FormatException("双方各需至少一个有 PP 的技能。");
        History = frames.AsReadOnly();
        frames.Add(new BattleRoundFrame(0, left, right, null, "", new List<BattleRoundAction>(), new List<string>()));
    }

    static BattleBuild Copy(BattleBuild build)
    {
        return new BattleBuild {
            PetId = build.PetId, Level = build.Level, Iv = build.Iv, NatureId = build.NatureId,
            Awaken = build.Awaken, Effort = (int[])build.Effort.Clone(), MarkIds = (int[])build.MarkIds.Clone(),
            MoveIds = (int[])build.MoveIds.Clone(), SuitId = build.SuitId,
            EyewearId = build.EyewearId, TitleId = build.TitleId
        };
    }

    static bool SameBuild(BattleBuild current, BattleBuild input)
    {
        return input != null && current.PetId == input.PetId && current.Level == input.Level && current.Iv == input.Iv &&
            current.NatureId == input.NatureId && current.Awaken == input.Awaken && current.SuitId == input.SuitId &&
            current.EyewearId == input.EyewearId && current.TitleId == input.TitleId &&
            input.Effort != null && current.Effort.SequenceEqual(input.Effort) &&
            input.MarkIds != null && current.MarkIds.SequenceEqual(input.MarkIds) &&
            input.MoveIds != null && current.MoveIds.SequenceEqual(input.MoveIds);
    }

    internal bool Matches(BattleBuild a, BattleBuild b, int inputSeed, bool room, BattleMode scene)
    {
        return inputSeed == seed && room == leftOwnsRoom && mode == scene &&
            SameBuild(left.Build, a) && SameBuild(right.Build, b);
    }

    internal BattleSession Restart() { return new BattleSession(db, left.Build, right.Build, seed, leftOwnsRoom, mode); }

    void EnsureActive()
    {
        if (Finished) throw new InvalidOperationException("对局已经结束。");
    }

    static void ValidateManual(BattleFighter fighter, int slot)
    {
        if (slot == -1 && !fighter.Pp.Any(pp => pp > 0)) return;
        if (slot < 0 || slot >= fighter.Pp.Length || fighter.Pp[slot] == 0)
            throw new FormatException("请选择已配置且仍有 PP 的技能。");
    }

    int Pick(BattleFighter fighter, BattlePolicy policy, int selected)
    {
        if (policy == BattlePolicy.Selected)
        {
            if (selected < 0 || selected >= fighter.Pp.Length || fighter.Build.MoveIds[selected] == 0 ||
                db.Moves[fighter.Build.MoveIds[selected]].Pp == 0)
                throw new FormatException("请为双方选择可用的出战技能。");
            return fighter.Pp[selected] > 0 ? selected : -1;
        }
        for (int offset = 0; offset < fighter.Pp.Length; offset++)
        {
            int slot = (fighter.NextSlot + offset) % fighter.Pp.Length;
            if (fighter.Pp[slot] > 0) return slot;
        }
        return -1;
    }

    // Both explicitly chosen. A side can pass only when all its equipped PP is exhausted.
    public BattleRoundFrame Step(int leftSlot, int rightSlot)
    {
        EnsureActive();
        ValidateManual(left, leftSlot);
        ValidateManual(right, rightSlot);
        return Resolve(leftSlot, rightSlot, null, null);
    }

    // The next player choice stays open even if their previous skill has run out.
    public BattleRoundFrame Play(int leftSlot, BattlePolicy opponentPolicy, int opponentSlot)
    {
        EnsureActive();
        ValidateManual(left, leftSlot);
        int selected = Pick(right, opponentPolicy, opponentSlot);
        int? rightLimit = opponentPolicy == BattlePolicy.Selected ? (int?)opponentSlot : null;
        return Resolve(leftSlot, selected, null, rightLimit);
    }

    public BattleRoundFrame StepAuto(BattlePolicy policy, int leftSlot, int rightSlot)
    {
        EnsureActive();
        int a = Pick(left, policy, leftSlot), b = Pick(right, policy, rightSlot);
        bool fixedMoves = policy == BattlePolicy.Selected;
        return Resolve(a, b, fixedMoves ? (int?)leftSlot : null, fixedMoves ? (int?)rightSlot : null);
    }

    static bool HasPp(BattleFighter fighter, int? fixedSlot)
    {
        return fixedSlot.HasValue ? fighter.Pp[fixedSlot.Value] > 0 : fighter.Pp.Any(pp => pp > 0);
    }

    string EndReason(int round, int? leftLimit, int? rightLimit)
    {
        if (left.Hp == 0 && right.Hp == 0) return "双方倒下";
        if (right.Hp == 0) return "我方获胜";
        if (left.Hp == 0) return "对方获胜";
        if (round >= 100) return "达到回合上限";
        if (!HasPp(left, leftLimit) && !HasPp(right, rightLimit)) return "可用 PP 耗尽";
        return "";
    }

    BattleRoundFrame Resolve(int ls, int rs, int? leftLimit, int? rightLimit)
    {
        if (ls < 0 && rs < 0) throw new InvalidOperationException("双方所选招式的 PP 均已耗尽。");
        if (ls >= 0) left.NextSlot = (ls + 1) % left.Pp.Length;
        if (rs >= 0) right.NextSlot = (rs + 1) % right.Pp.Length;
        int round = Current.Round + 1;
        var lm = ls < 0 ? null : db.Moves[left.Build.MoveIds[ls]];
        var rm = rs < 0 ? null : db.Moves[right.Build.MoveIds[rs]];
        bool first = BattleEngine.PrepareRound(left, right, lm, rm, leftOwnsRoom, round);
        var opening = first ? left : right;
        var reply = first ? right : left;
        var actions = new List<BattleRoundAction> { BattleEngine.Act(db, opening, reply, first ? ls : rs, first, random) };
        if (opening.Hp > 0 && reply.Hp > 0)
            actions.Add(BattleEngine.Act(db, reply, opening, first ? rs : ls, !first, random));
        var end = new List<string>();
        BattleEngine.RoundEnd(opening, reply, end);
        BattleEngine.RoundEnd(reply, opening, end);
        var frame = new BattleRoundFrame(round, left, right, first, EndReason(round, leftLimit, rightLimit), actions, end);
        frames.Add(frame);
        return frame;
    }
}
