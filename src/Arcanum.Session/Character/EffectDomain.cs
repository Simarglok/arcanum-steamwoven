using System.Collections.Immutable;
using Arcanum.Data.Characters;
using Arcanum.Simulation;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Events;
using Arcanum.Simulation.Reaction;

namespace Arcanum.Session;

// The special changes the session models (indices of the effect rules' special collection).
internal enum EffectSpecial { MaxHitPoints = 0, MaxFatigue = 1, Reaction = 2, BadReaction = 7, GoodReaction = 8, XpGain = 9 }

/// <summary>The durable effects of one owner: the hero's entries after its innate ones, the character owner's id of each
/// entry with modelled stat changes, and the rule of each number in use. Everybody reads the lists, only the methods here change them.</summary>
internal sealed class EffectDomain
{
    private readonly List<SessionEffect> _entries = [];
    private readonly List<AppliedEffectId?> _applied = [];
    private readonly Dictionary<int, SessionEffectDefinition> _definitions = [];
    private readonly List<SessionBlessing> _blessings = [], _curses = [];
    private readonly SortedDictionary<string, CritterEffectList> _critters = new(StringComparer.Ordinal);

    internal IReadOnlyList<SessionEffect> Entries => _entries;
    internal IReadOnlyDictionary<int, SessionEffectDefinition> Definitions => _definitions;

    /// <summary>ARC-DEV-348: the effect list of each NPC the session changed (the whole list, the loaded entries included), by entity.</summary>
    internal IReadOnlyDictionary<string, CritterEffectList> Critters => _critters;

    /// <summary>The blessings or the curses the hero holds, in the order it received them.</summary>
    internal IReadOnlyList<SessionBlessing> List(SessionBlessingKind kind) => Held(kind);

    private List<SessionBlessing> Held(SessionBlessingKind kind) => kind == SessionBlessingKind.Blessing ? _blessings : _curses;

    /// <summary>The hero receives a blessing or a curse. The entry its effect adds is <see cref="ChangeHeroEffects"/>'s.</summary>
    internal void ReceiveBlessing(SessionBlessingKind kind, SessionBlessing blessing) => Held(kind).Add(blessing);

    /// <summary>The hero loses the first blessing or curse of the number; the later ones move up.</summary>
    internal void LoseBlessing(SessionBlessingKind kind, int number) => Held(kind).RemoveAt(Held(kind).FindIndex(held => held.Number == number));

    /// <summary>The scripts of one move are done with the hero's blessings or curses: these are the ones they left it.</summary>
    internal void LeaveBlessings(SessionBlessingKind kind, IReadOnlyList<SessionBlessing> left)
    {
        Held(kind).Clear();
        Held(kind).AddRange(left);
    }

    /// <summary>The hero became another character (its race or gender changed): the entries stay, and <paramref name="ids"/> are the ones its new stats know them by.</summary>
    internal void HeroRemade(IReadOnlyList<AppliedEffectId?> ids)
    {
        _applied.Clear();
        _applied.AddRange(ids);
    }

    /// <summary>The hero gains and loses effects, one step after the other, in its list and in its stats. The rules kept are those of the numbers still in the list.</summary>
    internal void ChangeHeroEffects(CharacterStatsOwner stats, EffectStep[] steps, IReadOnlyDictionary<int, SessionEffectDefinition> definitions)
    {
        foreach (var step in steps)
        {
            if (step.Add is { } entry)
            {
                _entries.Add(entry);
                _applied.Add(ApplyStats(stats, entry, definitions));
            }
            else
            {
                if (_applied[step.RemoveAt] is { } id && stats.RemoveEffect(id).Disposition == CharacterStatsDisposition.Rejected)
                    throw new InvalidOperationException("Effect removal failed after admission.");
                _entries.RemoveAt(step.RemoveAt);
                _applied.RemoveAt(step.RemoveAt);
            }
        }
        _definitions.Clear();
        foreach (var number in _entries.Select(e => e.Number).Distinct()) _definitions[number] = definitions[number];
    }

    /// <summary>An NPC gains or loses effects: its list from now on. Always a new list object: the life stamp (<see cref="GameSessionOwner.QueryNpcLifeStamp"/>) tells a changed list by its reference (ARC-WORLD-4635).</summary>
    internal void ChangeCritterEffects(string npc, IEnumerable<SessionEffect> entries, IReadOnlyDictionary<int, SessionEffectDefinition> definitions) =>
        _critters[npc] = new(entries, definitions);

