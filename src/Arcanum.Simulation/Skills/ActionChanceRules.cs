using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Traps;

namespace Arcanum.Simulation.Skills;

/// <summary>How a chance is told to the player: as a number, or by a word at its ends.</summary>
public enum ActionChanceWord
{
    /// <summary>The number, 1 to 99.</summary>
    Percent,
    /// <summary>A success on every roll.</summary>
    Sure,
    /// <summary>A success on no roll.</summary>
    TooHard,
    /// <summary>Noticed or resisted on every roll.</summary>
    Always,
    /// <summary>Noticed or resisted on no roll.</summary>
    Never,
    /// <summary>An armed fate point makes the attempt a success and is used up by it.</summary>
    SureWithFate,
}

/// <summary>
/// The chance of one attempt before it is made: <see cref="Percent"/> only with <see cref="ActionChanceWord.Percent"/>, never beside a word. <see cref="InPart"/> is a spell that still works on the rolls
/// on which it is resisted (less damage, or a dearer upkeep).
/// </summary>
public sealed record ActionChance(ActionChanceWord Word, int? Percent = null, bool InPart = false);

/// <summary>
/// The chance of an action, counted by running the rule of the attempt itself over all values of its rolls; there is no formula of its own here. Nothing of the session is drawn: every roll is given.
/// </summary>
public static class ActionChanceRules
{
    private const int D100 = 100, D20 = 20;

