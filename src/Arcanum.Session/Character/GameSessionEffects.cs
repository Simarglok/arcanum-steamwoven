using System.Collections.Immutable;
using Arcanum.Data.Characters;
using Arcanum.Simulation;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Events;
using Arcanum.Simulation.Reaction;

namespace Arcanum.Session;

/// <summary>Bounds of the hero's durable effects (ARC-WORLD-029; project policy, the source has none).</summary>
public static class SessionEffectLimits
{
    /// <summary>The source's effect tables hold numbers 0..399 (0..49 the module's <c>gameeffect.mes</c>, 50..399
    /// <c>effect.mes</c>); a larger number would read past them, so the session refuses it.</summary>
    public const int FirstNumber = 0, LastNumber = 399;
    /// <summary>
    /// Durable entries the hero holds after its innate ones (project policy: the original's list has no bound, ledger EF1). ARC-DEV-366: a
    /// tech book's insert script adds one entry per point of the holder's intelligence (ledger XA9), so eight books at the stat ceiling
    /// (<see cref="Arcanum.Simulation.Combat.LifeLimits.MaxStat"/>, 100) need 800 entries and the rest of the list keeps 224 more; the
    /// hero's character owner holds as many applied (stat-changing) effects as this list admits entries.
    /// </summary>
    public const int MaxHeroEffects = 1024;
    /// <summary>Entries of the hero's blessing list, and of its curse list (ARC-WORLD-035): each adds one effect entry; 64 as before
    /// ARC-DEV-366, which raised the durable list's bound alone.</summary>
    public const int MaxBlessings = 64;
    /// <summary>The largest magnitude of a change the hero's character owner, reaction and life rules admit.</summary>
    public const int MaxModelledMagnitude = 1000;
    /// <summary>The largest magnitude of any change: the nine digits the effect rules read.</summary>
    public const int MaxMagnitude = 999_999_999;
}

/// <summary>
/// One effect number and its changes, as the effect tables hold it (ARC-WORLD-029): every change of the rule, in its order,
/// also those the session does not model yet (skills, tech skills, resistances, tech disciplines and most special values),
/// so a save keeps the whole rule. Build it from the data with <see cref="FromRule"/>; a number with no table entry has no
/// changes, as in the source.
/// </summary>
public sealed record SessionEffectDefinition(int Number, ImmutableArray<EffectChange> Changes)
{
    public static SessionEffectDefinition FromRule(EffectRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        return new(rule.Number, [.. rule.Changes]);
    }

    /// <summary>ARC-COMBAT-5703: what the entries of an NPC's effect list change in its skills, stats and maxima: the changes of <paramref name="rules"/> (one rule per entry, in list order) and the poison level.</summary>
    public static AdvancementModifiers Modifiers(IEnumerable<SessionEffectDefinition> rules, int poisonLevel)
    {
        ArgumentNullException.ThrowIfNull(rules);
        var list = rules.ToArray();
        var changes = list.SelectMany(rule => rule.Changes).ToArray();
        ImmutableArray<EffectModifier> Maximum(EffectSpecial special) => [.. changes.Where(c => c.Kind == EffectAttributeKind.Special && c.Attribute == (int)special)
            .Select(c => new EffectModifier(EffectDomain.Operator(c.Operator), c.Value))];
        return new([.. list.Select(EffectDomain.Stats).OfType<StatEffectDefinition>().SelectMany(rule => rule.Modifiers)],
            [.. EffectDomain.Skills(changes, EffectAttributeKind.BasicSkill)], [.. EffectDomain.Skills(changes, EffectAttributeKind.TechSkill)],
            Maximum(EffectSpecial.MaxHitPoints), Maximum(EffectSpecial.MaxFatigue), Math.Clamp(poisonLevel, 0, CharacterStatRules.MaxPoisonLevel));
    }

    /// <summary>Same number and the same changes in the same order.</summary>
    public bool SameAs(SessionEffectDefinition? other) =>
        other is not null && other.Number == Number && !Changes.IsDefault && !other.Changes.IsDefault && Changes.SequenceEqual(other.Changes);
}

/// <summary>One entry of the hero's effect list: its number and cause (the source's two parallel critter arrays).</summary>
public readonly record struct SessionEffect(int Number, EffectCause Cause);

