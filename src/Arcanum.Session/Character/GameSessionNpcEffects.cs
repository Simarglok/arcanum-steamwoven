using System.Collections.Immutable;
using Arcanum.Simulation;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Events;

namespace Arcanum.Session;

/// <summary>Bounds of an NPC's durable effect list (ARC-DEV-348; project policy, the source has none, ledger EF1).</summary>
public static class SessionNpcEffectLimits
{
    /// <summary>Entries one NPC holds, loaded ones included (1024, the hero's capacity, <see cref="SessionEffectLimits.MaxHeroEffects"/>; the original's list has no bound:
    /// a sparse array that grows by one element per add, EF11; it was 64 until ARC-RES-127, which refused the 80 entries record 214 adds to an NPC).</summary>
    public const int MaxEntries = SessionEffectLimits.MaxHeroEffects;
    /// <summary>NPCs the session keeps a list for at once.</summary>
    public const int MaxCritters = 4096;
}

/// <summary>One NPC's saved effect list (the <c>effects</c> section's <c>critters</c>, schema 87): its entries in list order and the rule of each number they use, ascending by number.</summary>
public sealed record SessionCritterEffectRecord(string Entity, IReadOnlyList<SessionEffect> Entries, IReadOnlyList<SessionEffectDefinition> Definitions);

/// <summary>An NPC's effect list: <see cref="Entries"/> in list order, the rule of each number they use (<see cref="Recorded"/>: the session holds the list; else it is the list the NPC's map data stores).</summary>
public sealed record SessionNpcEffectsView(string Entity, IReadOnlyList<SessionEffect> Entries, IReadOnlyList<SessionEffectDefinition> Definitions, bool Recorded)
{
    /// <summary>Entries of <paramref name="number"/> in the list (0x4EA4A0, EF4; the hero's view marks the function).</summary>
    public int Count(int number) => Entries.Count(e => e.Number == number);
}

/// <summary>ARC-MAGIC-1644: one change of an NPC's effect list: an add of <see cref="AddCount"/> entries of a rule with a cause, or the removal of the first <see cref="RemoveCount"/> entries of a number (or of a cause).</summary>
internal readonly record struct NpcEffectOp(SessionEffectDefinition? Add, EffectCause AddCause, int AddCount, int? RemoveNumber, int RemoveCount, EffectCause? RemoveCause);

/// <summary>
/// ARC-DEV-348 (E1-d of the missing-systems plan, magic plan P1): the effect list of an NPC. The original keeps one list per PC or NPC
/// (<c>effect_add</c> 0x4E9F70 takes either, ledger EF1); until now the session kept the hero's alone. An NPC's list starts as the one its map or prototype
/// stores (the two effect arrays, <see cref="SessionLifeTarget.LoadedEffects"/>) and is the session's once a call changes it: the session's list then wins,
/// whole, as an NPC's life record does. The maxima the list gives (hit points, fatigue) are laid over the host's life facts wherever the session reads
/// them (<c>WithWrittenHolds</c>), and an add or a removal moves the NPC's damage by the change of each maximum (EF1, EF5), clamped at no damage.
/// </summary>
public sealed partial class GameSessionOwner
{
    /// <summary>
    /// The rule of an effect number the lists loaded from map data name (the effect tables read as <see cref="SessionEffectDefinition.FromRule"/>), set by the host that reads them.
    /// Without it, or for a number it does not know, a loaded entry has no changes (the source reads a number with no table entry as none), and a later add of that number
    /// with a rule replaces it. Not state: never saved, set again after a restore. ARC-WORLD-5360: setting it drops the values kept from the rules before it, and gives a number the session's lists
    /// hold without changes (a list adopted, or saved, while no rules were set) the rule the tables have for it.
    /// </summary>
    public Func<int, SessionEffectDefinition?>? NpcEffectRules
    {
        get => _npcEffectRules;
        set
        {
            ThrowIfDisposed();
            _npcEffectRules = value;
            _loadedLists = new();
            _deadByLife.Clear();
            _npcLevels.Clear();
            if (value is not null) _effects.LearnCritterRules(LoadedRule);
        }
    }

    private Func<int, SessionEffectDefinition?>? _npcEffectRules;