    /// <summary>The chance of a check decided by its one roll of 1 to 100 (a lock, healing, a stake). A stake's saved roll is not asked for: whatever the request holds is replaced by each value in turn.</summary>
    public static ActionChance OfCheck(SkillCheckRequest request, bool modifierCountedTwice)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Fated(request)) return new(ActionChanceWord.SureWithFate);
        var hits = 0;
        for (var roll = 1; roll <= D100; roll++)
            if (Run(request, roll, D100, modifierCountedTwice).Success) hits++;
        return Success(hits, D100);
    }

    /// <summary>The chance to disarm a trap, a master's second roll (<see cref="TrapRules.DisarmCase"/>) included.</summary>
    public static ActionChance OfDisarm(SkillCheckRequest request, bool modifierCountedTwice)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Fated(request)) return new(ActionChanceWord.SureWithFate);
        var check = Run(request, 1, D100, modifierCountedTwice);
        long hits = 0;
        foreach (var (success, critical, weight) in Outcomes(request, modifierCountedTwice))
            for (var second = 1; second <= D100; second++)
                if (TrapRules.DisarmCase(success, critical, request.Training, check.Effectiveness, check.Difficulty, () => second).Success) hits += weight;
        return Success(hits, (long)D100 * D100 * D100);
    }

    /// <summary>The chance to pick a pocket or to plant, and the chance that the victim notices the attempt (<see cref="PickPocketRules.Detection"/> and its perception roll).</summary>
    public static (ActionChance Success, ActionChance Noticed) OfPocket(SkillCheckRequest request, PickPocketDirection direction, int perception, bool modifierCountedTwice)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Fated(request)) return (new(ActionChanceWord.SureWithFate), new(ActionChanceWord.Never));
        long noticed = 0;
        foreach (var (success, critical, weight) in Outcomes(request, modifierCountedTwice))
            for (var die = 1; die <= PickPocketRules.PerceptionDie; die++)
                if (PickPocketRules.Detection(direction, request.Training, success, critical) switch
                    {
                        PickPocketDetection.Noticed => true,
                        PickPocketDetection.PerceptionRoll => PickPocketRules.NoticedByRoll(die, perception),
                        _ => false,
                    }) noticed += weight;
        return (OfCheck(request, modifierCountedTwice), Against(noticed, (long)D100 * D100 * PickPocketRules.PerceptionDie, inPart: false));
    }

    /// <summary>
    /// The chance of a blow or a throw at a creature or a place: the combat panel's number with the aimed part (<see cref="AttackChanceRules.Aimed"/>). As there, the foe's dodge and a machine that fails are left out.
    /// Null for a thing, which is always hit.
    /// </summary>
    public static ActionChance? OfStrike(AttackRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.TargetKind != AttackTargetKind.Critter && !request.NoDefender) return null;
        var percent = AttackChanceRules.Aimed(request).Percent;
        if (request.Attacker is { IsPc: true, CriticalHitFateArmed: true }) return new(ActionChanceWord.SureWithFate);
        // The panel takes the share of a cancelled weapon from a number that may stand above 100, so what is left is not sure even at 100.
        return Success(Math.Clamp(percent, 0, AttackChanceRules.CancelChance(request) > 0 ? D100 - 1 : D100), D100);
    }

    /// <summary>
    /// The share of all rolls on which a target resists a spell (<see cref="SpellResistanceRules.Resist"/>, a d100 against the resistance and a d20 for the save): the spell does not apply, or it does damage or is kept up and
    /// applies with a margin above 0 (<see cref="ActionChance.InPart"/>).
    /// </summary>
    public static ActionChance OfResistance(SpellResistRecord record, SpellResistTarget target, SpellResistRun run, MagicAnomalyProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        int resisted = 0, partly = 0;
        for (var d100 = 1; d100 <= D100; d100++)
            for (var d20 = 1; d20 <= D20; d20++)
            {
                var answer = SpellResistanceRules.Resist(record, target, run, new GivenSpellRolls(d100, d20), SpellFateSave.None, profile);
                if (!answer.Applies) resisted++;
                else if (answer.Margin > 0 && (record.Damaging || record.MaintainPeriod != 0)) partly++;
            }
        return Against(resisted + partly, D100 * D20, inPart: partly > 0);
    }

    private static bool Fated(SkillCheckRequest request) => request.FateArmed && SkillCheckRules.Fate(request.Skill) != SkillFate.None;

    private static SkillCheck Run(SkillCheckRequest request, int roll, int critical, bool modifierCountedTwice) =>
        SkillCheckRules.Run(request.Skill == Skill.Gambling ? request with { GamblingRoll = roll } : request, new GivenRolls(roll, critical), modifierCountedTwice).Check;

    // The check's outcomes over its two rolls with how many of the 10,000 pairs give each. Whether an outcome is critical depends on the check roll only through success, so one roll of each side stands for all of it.
    private static List<(bool Success, bool Critical, int Weight)> Outcomes(SkillCheckRequest request, bool modifierCountedTwice)
    {
        var outcomes = new List<(bool, bool, int)>();
        foreach (var side in Enumerable.Range(1, D100).GroupBy(roll => Run(request, roll, D100, modifierCountedTwice).Success))
        {
            var critical = Enumerable.Range(1, D100).Count(roll => Run(request, side.First(), roll, modifierCountedTwice).Critical);
            outcomes.Add((side.Key, true, side.Count() * critical));
            outcomes.Add((side.Key, false, side.Count() * (D100 - critical)));
        }
        return outcomes;
    }

    private static ActionChance Success(long hits, long all) => Of(hits, all, ActionChanceWord.Sure, ActionChanceWord.TooHard);

    private static ActionChance Against(long hits, long all, bool inPart) => Of(hits, all, ActionChanceWord.Always, ActionChanceWord.Never) with { InPart = inPart };

    // A share that is not whole never rounds to one of the ends, whose words promise every roll or none.
    private static ActionChance Of(long hits, long all, ActionChanceWord every, ActionChanceWord none) =>
        hits == all ? new(every) : hits == 0 ? new(none) : new(ActionChanceWord.Percent, (int)Math.Clamp((200 * hits + all) / (2 * all), 1, 99));

    private sealed record GivenRolls(int Check, int Critical) : ISkillCheckRolls
    {
        public int D100(SkillCheckRoll roll) => roll == SkillCheckRoll.Check ? Check : Critical;
    }

    private sealed record GivenSpellRolls(int D100, int D20) : ISpellRollSource
    {
        public int Roll(SpellRollPurpose purpose, int min, int max) => purpose == SpellRollPurpose.ResistanceD100 ? D100 : D20;
    }
}