    /// <summary>Takes the first <paramref name="count"/> entries of <paramref name="number"/> off the list held for an NPC; returns how many went (0: no list, or none in it).</summary>
    internal int RemoveHeld(string npc, int number, int count)
    {
        if (!_critters.TryGetValue(npc, out var list)) return 0;
        var left = new List<SessionEffect>();
        var taken = 0;
        foreach (var entry in list.Entries)
            if (entry.Number == number && taken < count) taken++; else left.Add(entry);
        if (taken > 0) ChangeCritterEffects(npc, left, list.Definitions.Where(pair => left.Any(entry => entry.Number == pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value));
        return taken;
    }

    /// <summary>Whether an entry of the rule that comes or goes moves a critter's damage or load: it changes a maximum, or a stat the maxima and the encumbrance read.</summary>
    internal static bool MovesLife(SessionEffectDefinition rule) =>
        rule.Changes.Any(c => c.Kind == EffectAttributeKind.Special && c.Attribute is (int)EffectSpecial.MaxHitPoints or (int)EffectSpecial.MaxFatigue)
        || Stats(rule) is { } stats && stats.Modifiers.Any(m => m.Stat is CharacterStat.Strength or CharacterStat.Constitution or CharacterStat.Willpower);

    /// <summary>The rules of loaded lists are known now: a number an NPC's list holds without changes gets the rule <paramref name="loaded"/> gives, when that has some (ARC-WORLD-5360). Such a list becomes a new object, as every changed one.</summary>
    internal void LearnCritterRules(Func<int, SessionEffectDefinition> loaded)
    {
        foreach (var (entity, list) in _critters.ToArray())
        {
            var found = list.Definitions.Values.Where(rule => rule.Changes.IsEmpty).Select(rule => loaded(rule.Number)).Where(rule => !rule.Changes.IsEmpty).ToArray();
            if (found.Length == 0) continue;
            var definitions = new Dictionary<int, SessionEffectDefinition>(list.Definitions);
            foreach (var rule in found) definitions[rule.Number] = rule;
            ChangeCritterEffects(entity, list.Entries, definitions);
        }
    }

    internal SessionEffectState Capture() =>
        new([.. _entries], [.. _definitions.OrderBy(pair => pair.Key).Select(pair => pair.Value)], [.. _blessings], [.. _curses],
            [.. _critters.Select(pair => new SessionCritterEffectRecord(pair.Key, [.. pair.Value.Entries], [.. pair.Value.Definitions.OrderBy(d => d.Key).Select(d => d.Value)]))]);

    internal ImmutableArray<EffectModifier> Maximum(EffectSpecial special, IEnumerable<SessionEffectDefinition>? innate = null) => Modifiers(_entries, _definitions, special, innate);

    internal IReadOnlyList<ReactionModifier> Special(EffectSpecial special, IEnumerable<SessionEffectDefinition>? innate = null) =>
        Array.AsReadOnly(Modifiers(_entries, _definitions, special, innate).Select(m => new ReactionModifier(m.Operator, m.Value)).ToArray());

    /// <summary>The changes of one special value over the entries in list order; for the hero <paramref name="innate"/> are the rules of its innate entries, which stand first in its list.</summary>
    /// <remarks>ARC-MAGIC-1723: the original's special getters (0x4EAA20, 0x4EAA50, 0x4EAA80, 0x4EAAB0, 0x4EABC0) read the whole list: only the stat getter has an "ignore innate" form.</remarks>
    internal static ImmutableArray<EffectModifier> Modifiers(IEnumerable<SessionEffect> entries,
        IReadOnlyDictionary<int, SessionEffectDefinition> definitions, EffectSpecial special, IEnumerable<SessionEffectDefinition>? innate = null) =>
        [.. (innate ?? []).SelectMany(rule => rule.Changes).Concat(entries.SelectMany(entry => definitions[entry.Number].Changes))
            .Where(c => c.Kind == EffectAttributeKind.Special && c.Attribute == (int)special)
            .Select(c => new EffectModifier(Operator(c.Operator), c.Value))];

    /// <summary>ARC-AI-2750: the changes of the stat with the source's index <paramref name="stat"/> (the stats the character owner does not model, the level and the alignment) over the entries in list order, the hero's innate rules first.</summary>
    internal static ImmutableArray<EffectModifier> StatChanges(IEnumerable<SessionEffect> entries,
        IReadOnlyDictionary<int, SessionEffectDefinition> definitions, int stat, IEnumerable<SessionEffectDefinition>? innate = null) =>
        [.. (innate ?? []).SelectMany(rule => rule.Changes).Concat(entries.SelectMany(entry => definitions.TryGetValue(entry.Number, out var rule) ? rule.Changes : []))
            .Where(c => c.Kind == EffectAttributeKind.Stat && c.Attribute == stat)
            .Select(c => new EffectModifier(Operator(c.Operator), c.Value))];

    /// <summary>
    /// ARC-MAGIC-027 (MA-2): the resistance changes of the entries (the five resistances in the source's order, list order within each), for the effective resistance function
    /// (<see cref="CombatantRules.Resistances(DamageResistances, Arcanum.Simulation.Equipment.EquipmentResistances, int, bool, EffectResistances)"/>). A number without a rule has no changes.
    /// </summary>
    internal static EffectResistances Resistances(IEnumerable<SessionEffect> entries, IReadOnlyDictionary<int, SessionEffectDefinition> definitions,
        IEnumerable<SessionEffectDefinition>? innate = null)
    {
        // ARC-MAGIC-1700: the hero's innate entries stand first in its list, so their changes come first within each resistance (the rules are the host's, <see cref="GameSessionOwner.AttachInnateEffects"/>).
        var changes = (innate ?? []).SelectMany(rule => rule.Changes).Concat(entries.SelectMany(entry => definitions.TryGetValue(entry.Number, out var rule) ? rule.Changes : []))
            .Where(c => c.Kind == EffectAttributeKind.Resistance).ToArray();
        if (changes.Length == 0) return EffectResistances.None;
        IReadOnlyList<EffectModifier> Of(int attribute) =>
            Array.AsReadOnly(changes.Where(c => c.Attribute == attribute).Select(c => new EffectModifier(Operator(c.Operator), c.Value)).ToArray());
        return new(Of(0), Of(1), Of(2), Of(3), Of(4));
    }

    /// <summary>
    /// Whether the entries keep the hero within the bounds of its consumers whatever subset of them stays, so no later removal
    /// can be refused: at most <see cref="ReactionLimits.MaxModifiers"/> changes of each reaction value, and maxima below the
    /// pinned death damage in either direction even when the bounds that hold them and the changes that pull the other way
    /// are removed (a hero's maximum before effects is between 0 and <see cref="HeroMaximumCeiling"/>).
    /// </summary>
    internal static bool Bounded(IReadOnlyList<SessionEffect> entries, IReadOnlyDictionary<int, SessionEffectDefinition> definitions, long ceiling = HeroMaximumCeiling,
        IEnumerable<SessionEffectDefinition>? innate = null)
    {
        foreach (var special in new[] { EffectSpecial.Reaction, EffectSpecial.GoodReaction, EffectSpecial.BadReaction })
            if (Modifiers(entries, definitions, special, innate).Length > ReactionLimits.MaxModifiers) return false;
        foreach (var special in new[] { EffectSpecial.MaxHitPoints, EffectSpecial.MaxFatigue })
        {
            var modifiers = Modifiers(entries, definitions, special, innate);
            long Sum(StatModifierOperator op, bool positive) =>
                modifiers.Where(m => m.Operator == op && m.Value > 0 == positive).Sum(m => (long)m.Value);
            var highest = ceiling * (100 + Sum(StatModifierOperator.Percent, true)) / 100 + Sum(StatModifierOperator.Add, true);
            var fall = 100 + Sum(StatModifierOperator.Percent, false);
            var lowest = (fall < 0 ? ceiling * fall / 100 : 0) + Sum(StatModifierOperator.Add, false);
            foreach (var m in modifiers)
            {
                if (m.Operator == StatModifierOperator.Minimum) highest = Math.Max(highest, m.Value);
                if (m.Operator == StatModifierOperator.Maximum) lowest = Math.Min(lowest, m.Value);
            }
            if (highest >= LifeLimits.DeathHitPointDamage || lowest <= -LifeLimits.DeathHitPointDamage) return false;
        }
        return true;
    }

    /// <summary>The largest maximum hit points or fatigue a hero has before effects: every stat, the level and the bought points
    /// (ARC-WORLD-036) at their limits (<c>4 × points + WP + 2 × (ST + level) + 4</c>, <c>4 × points + 2 × (level + CN) + WP + 4</c>).</summary>
    internal const long HeroMaximumCeiling = 3 * LifeLimits.MaxStat + 2 * LifeLimits.MaxLevel + 4 + 4L * SessionAdvancementLimits.MaxHeroPoolPoints;

    /// <summary>The stat changes of a rule the character owner models, or null when it has none.</summary>
    internal static StatEffectDefinition? Stats(SessionEffectDefinition definition)
    {
        var modifiers = definition.Changes.Where(c => c.Kind == EffectAttributeKind.Stat && Stat(c.Attribute) is not null)
            .Select(c => new StatModifier(Stat(c.Attribute)!.Value, Operator(c.Operator), c.Value)).ToImmutableArray();
        return modifiers.IsEmpty ? null : new(definition.Number, modifiers);
    }

    /// <summary>
    /// A rule the session admits: a number in the tables' range, at most seven changes per collection, each naming an
    /// attribute of its collection with an admitted operator and at most nine digits, and every change the session models
    /// (the stats, the two maxima and the three reaction values) at most <see cref="SessionEffectLimits.MaxModelledMagnitude"/>;
    /// no divisor of 0 and no multiply or divide change on a maximum (ARC-WORLD-035).
    /// </summary>
    internal static bool IsValid(SessionEffectDefinition? definition)
    {
        if (definition is null || definition.Changes.IsDefault ||
            definition.Number is < SessionEffectLimits.FirstNumber or > SessionEffectLimits.LastNumber) return false;
        var counts = new int[Sizes.Length];
        foreach (var change in definition.Changes)
        {
            if ((uint)change.Kind >= (uint)Sizes.Length || change.Attribute < 0 || change.Attribute >= Sizes[(int)change.Kind] ||
                !Enum.IsDefined(change.Operator) || Math.Abs((long)change.Value) > SessionEffectLimits.MaxMagnitude ||
                ++counts[(int)change.Kind] > EffectRules.MaxChangesPerCollection) return false;
            if (Modelled(change) && Math.Abs((long)change.Value) > SessionEffectLimits.MaxModelledMagnitude) return false;
            // A divisor of 0 would fault the original; a factor on a maximum is refused, so the bounds of Bounded hold (no
            // installed rule has one).
            if (change.Operator == EffectChangeOperator.Divide && change.Value == 0) return false;
            if (change.Kind == EffectAttributeKind.Special && change.Attribute is (int)EffectSpecial.MaxHitPoints or (int)EffectSpecial.MaxFatigue &&
                change.Operator is EffectChangeOperator.Multiply or EffectChangeOperator.Divide) return false;
        }
        return true;
    }

    // The attribute counts of the six collections (stats, basic skills, tech skills, resistances, tech disciplines, special).
    private static readonly int[] Sizes = [28, 12, 4, 5, 8, 10];

    private static bool Modelled(EffectChange change) =>
        change.Kind == EffectAttributeKind.Stat ? Stat(change.Attribute) is not null
        : change.Kind == EffectAttributeKind.Resistance ? change.Attribute is >= 0 and <= 4
        : change.Kind == EffectAttributeKind.Special && Enum.IsDefined((EffectSpecial)change.Attribute);

    // The source's stat index of the stats the character owner models: 0..7 primary, 8..16 derived, 22 and 23 the points.
    private static CharacterStat? Stat(int attribute) => attribute switch
    {
        >= 0 and <= 7 => (CharacterStat)attribute,
        8 => CharacterStat.CarryWeight, 9 => CharacterStat.DamageBonus, 10 => CharacterStat.AcAdjustment, 11 => CharacterStat.Speed,
        12 => CharacterStat.HealRate, 13 => CharacterStat.PoisonRecovery, 14 => CharacterStat.ReactionModifier,
        15 => CharacterStat.MaxFollowers, 16 => CharacterStat.MagickTechAptitude,
        22 => CharacterStat.MagickPoints, 23 => CharacterStat.TechPoints,
        _ => null,
    };

    /// <summary>The skill changes of one collection (<see cref="EffectAttributeKind.BasicSkill"/> or <see cref="EffectAttributeKind.TechSkill"/>), in the entries' order.</summary>
    internal static IEnumerable<SkillModifier> Skills(IEnumerable<EffectChange> changes, EffectAttributeKind kind) =>
        changes.Where(c => c.Kind == kind).Select(c => new SkillModifier(c.Attribute, Operator(c.Operator), c.Value));

    internal static StatModifierOperator Operator(EffectChangeOperator op) => op switch
    {
        EffectChangeOperator.Add => StatModifierOperator.Add,
        EffectChangeOperator.Percent => StatModifierOperator.Percent,
        EffectChangeOperator.Minimum => StatModifierOperator.Minimum,
        EffectChangeOperator.Maximum => StatModifierOperator.Maximum,
        EffectChangeOperator.Multiply => StatModifierOperator.Multiply,
        EffectChangeOperator.Divide => StatModifierOperator.Divide,
        _ => throw new ArgumentOutOfRangeException(nameof(op)),
    };

    /// <summary>The innate entries the hero's list starts with: the race effect <c>64 + race</c>, then the female effect 330.</summary>
    internal static SessionEffect[] Innate(SessionHeroState hero) => hero.Gender == CharacterGender.Female
        ? [new(EffectRules.RaceEffectBase + HeroDomain.SourceRace(hero.Race), EffectCause.Race), new(EffectRules.FemaleEffect, EffectCause.Gender)]
        : [new(EffectRules.RaceEffectBase + HeroDomain.SourceRace(hero.Race), EffectCause.Race)];

    internal static bool IsInnate(SessionHeroState hero, int number) => Innate(hero).Any(e => e.Number == number);

    /// <summary>Causes the effect domain owns: not the race and gender setters' (innate), not the life domain's scars (injury).</summary>
    internal static bool OwnCause(EffectCause cause) =>
        Enum.IsDefined(cause) && cause is not (EffectCause.Race or EffectCause.Gender or EffectCause.Injury);

    /// <summary>
    /// ARC-SCRIPT-3760 (ledger TZ31, TZ32): the causes a durable entry of an item script's add effect, and of a saved list, may hold: the
    /// domain's own, and the race cause for a rule without stat changes (installed script 30155; the character owner admits no stat effect
    /// of an innate cause, and no installed script adds one). The innate race entry stays the setter's own, ahead of the durable list.
    /// </summary>
    internal static bool DurableCause(EffectCause cause, SessionEffectDefinition definition) =>
        OwnCause(cause) || cause == EffectCause.Race && Stats(definition) is null;

    // The entry's modelled stat changes into a character owner; its id, or null for a rule without any.
    internal static AppliedEffectId? ApplyStats(CharacterStatsOwner stats, SessionEffect entry, IReadOnlyDictionary<int, SessionEffectDefinition> definitions)
    {
        if (Stats(definitions[entry.Number]) is not { } modifiers) return null;
        var result = stats.AddEffect(modifiers, entry.Cause);
        return result.AddedEffect ?? throw new InvalidOperationException("Effect refused by the character owner after admission.");
    }

    // Saved effects: only with a hero; every entry of a durable cause (DurableCause) with a rule of its number, every rule admitted and in use,
    // by ascending number; the entries applied in order to the restored hero, whose life facts must stay valid.
    internal static GameSessionFailure Restore(SessionEffectState saved, HeroDomain? hero, LifeDomain life, long clockMs, out EffectDomain effects)
    {
        effects = new();
        if (hero is null)
            return saved.Hero.Count == 0 && saved.Definitions.Count == 0 && saved.Blessings.Count == 0 && saved.Curses.Count == 0
                ? GameSessionFailure.None : GameSessionFailure.InvalidSnapshot;
        // ARC-WORLD-035: each list holds a number once, received no later than the saved clock, with an effect number of the
        // tables that no innate entry has (its add would have been refused).
        foreach (var (list, into) in new[] { (saved.Blessings, effects._blessings), (saved.Curses, effects._curses) })
        {
            if (list.Count > SessionEffectLimits.MaxBlessings) return GameSessionFailure.EffectCapacityExceeded;
            foreach (var entry in list)
            {
                if (entry.TimeMs < 0 || entry.TimeMs > clockMs || into.Any(b => b.Number == entry.Number) ||
                    entry.Effect is < SessionEffectLimits.FirstNumber or > SessionEffectLimits.LastNumber ||
                    IsInnate(hero.State, entry.Effect)) return GameSessionFailure.InvalidEffect;
                into.Add(entry);
            }
        }
        if (saved.Hero.Count > SessionEffectLimits.MaxHeroEffects) return GameSessionFailure.EffectCapacityExceeded;
        var previous = int.MinValue;
        foreach (var definition in saved.Definitions)
        {
            if (!IsValid(definition) || definition.Number <= previous) return GameSessionFailure.InvalidEffect;
            previous = definition.Number;
            effects._definitions.Add(definition.Number, definition);
        }
        foreach (var entry in saved.Hero)
        {
            if (!effects._definitions.TryGetValue(entry.Number, out var rule) || !DurableCause(entry.Cause, rule) ||
                IsInnate(hero.State, entry.Number)) return GameSessionFailure.InvalidEffect;
            effects._entries.Add(entry);
            try { effects._applied.Add(ApplyStats(hero.Stats, entry, effects._definitions)); }
            catch (InvalidOperationException) { return GameSessionFailure.InvalidEffect; }
        }
        if (!Bounded(effects._entries, effects._definitions)) return GameSessionFailure.InvalidEffect;
        var used = effects._entries.Select(e => e.Number).ToHashSet();
        if (effects._definitions.Keys.Any(number => !used.Contains(number))) return GameSessionFailure.InvalidEffect;
        // The stats and maxima under every saved entry: the life rules must admit the hero's facts at its saved state.
        // A restore has no place yet; the stats are cut to their ranges in every place, so the bounds hold in all of them.
        var facts = LifeDomain.HeroFacts(hero.Stats, hero.State, new(0), 0,
            effects.Maximum(EffectSpecial.MaxHitPoints), effects.Maximum(EffectSpecial.MaxFatigue));
        return LifeRules.IsValid(facts) ? GameSessionFailure.None : GameSessionFailure.InvalidEffect;
    }

    // A save's NPC lists: ascending distinct mobile NPC entities, each list within the bound with a rule admitted and in use for every number, causes the source's. The maxima's bound depends on the NPC's
    // facts, which a restore does not have: the overlay checks the combined facts on use (WithWrittenEffects).
    internal GameSessionFailure RestoreCritters(IReadOnlyList<SessionCritterEffectRecord> saved)
    {
        if (saved.Count > SessionNpcEffectLimits.MaxCritters) return GameSessionFailure.EffectCapacityExceeded;
        string? previous = null;
        foreach (var record in saved)
        {
            if (record is null || !GameSessionOwner.NpcEffectEntity(record.Entity) || (previous is not null && string.CompareOrdinal(previous, record.Entity) >= 0)) return GameSessionFailure.InvalidSnapshot;
            previous = record.Entity;
            if (record.Entries.Count > SessionNpcEffectLimits.MaxEntries) return GameSessionFailure.EffectCapacityExceeded;
            var (entries, definitions) = (new List<SessionEffect>(), new Dictionary<int, SessionEffectDefinition>());
            var last = int.MinValue;
            foreach (var definition in record.Definitions)
            {
                if (!IsValid(definition) || definition.Number <= last) return GameSessionFailure.InvalidEffect;
                last = definition.Number;
                definitions.Add(definition.Number, definition);
            }
            foreach (var entry in record.Entries)
            {
                if (!Enum.IsDefined(entry.Cause) || !definitions.ContainsKey(entry.Number)) return GameSessionFailure.InvalidEffect;
                entries.Add(entry);
            }
            var used = entries.Select(e => e.Number).ToHashSet();
            if (definitions.Keys.Any(number => !used.Contains(number))) return GameSessionFailure.InvalidEffect;
            _critters.Add(record.Entity, new(entries, definitions));
        }
        return GameSessionFailure.None;
    }
}

/// <summary>ARC-MAGIC-1658, ARC-MAGIC-1723: a hero state a trial passes through before its steps and the rules of the innate entries the hero holds at that state (the removal stage lacks the removed cause's).</summary>
internal readonly record struct HeroStage(SessionHeroState State, ImmutableArray<SessionEffectDefinition> Innate);

/// <summary>One step of an effect change: append an entry, or remove the entry at an index of the durable list.</summary>
internal readonly record struct EffectStep(SessionEffect? Add, int RemoveAt);

/// <summary>One NPC's list in the effect domain: the entries and the rule of each number in use, copied from what it is given. It never changes: a changed list is a new object.</summary>
internal sealed class CritterEffectList(IEnumerable<SessionEffect> entries, IReadOnlyDictionary<int, SessionEffectDefinition> definitions)
{
    internal IReadOnlyList<SessionEffect> Entries { get; } = new List<SessionEffect>(entries);
    internal IReadOnlyDictionary<int, SessionEffectDefinition> Definitions { get; } = new Dictionary<int, SessionEffectDefinition>(definitions);
}