/// <summary>
/// The hero's effect list (ARC-WORLD-029): <see cref="Innate"/> are the race and female effects the list starts with (their
/// stat changes are the hero's <see cref="SessionHeroState.RaceEffect"/> and <see cref="SessionHeroState.GenderEffect"/>),
/// <see cref="Effects"/> the durable entries after them in list order, and <see cref="Definitions"/> the rule of each number
/// they use.
/// </summary>
public sealed record SessionHeroEffectsView(IReadOnlyList<SessionEffect> Innate, IReadOnlyList<SessionEffect> Effects,
    IReadOnlyList<SessionEffectDefinition> Definitions)
{
    /// <summary>Entries of <paramref name="number"/> in the whole list, innate ones included (0x4EA4A0).</summary>
    [OriginalFunction(0x4EA4A0, OriginalFunctionScope.Full)]
    public int Count(int number) => Innate.Count(e => e.Number == number) + Effects.Count(e => e.Number == number);
}

/// <summary>Saved durable effects of the hero (snapshot schema 13; blessings and curses since schema 17): the entries in list
/// order, the rule of each number they use by ascending number, and the blessing and curse lists. All are empty for a session
/// without a hero.</summary>
public sealed class SessionEffectState
{
    internal SessionEffectState(SessionEffect[] hero, SessionEffectDefinition[] definitions, SessionBlessing[] blessings,
        SessionBlessing[] curses, SessionCritterEffectRecord[] critters)
    {
        Hero = Array.AsReadOnly(hero);
        Definitions = Array.AsReadOnly(definitions);
        Blessings = Array.AsReadOnly(blessings);
        Curses = Array.AsReadOnly(curses);
        Critters = Array.AsReadOnly(critters);
    }

    public static SessionEffectState Empty { get; } = new([], [], [], [], []);

    public IReadOnlyList<SessionEffect> Hero { get; }
    public IReadOnlyList<SessionEffectDefinition> Definitions { get; }
    /// <summary>The hero's blessings in list order (snapshot schema 17, ARC-WORLD-035).</summary>
    public IReadOnlyList<SessionBlessing> Blessings { get; }
    /// <summary>The hero's curses in list order (snapshot schema 17, ARC-WORLD-035).</summary>
    public IReadOnlyList<SessionBlessing> Curses { get; }
    /// <summary>The effect lists of the NPCs the session changed, ascending by entity (snapshot schema 87, ARC-DEV-348); an NPC without a record keeps the list its map data stores.</summary>
    public IReadOnlyList<SessionCritterEffectRecord> Critters { get; }
}

/// <summary>A blessing or a curse (ARC-WORLD-035): the source's two PC lists, each with its own effect cause.</summary>
public enum SessionBlessingKind { Blessing, Curse }

/// <summary>ARC-UI-3873: a blessing or curse the hero has just received (<see cref="GameSessionOwner.TakeBlessingReceipts"/>).</summary>
public sealed record SessionBlessingReceipt(SessionBlessingKind Kind, int Number);

/// <summary>
/// One entry of the hero's blessing or curse list (ARC-WORLD-035): its number, the game time it was received at (the
/// logbook's date) and the effect number it added, which its removal removes again (the source reads the same table entry
/// both times, so the session keeps the number it was given).
/// </summary>
public readonly record struct SessionBlessing(int Number, int Effect, long TimeMs);

/// <summary>
/// An effect change: how many entries it added or removed, and the hero's life record when the change of a maximum moved its
/// damage (null when the life record did not change).
/// </summary>
public sealed record SessionEffectResult(GameSessionDisposition Disposition, GameSessionFailure Failure, int Entries,
    SessionLifeRecord? Life, GameSessionVersion Version);

public sealed partial class GameSessionOwner
{
    /// <summary>The hero's effect list (ARC-WORLD-029), or null for a session without a hero.</summary>
    public SessionHeroEffectsView? QueryHeroEffects()
    {
        ThrowIfDisposed();
        if (_hero is null) return null;
        return new(Array.AsReadOnly(EffectDomain.Innate(_hero.State)), Array.AsReadOnly(_effects.Entries.ToArray()),
            _effects.Capture().Definitions);
    }