    // ARC-WORLD-5360: what a loaded list gives under the rules set now, kept per list object (the one the NPC's combat build carries): the rules are read and the stats worked out once, not at every AI tick.
    private sealed class LoadedList
    {
        public required Dictionary<int, SessionEffectDefinition> Definitions { get; init; }
        public (LifeFacts Bare, LifeFacts Laid)? Life { get; set; }
        public (SessionCritterCombat Bare, SessionCritterCombat Laid)? Combat { get; set; }
    }

    private System.Runtime.CompilerServices.ConditionalWeakTable<IReadOnlyList<SessionEffect>, LoadedList> _loadedLists = new();

    private LoadedList Loaded(IReadOnlyList<SessionEffect> entries) =>
        _loadedLists.GetValue(entries, list => new() { Definitions = list.Select(e => e.Number).Distinct().ToDictionary(number => number, LoadedRule) });

    /// <summary>An NPC's effect list (the session's, else the loaded one), or null for the hero or an entity that is no mobile NPC.</summary>
    public SessionNpcEffectsView? QueryNpcEffects(SessionLifeTarget target)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(target);
        if (target.IsHero || !NpcEffectEntity(target.Entity)) return null;
        if (QueryHeldNpcEffects(target.Entity!) is { } held) return held;
        var entries = target.LoadedEffects.ToArray();
        var definitions = entries.Length == 0 ? [] : Loaded(target.LoadedEffects).Definitions.OrderBy(d => d.Key).Select(d => d.Value).ToArray();
        return new(target.Entity!, Array.AsReadOnly(entries), Array.AsReadOnly(definitions), false);
    }

    /// <summary>ARC-WORLD-5119: the effect list the session holds for an NPC, or null when nothing has changed the one its map data stores (a reader that has no life facts of the NPC then keeps its loaded list).</summary>
    public SessionNpcEffectsView? QueryHeldNpcEffects(string entity)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(entity);
        return _effects.Critters.TryGetValue(entity, out var list)
            ? new(entity, Array.AsReadOnly(list.Entries.ToArray()), Array.AsReadOnly(list.Definitions.OrderBy(d => d.Key).Select(d => d.Value).ToArray()), true) : null;
    }

    /// <summary>ARC-COMBAT-5703: an NPC's modifiers now, as <see cref="Levelled"/> lays them: those of the effect list the session holds for it, else <paramref name="stored"/> (its map data's list), under the poison of its life record, else the stored one.</summary>
    public AdvancementModifiers QueryNpcModifiers(string entity, AdvancementModifiers stored)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(stored);
        var poison = _life.Critters.TryGetValue(entity, out var life) ? life.State.PoisonLevel : stored.PoisonLevel;
        return _effects.Critters.TryGetValue(entity, out var list) ? SessionEffectDefinition.Modifiers(list.Entries.Select(entry => list.Definitions[entry.Number]), poison)
            : stored with { PoisonLevel = Math.Clamp(poison, 0, CharacterStatRules.MaxPoisonLevel) };
    }

    /// <summary>
    /// Appends <paramref name="count"/> entries of an effect with <paramref name="cause"/> to an NPC's list (0x4E9F70, EF1; a spell's Effect component, a script's add-effect action), each
    /// moving the NPC's damage by the change of its maxima. Refused, in order: a target that is no mobile NPC, facts or a loaded state the life rules refuse, a loaded list the session does not
    /// admit (<see cref="GameSessionFailure.InvalidLifeTarget"/>, <see cref="GameSessionFailure.InvalidLifeFacts"/>, <see cref="GameSessionFailure.InvalidLifeState"/>,
    /// <see cref="GameSessionFailure.InvalidEffect"/>); a rule the session does not admit, an undefined cause or a count below 1 (<see cref="GameSessionFailure.InvalidEffect"/>); a number in use with
    /// other changes (<see cref="GameSessionFailure.EffectMismatch"/>); the version; a list beyond <see cref="SessionNpcEffectLimits.MaxEntries"/> or more than
    /// <see cref="SessionNpcEffectLimits.MaxCritters"/> lists (<see cref="GameSessionFailure.EffectCapacityExceeded"/>); entries that leave the maxima beyond the life rules' bounds
    /// (<see cref="GameSessionFailure.InvalidEffect"/>); the life record, event and revision budgets. One revision. NPC causes are not limited as the hero's are: the race and gender setters own none.
    /// </summary>
    public SessionEffectResult AddNpcEffect(GameSessionVersion expected, SessionLifeTarget target, SessionEffectDefinition definition, EffectCause cause, int count = 1)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(target);
        if (!EffectDomain.IsValid(definition) || !Enum.IsDefined(cause) || count < 1) return RejectEffect(GameSessionFailure.InvalidEffect);
        return ChangeNpc(expected, target, definition, cause, count, null, 0, null);
    }

    /// <summary>Removes the first entry of <paramref name="number"/>, <paramref name="count"/> times (0x4EA100, EF2), whatever added it; NoChange when there is none.</summary>
    public SessionEffectResult RemoveNpcEffect(GameSessionVersion expected, SessionLifeTarget target, int number, int count = 1)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(target);
        if (count < 1 || number is < SessionEffectLimits.FirstNumber or > SessionEffectLimits.LastNumber) return RejectEffect(GameSessionFailure.InvalidEffect);
        return ChangeNpc(expected, target, null, default, 0, number, count, null);
    }

    /// <summary><see cref="RemoveNpcEffect"/> for an NPC the host has no facts of (it stands outside of the loaded window): from the list the session holds for it. NoChange when it holds none of that number;
    /// refused (<see cref="GameSessionFailure.InvalidLifeFacts"/>) for a rule that moves the NPC's damage or load, which needs the facts.</summary>
    public SessionEffectResult RemoveHeldNpcEffect(GameSessionVersion expected, string entity, int number, int count = 1)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(entity);
        if (count < 1) return RejectEffect(GameSessionFailure.InvalidEffect);
        if (!IsCurrent(expected)) return RejectEffect(GameSessionFailure.StaleVersion);
        if (!_effects.Critters.TryGetValue(entity, out var list) || !list.Definitions.TryGetValue(number, out var rule)) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, 0, null, Version);
        if (EffectDomain.MovesLife(rule)) return RejectEffect(GameSessionFailure.InvalidLifeFacts);
        if (_revision == long.MaxValue) return RejectEffect(GameSessionFailure.RevisionExhausted);
        var removed = _effects.RemoveHeld(entity, number, count);
        Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, removed, null, Version);
    }

    /// <summary>Removes every entry of <paramref name="number"/> (0x4EA200, EF3).</summary>
    public SessionEffectResult RemoveAllNpcEffects(GameSessionVersion expected, SessionLifeTarget target, int number)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(target);
        if (number is < SessionEffectLimits.FirstNumber or > SessionEffectLimits.LastNumber) return RejectEffect(GameSessionFailure.InvalidEffect);
        return ChangeNpc(expected, target, null, default, 0, number, int.MaxValue, null);
    }

    /// <summary>Removes the first entry with <paramref name="cause"/>, or every one when <paramref name="all"/> (0x4EA2E0, 0x4EA3C0, EF3).</summary>
    public SessionEffectResult RemoveNpcEffectsCausedBy(GameSessionVersion expected, SessionLifeTarget target, EffectCause cause, bool all = false)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(target);
        if (!Enum.IsDefined(cause)) return RejectEffect(GameSessionFailure.InvalidEffect);
        return ChangeNpc(expected, target, null, default, 0, null, all ? int.MaxValue : 1, cause);
    }

    // A mobile NPC: the hero has its own list, a static object no critter state.
    internal static bool NpcEffectEntity(string? entity) => entity is not null && SessionValidation.Entity(entity)
        && entity != SessionEventKinds.PlayerEntity && entity.StartsWith(ObjectStateVocabulary.EntityPrefix, StringComparison.Ordinal);

    // A loaded number's rule: the host's, else none (no changes).
    private SessionEffectDefinition LoadedRule(int number) =>
        number is >= SessionEffectLimits.FirstNumber and <= SessionEffectLimits.LastNumber && NpcEffectRules?.Invoke(number) is { } rule && rule.Number == number && EffectDomain.IsValid(rule) ? rule : new(number, []);

    // The facts with what an effect list gives: its maxima (the host's facts carry none: the list replaces them) and the stats it changes. The list is laid over the host's own facts, never over facts
    // that already carry it: the stat changes would apply twice (ARC-WORLD-1144).
    private static LifeFacts WithCritterEffects(LifeFacts facts, IEnumerable<SessionEffect> entries, IReadOnlyDictionary<int, SessionEffectDefinition> definitions)
    {
        var list = entries as IReadOnlyList<SessionEffect> ?? [.. entries];
        var laid = WithStatEffects(facts, list, definitions) with
        {
            MaxHitPointEffects = EffectDomain.Modifiers(list, definitions, EffectSpecial.MaxHitPoints),
            MaxFatigueEffects = EffectDomain.Modifiers(list, definitions, EffectSpecial.MaxFatigue),
        };
        // ARC-UI-1145 (the resistance function): the normal resistance a poison tick meets, the sum before the effects under the list's resistnormal changes, clamped as the resistance is.
        // Worked out from the base, never from the value the facts carry, so a list laid over facts twice gives the same (a host that gives no base keeps its value).
        return facts.NormalResistanceBase is { } baseResistance
            ? laid with { NormalResistance = CombatantRules.NormalResistance(baseResistance, facts.NormalResistanceUnclamped, EffectDomain.Resistances(list, definitions).Normal) }
            : laid;
    }

    // ARC-WORLD-1144 (exe 0x43D5A0, 0x43D630, 0x45D670): the maxima read the effective stats, the strength (poisoned or not), the willpower and the constitution, through the stat getter (0x4B0490) that
    // lays the critter's effect list over the stored value. The host's facts carry the stats without the list, so the stats the list changes are read again here, through the character owner every
    // other consumer of an NPC's stats uses (the same order, operators and the race's range). Facts the list does not change keep their values. The level is not a stat of that owner: a level change stays inert.
    private static LifeFacts WithStatEffects(LifeFacts facts, IReadOnlyList<SessionEffect> entries, IReadOnlyDictionary<int, SessionEffectDefinition> definitions)
    {
        if (entries.Count == 0) return facts;
        var modifiers = entries.Select(entry => definitions.TryGetValue(entry.Number, out var rule) ? EffectDomain.Stats(rule) : null).OfType<StatEffectDefinition>().ToArray();
        bool Touches(CharacterStat stat) => modifiers.Any(definition => definition.Modifiers.Any(modifier => modifier.Stat == stat));
        var strength = Touches(CharacterStat.Strength);
        var willpower = Touches(CharacterStat.Willpower);
        var constitution = Touches(CharacterStat.Constitution);
        var recovery = constitution || Touches(CharacterStat.HealRate) || Touches(CharacterStat.PoisonRecovery);
        if (!strength && !willpower && !recovery) return facts;
        var created = CharacterStatsOwner.Create(new(facts.Race, CharacterGender.Female, InnateEffectTable.Empty, CharacterStatLimits.Default with { MaxAppliedEffects = SessionNpcEffectLimits.MaxEntries }));
        if (created.Owner is not { } owner) return facts;
        foreach (var (stat, value) in new[] { (CharacterStat.Strength, facts.Strength), (CharacterStat.Constitution, facts.Constitution), (CharacterStat.Willpower, facts.Willpower) })
        {
            var range = owner.RangeOf(stat);
            if (owner.SetBase(stat, Math.Clamp(value, range.Minimum, range.Maximum)).Disposition == CharacterStatsDisposition.Rejected) return facts;
        }
        foreach (var modifier in modifiers)
            if (owner.AddEffect(modifier, EffectCause.Spell).Disposition == CharacterStatsDisposition.Rejected) return facts;
        CharacterStatsSnapshot At(int poison) => owner.Query(new(0, poison)).Snapshot!;
        var plain = At(0);
        var changed = facts;
        if (strength)
            changed = changed with { Strength = plain.GetEffective(CharacterStat.Strength),
                PoisonedStrength = [At(100).GetEffective(CharacterStat.Strength), At(200).GetEffective(CharacterStat.Strength), At(300).GetEffective(CharacterStat.Strength)] };
        if (willpower) changed = changed with { Willpower = plain.GetEffective(CharacterStat.Willpower) };
        if (constitution) changed = changed with { Constitution = plain.GetEffective(CharacterStat.Constitution) };
        if (recovery) changed = changed with { HealRate = plain.GetEffective(CharacterStat.HealRate), PoisonRecovery = plain.GetEffective(CharacterStat.PoisonRecovery) };
        return changed;
    }

    // The largest base maxima the NPC's facts give once effects have moved its stats to their race's limits (the bound of an effect list's maxima, the hero's ceiling of the NPC).
    private static long StatCeiling(LifeFacts bare)
    {
        int Top(CharacterStat stat) => CharacterStatRules.Range(bare.Race, stat).Maximum;
        var top = bare with { Strength = Top(CharacterStat.Strength), PoisonedStrength = [], Constitution = Top(CharacterStat.Constitution), Willpower = Top(CharacterStat.Willpower) };
        return Math.Max(0L, Math.Max(LifeRules.MaxHitPoints(top, 0), LifeRules.MaxFatigue(top)));
    }

    // ARC-DEV-302: a critter's life facts with the hold flags the session wrote: stoned (spell flag 0x10000) and paralysed (critter flag 0x40) on or off over the traits its data gives, so
    // the life's activity (0x45D790), its damage and its stun read them.
    // ARC-DEV-348: and the maxima of the NPC's effect list (WithWrittenEffects: the session's, else <paramref name="loaded"/>, the one its data stores), which replace the host's.
    // ARC-MAGIC-5047: the monstrous test's flip comes first, so the effect list is laid over the normal resistance with the clamp the layered critter flags give.
    private LifeFacts WithWrittenHolds(string entity, LifeFacts facts, IReadOnlyList<SessionEffect> loaded) => WithHoldFlags(entity, WithWrittenEffects(entity, WithWrittenMonstrous(entity, facts), loaded));

    private const uint MonstrousTestMask = Arcanum.Simulation.Sound.SoundCueRules.MonstrousCritterFlags;

    // ARC-MAGIC-5047 (VC26, 0x45F730): the monstrous test over the critter flags the session holds (the written flags over the data's) rather than the data's alone. When it flips, the normal
    // resistance a poison tick meets is rebuilt from its base under the new clamp (a monstrous NPC's is not cut at 0); the effect list is laid afterwards over the rebuilt facts. A no-op once
    // the facts carry the layered test, so it can run on facts that already went through it. Facts with no base or no stored bits (a host that gives none) keep their value.
    private LifeFacts WithWrittenMonstrous(string entity, LifeFacts facts)
    {
        var written = _writtenFlags.Flags.GetValueOrDefault(entity);
        if (written.IsEmpty || facts.NormalResistanceBase is not { } baseResistance || facts.MonstrousBits == 0 && facts.NormalResistanceUnclamped) return facts;
        var layered = unchecked((uint)written.Critter(unchecked((int)facts.MonstrousBits))) & MonstrousTestMask;
        var monstrous = layered != 0;
        if (monstrous == facts.NormalResistanceUnclamped) return facts;
        return facts with { NormalResistanceUnclamped = monstrous, MonstrousBits = layered, NormalResistance = CombatantRules.NormalResistance(baseResistance, monstrous, []) };
    }

    // The hold flags alone, over facts as the host gave them (an effect list's change of an NPC's stats must be laid over those, once: ChangeNpc).
    private LifeFacts WithHoldFlags(string entity, LifeFacts facts)
    {
        var written = _writtenFlags.Flags.GetValueOrDefault(entity);
        if (written.IsEmpty) return facts;
        facts = WithWrittenMonstrous(entity, facts);
        var traits = WithWrittenTraits(entity, facts.Traits);
        return traits == facts.Traits ? facts : facts with { Traits = traits };
    }

    // The one place that says whether a critter is held (stoned, paralysed), undead or invulnerable now: the flags the session wrote over the traits its data gives. The life facts above and the
    // combat build (WithNpcEffects) both ask it.
    private LifeTraits WithWrittenTraits(string entity, LifeTraits traits)
    {
        var written = _writtenFlags.Flags.GetValueOrDefault(entity);
        if (written.IsEmpty) return traits;
        static LifeTraits Trait(LifeTraits traits, LifeTraits trait, int set, int cleared, int bit) =>
            (set & bit) != 0 ? traits | trait : (cleared & bit) != 0 ? traits & ~trait : traits;
        traits = Trait(traits, LifeTraits.Stoned, written.SpellSet, written.SpellCleared, SessionSpellCaster.StonedSpellFlag);
        // ARC-MAGIC-1323: Create Undead's critter flag 0x4 over the data's (the unconscious test 0x45D800, the poison and heal rules, the undead hit effects read the trait).
        traits = Trait(traits, LifeTraits.Undead, written.CritterSet, written.CritterCleared, SessionSpellCaster.UndeadCritterFlag);
        traits = Trait(traits, LifeTraits.Paralyzed, written.CritterSet, written.CritterCleared, SessionSpellCaster.ParalysedCritterFlag);
        // ARC-COMBAT-1832: the object flag 0x400000 (invulnerable, field 0x13) a script's toggle wrote lies over the data's, so the damage step (0x4B4390) and the life's damage read it.
        traits = Trait(traits, LifeTraits.Invulnerable, written.ObjectSet, written.ObjectCleared, InvulnerableObjectFlag);
        return traits;
    }

    private const int InvulnerableObjectFlag = 0x400000;

    // The NPC's list laid over the host's facts (the hold flags are WithWrittenHolds'): the session's when it holds one, else the loaded one (ARC-WORLD-5360: the original's maxima read the
    // effective stats, and the list is a field of the object, so a stored effect counts from the start and not from the list's first change).
    // Facts the life rules refuse with the list laid over them (a level-up or a stronger stat after the add) keep the host's maxima: the life API never throws for a list.
    private LifeFacts WithWrittenEffects(string entity, LifeFacts facts, IReadOnlyList<SessionEffect> loaded)
    {
        // ARC-COMBAT-5590: a levelled follower's saved sheet first; the list's changes are worked out over its stats and maxima.
        facts = WithLevelledLife(entity, facts);
        if (_effects.Critters.TryGetValue(entity, out var list)) return Laid(list.Entries, list.Definitions);
        if (loaded.Count == 0 || _npcEffectRules is null) return facts;
        var kept = Loaded(loaded);
        if (kept.Life is { } known && ReferenceEquals(known.Bare, facts)) return known.Laid;
        var laid = Laid(loaded, kept.Definitions);
        kept.Life = (facts, laid);
        return laid;

        LifeFacts Laid(IReadOnlyList<SessionEffect> entries, IReadOnlyDictionary<int, SessionEffectDefinition> definitions)
        {
            var combined = WithCritterEffects(facts, entries, definitions);
            return LifeRules.IsValid(combined) ? combined : facts;
        }
    }

    // One add or one removal run (the steps the hero's Commit takes), on a trial list: each step moves the damage by the change of the maxima, the life rules must admit
    // the facts after each, then the budgets; nothing is written before every check passed.
    private SessionEffectResult ChangeNpc(GameSessionVersion expected, SessionLifeTarget target, SessionEffectDefinition? add, EffectCause addCause, int addCount,
        int? removeNumber, int removeCount, EffectCause? removeCause) =>
        ChangeNpcOps(expected, target, [new(add, addCause, addCount, removeNumber, removeCount, removeCause)], dryRun: false, revise: true);

    // ARC-MAGIC-1644: the runs of an item event script (the wield scripts of an NPC's worn items) change an NPC's list one action at a time; they apply as one sequence, in order, each
    // removal meeting the list the earlier actions left. <paramref name="dryRun"/> checks everything and writes nothing (the move's prepare); <paramref name="revise"/> false leaves the
    // revision to the move that applies it.
    private SessionEffectResult ChangeNpcOps(GameSessionVersion expected, SessionLifeTarget target, IReadOnlyList<NpcEffectOp> ops, bool dryRun, bool revise)
    {
        if (target.IsHero || !NpcEffectEntity(target.Entity)) return RejectEffect(GameSessionFailure.InvalidLifeTarget);
        var entity = target.Entity!;
        if (!LifeRules.IsValid(target.Facts)) return RejectEffect(GameSessionFailure.InvalidLifeFacts);
        if (!LifeRules.IsValid(target.Loaded)) return RejectEffect(GameSessionFailure.InvalidLifeState);
        if (!dryRun && IsCurrent(expected)) SettleNpcListBeforeEffects(entity);
        var held = _effects.Critters.TryGetValue(entity, out var list);
        var entries = new List<SessionEffect>();
        var definitions = new Dictionary<int, SessionEffectDefinition>();
        if (held)
        {
            entries.AddRange(list!.Entries);
            foreach (var pair in list.Definitions) definitions[pair.Key] = pair.Value;
        }
        else
        {
            // The loaded list becomes the session's: every number in the tables' range, every cause one of the source's.
            if (target.LoadedEffects.Count > SessionNpcEffectLimits.MaxEntries) return RejectEffect(GameSessionFailure.EffectCapacityExceeded);
            foreach (var entry in target.LoadedEffects)
            {
                if (entry.Number is < SessionEffectLimits.FirstNumber or > SessionEffectLimits.LastNumber || !Enum.IsDefined(entry.Cause)) return RejectEffect(GameSessionFailure.InvalidEffect);
                entries.Add(entry);
                if (!definitions.ContainsKey(entry.Number)) definitions[entry.Number] = LoadedRule(entry.Number);
            }
            if (definitions.Values.Any(d => !EffectDomain.IsValid(d))) return RejectEffect(GameSessionFailure.InvalidEffect);
        }
        // A rule in use with other changes is a mismatch; an add names its rule from then on (the later actions of a sequence meet it).
        foreach (var op in ops)
        {
            if (op.Add is not { } rule) continue;
            if (definitions.TryGetValue(rule.Number, out var known) && !known.Changes.IsEmpty && !known.SameAs(rule)) return RejectEffect(GameSessionFailure.EffectMismatch);
            definitions[rule.Number] = rule;
        }
        if (!IsCurrent(expected)) return RejectEffect(GameSessionFailure.StaleVersion);

        var steps = new List<EffectStep>();
        var working = new List<SessionEffect>(entries);
        foreach (var op in ops)
        {
            if (op.Add is { } add)
            {
                if (op.AddCount > SessionNpcEffectLimits.MaxEntries - working.Count) return RejectEffect(GameSessionFailure.EffectCapacityExceeded);
                for (var n = 0; n < op.AddCount; n++)
                {
                    var added = new SessionEffect(add.Number, op.AddCause);
                    steps.Add(new(added, -1));
                    working.Add(added);
                }
                continue;
            }
            var shifted = 0;
            var taken = new List<int>();
            for (var i = 0; i < working.Count && taken.Count < op.RemoveCount; i++)
            {
                if (op.RemoveNumber is { } k ? working[i].Number != k : working[i].Cause != op.RemoveCause) continue;
                steps.Add(new(null, i - shifted));
                taken.Add(i);
                shifted++;
            }
            for (var n = taken.Count - 1; n >= 0; n--) working.RemoveAt(taken[n]);
        }
        if (steps.Count == 0) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, 0, null, Version);
        // A change adopts the loaded list: an add or a removal alike takes a place in the session's lists.
        if (!held && _effects.Critters.Count >= SessionNpcEffectLimits.MaxCritters) return RejectEffect(GameSessionFailure.EffectCapacityExceeded);

        var recorded = _life.Critters.TryGetValue(entity, out var life);
        if (!recorded) life = new(LoadedLife(target), null);
        var host = WithHoldFlags(entity, WithLevelledLife(entity, target.Facts!));
        var state = life.State;
        var facts = WithCritterEffects(host, entries, definitions);
        if (!LifeRules.IsValid(facts)) return RejectEffect(GameSessionFailure.InvalidEffect);
        foreach (var step in steps)
        {
            if (step.Add is { } entry) entries.Add(entry); else entries.RemoveAt(step.RemoveAt);
            var next = WithCritterEffects(host, entries, definitions);
            if (!LifeRules.IsValid(next)) return RejectEffect(GameSessionFailure.InvalidEffect);
            state = state with
            {
                HitPointDamage = Shift(state.HitPointDamage, LifeRules.MaxHitPoints(next, state.PoisonLevel) - (long)LifeRules.MaxHitPoints(facts, state.PoisonLevel)),
                FatigueDamage = Shift(state.FatigueDamage, LifeRules.MaxFatigue(next) - (long)LifeRules.MaxFatigue(facts)),
            };
            facts = next;
        }
        // A dead one stays dead when its maximum falls (gloves put on a body): its record is what tells, so it keeps the damage of a death.
        if (NpcDead(entity)) state = state with { HitPointDamage = Math.Max(state.HitPointDamage, LifeLimits.DeathHitPointDamage) };
        var definitionsBefore = new Dictionary<int, SessionEffectDefinition>(definitions);
        var used = entries.Select(e => e.Number).ToHashSet();
        foreach (var number in definitions.Keys.Where(n => !used.Contains(n)).ToArray()) definitions.Remove(number);
        // Bounded for any subset of the entries, over the largest base maximum this NPC's facts give (not the hero's ceiling): no later removal can be refused for the maxima.
        var bare = WithCritterEffects(host, [], definitions);
        var ceiling = Math.Max(Math.Max(0L, Math.Max(LifeRules.MaxHitPoints(bare, 0), LifeRules.MaxFatigue(bare))), StatCeiling(bare));
        if (!EffectDomain.Bounded(entries, definitions, ceiling)) return RejectEffect(GameSessionFailure.InvalidEffect);

        var lifeChanged = state != life.State;
        if (lifeChanged && !recorded && _life.Critters.Count >= _limits.MaxLifeRecords) return RejectEffect(GameSessionFailure.BudgetExceeded);
        var now = _clock.QueryClockSnapshot().GameTimestampMs;
        var map = _actor.Map.RuntimeMap;
        var timers = lifeChanged
            ? Timers(false, life.State, state, null).Select(timer => TimerEvent(timer, target, map, now, 1)).Where(pending => !IsPending(pending.Kind, entity)).ToArray()
            : [];
        // One map per NPC's timers (as every life step keeps it): a change on another map than its pending timers' takes them along; that needs the queue outside a pass.
        var stray = lifeChanged ? StrayMaps(entity, map) : [];
        if (stray.Length > 0 && _passWorld is not null) return RejectEffect(GameSessionFailure.InvalidEventPass);
        if (timers.Length > 0 && (_events.Count > _events.Limits.MaxPending - timers.Length || _events.NextSequence > long.MaxValue - timers.Length ||
            now > long.MaxValue - SessionEventKinds.RestingDelayMs)) return RejectEffect(GameSessionFailure.EventBudgetExceeded);
        if (_revision == long.MaxValue) return RejectEffect(GameSessionFailure.RevisionExhausted);
        if (dryRun) return new(GameSessionDisposition.Changed, GameSessionFailure.None, steps.Count, null, Version);

        // ARC-COMBAT-5707 (0x4E9F70, 0x4EA520): the strength and the level before the change, read only when an entry that comes or goes touches the strength.
        var load = steps.Count > 0 && ops.Any(op => TouchesStrength(op, definitionsBefore)) ? NpcStrengthLoad(target) : null;
        _effects.ChangeCritterEffects(entity, entries, definitions);
        if (lifeChanged) _life.ChangeCritterHealth(entity, state);
        foreach (var from in stray)
            if (_events.Relocate(from, map, e => e.Code == entity, SessionEventKinds.MovesWithNpc).Failure != GameEventFailure.None)
                throw new InvalidOperationException("Timer relocation failed after admission.");
        foreach (var (kind, payload) in timers)
            if (_events.ScheduleAfter(kind, payload, SessionEventKinds.Delay(TimerOf(kind)), EventClocks(now)).Disposition != GameEventScheduleDisposition.Added)
                throw new InvalidOperationException("Timer scheduling failed after admission.");
        if (load is { } strengthBefore) SettleNpcStrength(target, strengthBefore);
        if (revise) Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, steps.Count, lifeChanged ? new SessionLifeRecord(state, life.DeathTimeMs) : null, new(_identity, _revision));

        static int Shift(int damage, long change) => (int)Math.Clamp(damage + change, 0, LifeLimits.MaxDamage);
    }
}