    /// <summary>
    /// Adds <paramref name="count"/> entries of an effect with <paramref name="cause"/> to the end of the hero's list, one at a
    /// time, as 0x4E9F70 does for each (a script's add-effect action, an Effect component that adds). Each entry that
    /// changes a maximum moves the damage by the same amount, so current hit points and fatigue stay, clamped at no damage.
    /// Refused, in order: no hero (<see cref="GameSessionFailure.EffectsUnavailable"/>); a rule the session does not admit, a cause
    /// of the gender setter or of the life domain's scars, the race cause on a rule with a stat change (<see cref="EffectDomain.DurableCause"/>,
    /// ARC-SCRIPT-4643: an item script adds the race cause at its line), or a count below 1 (<see cref="GameSessionFailure.InvalidEffect"/>);
    /// the number of one of the hero's innate effects (<see cref="GameSessionFailure.InnateEffect"/>: its typed removal would reach
    /// the innate entry); a number in use with other changes (<see cref="GameSessionFailure.EffectMismatch"/>); the version; more
    /// than <see cref="SessionEffectLimits.MaxHeroEffects"/> entries (<see cref="GameSessionFailure.EffectCapacityExceeded"/>);
    /// entries that could leave the hero's maxima or reaction effects beyond their consumers' bounds once some are removed
    /// (<see cref="GameSessionFailure.InvalidEffect"/>), so no removal or END is ever refused for them; the event budget and the revision. One revision.
    /// </summary>
    [OriginalFunction(0x4E9F70, OriginalFunctionScope.Partial)]
    public SessionEffectResult AddHeroEffect(GameSessionVersion expected, SessionEffectDefinition definition, EffectCause cause, int count = 1)
    {
        ThrowIfDisposed();
        return AddEffects(expected, definition, cause, count);
    }

    /// <summary>
    /// Removes the first entry of <paramref name="number"/>, <paramref name="count"/> times (0x4EA100: a
    /// script's remove-effect action, an Effect component that removes). Refused with <see cref="GameSessionFailure.InnateEffect"/>
    /// when the first entry would be an innate one (the race and gender setters own them); NoChange when there is none. A <paramref name="count"/> of
    /// <see cref="int.MaxValue"/> removes every entry of the number (0x4EA200).
    /// </summary>
    [OriginalFunction(0x4EA100, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x4EA200, OriginalFunctionScope.Partial)]
    public SessionEffectResult RemoveHeroEffect(GameSessionVersion expected, int number, int count = 1)
    {
        ThrowIfDisposed();
        if (count < 1 || number is < SessionEffectLimits.FirstNumber or > SessionEffectLimits.LastNumber) return RejectEffect(GameSessionFailure.InvalidEffect);
        return RemoveEffects(expected, number, count, null);
    }

    /// <summary>
    /// Removes the first entry with <paramref name="cause"/>, or every one when <paramref name="all"/>
    /// (0x4EA2E0, 0x4EA3C0). The race, gender and injury causes are refused.
    /// Test seam: no caller in <c>src</c> or <c>tools</c> (ARC-DEV-3588).</summary>
    [OriginalFunction(0x4EA2E0, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x4EA3C0, OriginalFunctionScope.Partial)]
    internal SessionEffectResult RemoveHeroEffectsCausedBy(GameSessionVersion expected, EffectCause cause, bool all = false)
    {
        ThrowIfDisposed();
        if (!EffectDomain.OwnCause(cause)) return RejectEffect(GameSessionFailure.InvalidEffect);
        return RemoveEffects(expected, null, all ? int.MaxValue : 1, cause);
    }

    /// <summary>The hero's blessings or curses in list order (ARC-WORLD-035), or null for a session without a hero. An undefined
    /// <paramref name="kind"/> throws <see cref="ArgumentOutOfRangeException"/> (a query; the mutations refuse it as
    /// <see cref="GameSessionFailure.InvalidEffect"/>).</summary>
    public IReadOnlyList<SessionBlessing>? QueryHeroBlessings(SessionBlessingKind kind)
    {
        ThrowIfDisposed();
        if (!Enum.IsDefined(kind)) throw new ArgumentOutOfRangeException(nameof(kind));
        return _hero is null ? null : Array.AsReadOnly(_effects.List(kind).ToArray());
    }

    /// <summary>
    /// The blessing and curse add (0x4C42F0, 0x4C3E40; ARC-WORLD-035; a script's add-blessing and add-curse actions): after the hero and
    /// version checks, NoChange when the hero already holds <paramref name="number"/> (the effect is not looked at, as in the
    /// source), <see cref="GameSessionFailure.EffectCapacityExceeded"/> at <see cref="SessionEffectLimits.MaxBlessings"/>; otherwise the number and the current game time are appended to the list and
    /// <paramref name="effect"/> is added with the bless or curse cause, as <see cref="AddHeroEffect"/> adds it (its refusals
    /// apply; nothing is written then). <paramref name="effect"/> is the rule of the number's effect entry, which the host
    /// reads with <c>BlessingRules.EffectOf</c> (a number below 50, a missing entry or a text without a number give effect 0,
    /// the module's <c>gameeffect.mes</c> effect 0, as in the original). A change leaves a receipt for the host's "received"
    /// message (<see cref="TakeBlessingReceipts"/>); the host marks the logbook. One revision.
    /// </summary>
    [OriginalFunction(0x4C42F0, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x4C3E40, OriginalFunctionScope.Partial)]
    public SessionEffectResult AddHeroBlessing(GameSessionVersion expected, SessionBlessingKind kind, int number, SessionEffectDefinition effect)
    {
        ThrowIfDisposed();
        if (!Enum.IsDefined(kind)) return RejectEffect(GameSessionFailure.InvalidEffect);
        if (_hero is null) return RejectEffect(GameSessionFailure.EffectsUnavailable);
        if (!IsCurrent(expected)) return RejectEffect(GameSessionFailure.StaleVersion);
        var list = _effects.List(kind);
        if (list.Any(b => b.Number == number)) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, 0, null, Version);
        if (list.Count >= SessionEffectLimits.MaxBlessings) return RejectEffect(GameSessionFailure.EffectCapacityExceeded);
        var cause = kind == SessionBlessingKind.Blessing ? EffectCause.Bless : EffectCause.Curse;
        var added = AddEffects(expected, effect, cause, 1, now => _effects.ReceiveBlessing(kind, new(number, effect.Number, now)));
        if (added.Disposition == GameSessionDisposition.Changed) NoteBlessingReceived(kind, number);
        return added;
    }

    /// <summary>ARC-UI-3873: the most received blessings and curses that wait for the host; the oldest goes when a further one comes (the message log holds ten entries).</summary>
    public const int MaxPendingBlessingReceipts = 10;

    // ARC-UI-3873 (BC7): the blessings and curses added since the host last took them. Not state: never saved, as the original's message window is not.
    private readonly List<SessionBlessingReceipt> _blessingReceipts = [];

    /// <summary>ARC-UI-3873: the blessings and curses the hero received since the last call, in the order they were added, for the host's message window (0x4C42F0, 0x4C3E40 post one entry per add; a held number and a removal post none).</summary>
    public IReadOnlyList<SessionBlessingReceipt> TakeBlessingReceipts()
    {
        ThrowIfDisposed();
        var receipts = _blessingReceipts.ToArray();
        _blessingReceipts.Clear();
        return Array.AsReadOnly(receipts);
    }

    private void NoteBlessingReceived(SessionBlessingKind kind, int number)
    {
        if (_blessingReceipts.Count == MaxPendingBlessingReceipts) _blessingReceipts.RemoveAt(0);
        _blessingReceipts.Add(new(kind, number));
    }

    /// <summary>
    /// The blessing and curse removal (0x4C4450, 0x4C3FA0): NoChange when the hero does not hold <paramref name="number"/>; otherwise its
    /// first entry leaves the list (the later ones move up) and the first effect entry of the number it added is removed, as
    /// <see cref="RemoveHeroEffect"/> removes it (whatever caused that entry, as in the source; none may be left). One revision.
    /// </summary>
    [OriginalFunction(0x4C4450, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x4C3FA0, OriginalFunctionScope.Partial)]
    public SessionEffectResult RemoveHeroBlessing(GameSessionVersion expected, SessionBlessingKind kind, int number)
    {
        ThrowIfDisposed();
        if (!Enum.IsDefined(kind)) return RejectEffect(GameSessionFailure.InvalidEffect);
        if (_hero is null) return RejectEffect(GameSessionFailure.EffectsUnavailable);
        if (!IsCurrent(expected)) return RejectEffect(GameSessionFailure.StaleVersion);
        var list = _effects.List(kind);
        var index = 0;
        while (index < list.Count && list[index].Number != number) index++;
        if (index == list.Count) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, 0, null, Version);
        return RemoveEffects(expected, list[index].Effect, 1, null, apply: _ => _effects.LoseBlessing(kind, number));
    }

    private SessionEffectResult AddEffects(GameSessionVersion expected, SessionEffectDefinition definition, EffectCause cause, int count,
        Action<long>? apply = null)
    {
        if (_hero is null) return RejectEffect(GameSessionFailure.EffectsUnavailable);
        if (!EffectDomain.IsValid(definition) || !EffectDomain.DurableCause(cause, definition) || count < 1) return RejectEffect(GameSessionFailure.InvalidEffect);
        if (EffectDomain.IsInnate(_hero.State, definition.Number)) return RejectEffect(GameSessionFailure.InnateEffect);
        if (_effects.Definitions.TryGetValue(definition.Number, out var known) && !known.SameAs(definition))
            return RejectEffect(GameSessionFailure.EffectMismatch);
        if (!IsCurrent(expected)) return RejectEffect(GameSessionFailure.StaleVersion);
        if (count > SessionEffectLimits.MaxHeroEffects - _effects.Entries.Count) return RejectEffect(GameSessionFailure.EffectCapacityExceeded);
        var definitions = new Dictionary<int, SessionEffectDefinition>(_effects.Definitions) { [definition.Number] = definition };
        if (!EffectDomain.Bounded([.. _effects.Entries, .. Enumerable.Repeat(new SessionEffect(definition.Number, cause), count)], definitions, innate: HeroInnateRules()))
            return RejectEffect(GameSessionFailure.InvalidEffect);
        var steps = Enumerable.Repeat(new EffectStep(new SessionEffect(definition.Number, cause), -1), count).ToArray();
        return Commit(steps, definition, apply);
    }

    // The first matches by number or cause, up to count of them, as the source's loops find them: each removal shifts the
    // later entries up. An innate entry ahead of the durable ones would be the first match of its number, so a typed removal
    // of an innate number is refused (no durable entry can have one).
    private SessionEffectResult RemoveEffects(GameSessionVersion expected, int? number, int count, EffectCause? cause, Action<long>? apply = null)
    {
        if (_hero is null) return RejectEffect(GameSessionFailure.EffectsUnavailable);
        if (number is { } n && EffectDomain.IsInnate(_hero.State, n)) return RejectEffect(GameSessionFailure.InnateEffect);
        if (!IsCurrent(expected)) return RejectEffect(GameSessionFailure.StaleVersion);
        var indices = new List<int>();
        var shifted = 0;
        for (var i = 0; i < _effects.Entries.Count && indices.Count < count; i++)
        {
            var entry = _effects.Entries[i];
            if (number is { } k ? entry.Number != k : entry.Cause != cause) continue;
            indices.Add(i - shifted);
            shifted++;
        }
        var steps = indices.Select(index => new EffectStep(null, index)).ToArray();
        if (steps.Length == 0 && apply is null) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, 0, null, Version);
        return Commit(steps, null, apply);
    }

    // Every change: the steps on a trial character owner, each moving the damage by the change of a maximum, then the
    // admission of the life facts, the timers and the revision; nothing is written before every check passed.
    private SessionEffectResult Commit(EffectStep[] steps, SessionEffectDefinition? added, Action<long>? apply = null)
    {
        var definitions = new Dictionary<int, SessionEffectDefinition>(_effects.Definitions);
        if (added is not null) definitions[added.Number] = added;
        var failure = PrepareEffects(steps, definitions, out var prepared);
        if (failure != GameSessionFailure.None) return RejectEffect(failure);
        if (_revision == long.MaxValue) return RejectEffect(GameSessionFailure.RevisionExhausted);

        ApplyEffects(prepared!);
        apply?.Invoke(prepared!.Now);
        Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, steps.Length, prepared!.LifeChanged ? _life.Hero : null,
            new(_identity, _revision));
    }

    /// <summary>A checked change of the hero's effect list (ARC-SCRIPT-042 split it from <see cref="Commit"/>, so an item move can apply it
    /// with its other changes in one revision): the steps, the rules of every number they and the list use, the hero's life state after
    /// them and its timers.</summary>
    private sealed record PreparedEffects(EffectStep[] Steps, Dictionary<int, SessionEffectDefinition> Definitions, LifeState State, bool LifeChanged,
        (string Kind, GameEventPayload Payload)[] Timers, long Now)
    {
        /// <summary>ARC-MAGIC-1658: when the trial went through changes of the hero's race or gender (<c>stages</c> of <see cref="PrepareEffects"/>), the character owner it ended with, with the durable entries applied, and their ids.</summary>
        internal HeroDomain? Staged { get; init; }
        internal List<AppliedEffectId?>? StagedIds { get; init; }
    }

    // The trial: the steps on a character owner built from the hero, each moving the damage by the change of a maximum (the effect add
    // 0x4E9F70 and the internal removal 0x4EA520; damage never goes below 0), then the life facts and the event budget for the timers.
    // Nothing is written.
    private GameSessionFailure PrepareEffects(EffectStep[] steps, Dictionary<int, SessionEffectDefinition> definitions, out PreparedEffects? prepared) =>
        PrepareEffects(steps, definitions, [], out prepared);

    // ARC-MAGIC-1658: stages are hero states the trial passes through before the steps (the removal and the add of the race and gender setters, each moving the damage as an effect's does): the character owner is built again from each
    // with the durable entries applied to it again. A state the character rules refuse, or an entry its owner refuses, is InvalidHero or InvalidEffect.
    private GameSessionFailure PrepareEffects(EffectStep[] steps, Dictionary<int, SessionEffectDefinition> definitions, IReadOnlyList<HeroStage> stages, out PreparedEffects? prepared)
    {
        prepared = null;
        // The staged owner and the steps would both be applied to it again by ApplyEffects: the stages stand alone.
        if (stages.Count > 0 && steps.Length > 0) return GameSessionFailure.InvalidEffect;
        var trial = TrialHero();
        var entries = new List<SessionEffect>(_effects.Entries);
        var ids = new List<AppliedEffectId?>();
        foreach (var entry in entries) ids.Add(EffectDomain.ApplyStats(trial.Stats, entry, definitions));
        var before = _life.Hero!.Value;
        var state = before.State;
        var innate = HeroInnateRules();
        var facts = TrialFacts(trial, entries, definitions, state, innate);
        if (facts is null) return GameSessionFailure.InvalidEffect;
        foreach (var stage in stages)
        {
            if (HeroDomain.BuildFrom(stage.State) is not { } staged) return GameSessionFailure.InvalidHero;
            innate = stage.Innate;
            trial = staged;
            ids = [];
            try { foreach (var entry in entries) ids.Add(EffectDomain.ApplyStats(trial.Stats, entry, definitions)); }
            catch (InvalidOperationException) { return GameSessionFailure.InvalidEffect; }
            var after = TrialFacts(trial, entries, definitions, state, innate);
            if (after is null) return GameSessionFailure.InvalidEffect;
            state = state with
            {
                HitPointDamage = Shift(state.HitPointDamage, LifeRules.MaxHitPoints(after, state.PoisonLevel) - (long)LifeRules.MaxHitPoints(facts, state.PoisonLevel)),
                FatigueDamage = Shift(state.FatigueDamage, LifeRules.MaxFatigue(after) - (long)LifeRules.MaxFatigue(facts)),
            };
            facts = after;
        }
        foreach (var step in steps)
        {
            if (step.Add is { } entry)
            {
                entries.Add(entry);
                ids.Add(EffectDomain.ApplyStats(trial.Stats, entry, definitions));
            }
            else
            {
                entries.RemoveAt(step.RemoveAt);
                if (ids[step.RemoveAt] is { } id && trial.Stats.RemoveEffect(id).Disposition == CharacterStatsDisposition.Rejected)
                    throw new InvalidOperationException("Trial effect removal failed.");
                ids.RemoveAt(step.RemoveAt);
            }
            var next = TrialFacts(trial, entries, definitions, state, innate);
            if (next is null) return GameSessionFailure.InvalidEffect;
            state = state with
            {
                HitPointDamage = Shift(state.HitPointDamage, LifeRules.MaxHitPoints(next, state.PoisonLevel) - (long)LifeRules.MaxHitPoints(facts, state.PoisonLevel)),
                FatigueDamage = Shift(state.FatigueDamage, LifeRules.MaxFatigue(next) - (long)LifeRules.MaxFatigue(facts)),
            };
            facts = next;
        }
        var now = _clock.QueryClockSnapshot().GameTimestampMs;
        var timers = Timers(true, before.State, state, null).Select(timer => TimerEvent(timer, SessionLifeTarget.Hero, 0, now, 1))
            .Where(pending => !IsPending(pending.Kind, null)).ToArray();
        var events = timers.Length;
        if (events > 0 && (_events.Count > _events.Limits.MaxPending - events || _events.NextSequence > long.MaxValue - events ||
            now > long.MaxValue - SessionEventKinds.RestingDelayMs))
            return GameSessionFailure.EventBudgetExceeded;
        prepared = new(steps, definitions, state, state != before.State, timers, now) { Staged = stages.Count > 0 ? trial : null, StagedIds = stages.Count > 0 ? ids : null };
        return GameSessionFailure.None;

        static int Shift(int damage, long change) => (int)Math.Clamp(damage + change, 0, LifeLimits.MaxDamage);
    }

    // The live character owner takes the prepared steps (the trial already showed each of them is admitted); the rules kept are those of
    // the numbers still in the list; the life state and its timers follow. No revision.
    private void ApplyEffects(PreparedEffects prepared)
    {
        var hero = _hero!;
        // ARC-MAGIC-1658: the character owner the trial ended with (the new race and gender with the durable entries applied) replaces the live one; the entries' ids are its own.
        if (prepared.Staged is { } staged)
        {
            hero.Replace(staged);
            _effects.HeroRemade(prepared.StagedIds!);
        }
        _effects.ChangeHeroEffects(hero.Stats, prepared.Steps, prepared.Definitions);
        if (prepared.LifeChanged) _life.ChangeHeroHealth(prepared.State);
        foreach (var (kind, payload) in prepared.Timers)
            if (_events.ScheduleAfter(kind, payload, SessionEventKinds.Delay(TimerOf(kind)), EventClocks(prepared.Now)).Disposition != GameEventScheduleDisposition.Added)
                throw new InvalidOperationException("Timer scheduling failed after admission.");
    }

    // A character owner built from the hero's saved fields, for trials. ARC-MAGIC-1744: with stats the stored array of the hero state is replaced by them (the rewield's reads, which come after the store).
    private HeroDomain TrialHero(IReadOnlyList<int>? stats = null)
    {
        var hero = _hero!;
        return HeroDomain.Build(hero.State.Prototype, hero.State.Race, hero.State.Gender, stats ?? hero.State.Stats, hero.State.Level,
            hero.State.UnspentPoints, hero.State.Alignment, hero.State.RaceEffect, hero.State.GenderEffect, hero.State.Experience,
            hero.State.Advancement, hero.State.InnateSkills)!;
    }

    // The hero's life facts under a trial list, or null when the life rules refuse the maxima it gives.
    private LifeFacts? TrialFacts(HeroDomain trial, IReadOnlyList<SessionEffect> entries, IReadOnlyDictionary<int, SessionEffectDefinition> definitions,
        LifeState state, ImmutableArray<SessionEffectDefinition> innate)
    {
        var facts = LifeDomain.HeroFacts(trial.Stats, trial.State, state, HeroNormalResistance(entries, definitions, innate),
            EffectDomain.Modifiers(entries, definitions, EffectSpecial.MaxHitPoints, innate), EffectDomain.Modifiers(entries, definitions, EffectSpecial.MaxFatigue, innate));
        return LifeRules.IsValid(facts) ? facts : null;
    }

    /// <summary>The hero's life facts at a state, with its worn armour and durable effects.</summary>
    private LifeFacts HeroLifeFacts(LifeState state) => WithWrittenHolds(SessionEventKinds.PlayerEntity, LifeDomain.HeroFacts(_hero!.Stats, _hero.State, state, HeroNormalResistance(),
        _effects.Maximum(EffectSpecial.MaxHitPoints, HeroInnateRules()), _effects.Maximum(EffectSpecial.MaxFatigue, HeroInnateRules())), []);

    private SessionEffectResult RejectEffect(GameSessionFailure failure) =>
        new(GameSessionDisposition.Rejected, failure, 0, null, new(_identity, _revision));
}
