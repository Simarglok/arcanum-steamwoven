using System.Collections.Immutable;
using Arcanum.Data.Characters;
using Arcanum.Data.Combat;
using Arcanum.Data.Messages;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Party;
using Arcanum.Simulation.Sound;

namespace Arcanum.World;

/// <summary>
/// ARC-WORLD-036: the AREA viewer's auto-level data and its followers' level updates. The scheme data comes from
/// <c>rules\gamelevel.mes</c>, <c>rules\userlevel.mes</c> and <c>rules\spelllist.mes</c> (read with the hero's other start tables);
/// a follower's loaded sheet comes from its stored fields (<see cref="CombatFieldReader"/>) and its effects from the effect rules.
/// Godot-free; typed results, never an exception for data.
/// </summary>
public static class AreaAdvancement
{
    public const string GameSchemesPath = "rules/gamelevel.mes", UserSchemesPath = "rules/userlevel.mes", SpellsPath = "rules/spelllist.mes";
    private const int LevelStat = 17, UnspentStat = 21, MagickStat = 22, TechStat = 23, PoisonStat = 24, RaceStat = 27, MasteryIndex = 16;

    /// <summary>The session's scheme data from the three tables, or null with the reason (a rule the grammar refuses, an
    /// <c>IQ:</c> that is not a number).</summary>
    public static SessionAutoLevelRules? Rules(MesFile game, MesFile user, MesFile spells, out string? detail)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(spells);
        var schemes = new Dictionary<int, AutoLevelScheme>();
        for (var number = AutoLevelTables.FirstUserScheme; number <= AutoLevelTables.LastScheme; number++)
        {
            if (AutoLevelTables.Rule(game, user, number) is not { } text) continue;
            var parsed = AutoLevelRules.Parse(text.Span);
            if (parsed.Scheme is null)
            {
                detail = $"{(number < AutoLevelTables.FirstGameScheme ? UserSchemesPath : GameSchemesPath)} scheme {number} {parsed.Status}";
                return null;
            }
            schemes[number] = parsed.Scheme;
        }
        var willpower = AutoLevelTables.ReadSpellWillpower(spells);
        if (willpower.Minima is null)
        {
            detail = $"{SpellsPath} {willpower.Status} {willpower.Number}";
            return null;
        }
        detail = null;
        return SessionAutoLevelRules.Create(schemes, willpower.Minima);
    }

    /// <summary>
    /// A follower's loaded advancement and its modifiers from its stored fields: race, stats, level, points, magick and tech points
    /// and poison from the 28 base stats, skills, colleges, the mastered college (ARC-MAGIC-004; a book outside its ranges gives no
    /// admissible sheet) and degrees, hit and fatigue points and adjustments, the scheme and the
    /// monstrous test over its critter flags (<see cref="SoundCueRules.IsMonstrous"/>: undead, animal, monster or mechanical, the mask the combat build reads too); its effects' stat, skill and maxima changes through <paramref name="effect"/> (null for a number without a rule,
    /// which changes nothing). Null when the fields are not a critter's or give no admissible sheet.
    /// </summary>
    public static (SessionNpcAdvancement Loaded, AdvancementModifiers Modifiers)? Npc(string entity, CombatFields fields, Func<int, EffectRule?> effect) =>
        Npc(null, entity, fields, effect);

    /// <summary>
    /// ARC-MAGIC-1475: <see cref="Npc(string, CombatFields, Func{int, EffectRule?})"/> over the base stats a spell wrote into the NPC (<see cref="SessionCritterIndexedWrites.Apply"/>): the
    /// sheet a script reads and the one a recruit's advancement record is seeded from start from the written stats. ARC-WORLD-5507: the monstrous test reads the critter flags the session wrote over the stored ones, as the combat does. ARC-COMBAT-5703: the modifiers are those of the effect list and the poison the session holds for the NPC
    /// (<see cref="GameSessionOwner.QueryNpcModifiers"/>), so its sheet's skills, the AI's skill checks, a level step's purchases and the fight read one level. The stored fields without a session.
    /// </summary>
    public static (SessionNpcAdvancement Loaded, AdvancementModifiers Modifiers)? Npc(GameSessionOwner? session, string entity, CombatFields fields, Func<int, EffectRule?> effect)
    {
        ArgumentNullException.ThrowIfNull(fields);
        if (session is not null) fields = session.QueryCritterIndexedWrites(entity).Apply(fields);
        ArgumentNullException.ThrowIfNull(effect);
        if (fields.Critter is not { } critter || critter.BaseStats.Count <= RaceStat || critter.SpellTech.Count < MasteryIndex + 1 + AutoLevelRules.TechDisciplines ||
            critter.BaseStats[RaceStat] is < 0 or > 10) return null;
        var stats = critter.BaseStats;
        var flags = session is null ? critter.Flags : unchecked((uint)session.QueryObjectFlags(entity).Critter(unchecked((int)critter.Flags)));
        var sheet = new AdvancementSheet((CharacterRace)stats[RaceStat], SoundCueRules.IsMonstrous(flags), [.. stats.Take(AutoLevelRules.PrimaryStats)],
            stats[MagickStat], stats[TechStat], stats[LevelStat], stats[UnspentStat], [.. critter.BasicSkills], [.. critter.TechSkills],
            [.. critter.SpellTech.Take(AutoLevelRules.Colleges)], [.. critter.SpellTech.Skip(MasteryIndex + 1).Take(AutoLevelRules.TechDisciplines)],
            fields.Object.HitPoints, fields.Object.HitPointAdjustment, critter.FatiguePoints, critter.FatigueAdjustment,
            SpellBookRules.FromFields(critter.SpellTech)?.MasteredCollege ?? int.MinValue);
        var loaded = new SessionNpcAdvancement(entity, sheet, critter.AutoLevelScheme);
        // ARC-COMBAT-5703: the fight's own source (GameSessionOwner.Levelled): the effect list and the poison the session holds for the NPC, else the stored ones.
        var stored = SessionEffectDefinition.Modifiers((critter.Effects ?? []).Select(entry => effect(entry.Number)).OfType<EffectRule>().Select(SessionEffectDefinition.FromRule), stats[PoisonStat]);
        var modifiers = session?.QueryNpcModifiers(entity, stored) ?? stored;
        return AdvancementState(loaded, modifiers) ? (loaded, modifiers) : null;
    }

    /// <summary>
    /// Passes an award's follower step on as the source does after the hero's level step: to everyone of the hero's follower tree (0x441260: the direct ones in
    /// array order, then who follows each of them), each by the hero's old and new level, then to the waiting followers <see cref="ExperienceRules.WaitingFollowerGetsStep"/> admits under the session's rules (ARC-WORLD-047, ledger
    /// OL29, owner decision D7): the Original setting only one on the loaded map within the window's rectangle around the PC, Steamwoven
    /// every one wherever it waits. <paramref name="npc"/> gives an NPC's loaded sheet and effects (null when its map data cannot be
    /// read now); <paramref name="place"/> where a waiting one stands. A waiting follower whose sheet can be read gets its missed steps
    /// first; one whose sheet cannot be read keeps the step as missed (Steamwoven; the Original setting never reaches it). An NPC
    /// without an admissible sheet is skipped. Returns the followers whose level rose and the waiting ones whose step was deferred.
    /// ARC-SCRIPT-4021: <paramref name="wield"/> gives an NPC's context for the rewields its scheme's magick and tech point writes run.
    /// </summary>
    public static AreaFollowerLevelReport LevelFollowers(GameSessionOwner session, SessionExperienceAward? award,
        Func<string, (SessionNpcAdvancement Loaded, AdvancementModifiers Modifiers)?> npc, Func<string, AreaWaitingPlace> place,
        Func<string, SessionNpcWieldScripts?>? wield = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(npc);
        ArgumentNullException.ThrowIfNull(place);
        var raised = new List<SessionFollowerLevelResult>();
        var deferred = new List<string>();
        var applied = new List<SessionFollowerLevelResult>();
        if (award?.Followers is not { } step || session.AutoLevel is null) return new(raised.AsReadOnly(), deferred.AsReadOnly(), applied.AsReadOnly());
        var party = session.QueryParty();
        var rules = session.Rules.Experience;
        // An NPC's missed steps come before this one, as they came before it; when they cannot be applied the new step is not applied
        // out of order: a waiting follower keeps it with them (Steamwoven), a follower in the array skips it.
        bool Missed((SessionNpcAdvancement Loaded, AdvancementModifiers Modifiers) input)
        {
            var before = Level(session, input.Loaded.Entity, input.Loaded.Sheet.Level);
            var result = session.ApplyMissedFollowerLevels(session.Version, input.Loaded, input.Modifiers, wield?.Invoke(input.Loaded.Entity));
            if (result.Disposition == GameSessionDisposition.Changed && result.Record!.Sheet.Level != before) applied.Add(result);
            return result.Disposition != GameSessionDisposition.Rejected;
        }
        void Step((SessionNpcAdvancement Loaded, AdvancementModifiers Modifiers) input)
        {
            var result = session.LevelFollower(session.Version, input.Loaded, input.Modifiers, step, wield?.Invoke(input.Loaded.Entity));
            if (result.Disposition == GameSessionDisposition.Changed) raised.Add(result);
        }
        // ARC-COMBAT-5703: the step reads the sheet again: a rewield of the missed steps can have changed the effect list.
        // The original's loop has no death test (A5) and needs none: the death took the dead one out of the array, and who follows it out of the tree.
        foreach (var entity in session.QueryFollowerTree(SessionEventKinds.PlayerEntity))
            if (npc(entity) is { } input && Missed(input)) Step(npc(entity) ?? input);
        foreach (var entity in party.Others.Where(o => o.Standing == CompanionStanding.Waiting).Select(o => o.Entity))
        {
            var where = place(entity);
            // ARC-WORLD-4665: the waiting pass of 0x4A69C0 skips a follower the dead test 0x45D8D0 calls dead, a maximum fallen under the damage
            // included; the array loop above has no dead test in the original, and the missed steps are Steamwoven's own (left on the death mark).
            if (!ExperienceRules.WaitingFollowerGetsStep(where.Offset, where.Dead || session.QueryNpcDeadByLife(entity), rules)) continue;
            if (npc(entity) is { } input && Missed(input)) Step(npc(entity) ?? input);
            else if (!rules.WaitingFollowersStepOnlyNearPc
                && session.DeferFollowerLevel(session.Version, entity, step).Disposition == GameSessionDisposition.Changed) deferred.Add(entity);
        }
        // The level recalculation 0x4A69C0 ends with the Educator update 0x4C2950, after both loops: a follower is taught at the skill levels its own step gave it.
        AreaEducator.Teach(session, npc);
        return new(raised.AsReadOnly(), deferred.AsReadOnly(), applied.AsReadOnly());
    }

    /// <summary>
    /// ARC-WORLD-047: applies the missed level steps of every NPC the session holds them for whose sheet can be read now (its map
    /// loaded) and that is not dead, in ordinal entity order. Returns the results that changed the session.
    /// </summary>
    public static IReadOnlyList<SessionFollowerLevelResult> ApplyMissed(GameSessionOwner session,
        Func<string, (SessionNpcAdvancement Loaded, AdvancementModifiers Modifiers)?> npc, Func<string, SessionNpcWieldScripts?>? wield = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(npc);
        var applied = new List<SessionFollowerLevelResult>();
        if (session.AutoLevel is null) return applied.AsReadOnly();
        foreach (var entity in session.QueryMissedLevelEntities())
        {
            if (session.QueryNpcDead(entity) || npc(entity) is not { } input) continue;
            var result = session.ApplyMissedFollowerLevels(session.Version, input.Loaded, input.Modifiers, wield?.Invoke(entity));
            if (result.Disposition == GameSessionDisposition.Changed) applied.Add(result);
        }
        return applied.AsReadOnly();
    }

    /// <summary>The follower's level now: the session's record when it levelled it, else its stored level.</summary>
    public static int Level(GameSessionOwner session, string entity, int stored)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.QueryNpcAdvancement(entity)?.Sheet.Level ?? stored;
    }

    private static bool AdvancementState(SessionNpcAdvancement loaded, AdvancementModifiers modifiers) =>
        AutoLevelRules.IsValid(loaded.Sheet) && AutoLevelRules.IsValid(modifiers) && loaded.AutoLevelScheme is >= 0 and <= SessionAdvancementLimits.MaxScheme;
}

/// <summary>Where a waiting follower stands for the level step (ARC-WORLD-047): whether it is dead, and its tile offset from the PC when it
/// stands among the loaded objects (drawn on the current map), else null.</summary>
public readonly record struct AreaWaitingPlace(bool Dead, (int X, int Y)? Offset);

/// <summary>An award's follower step: the followers whose level rose by it, the waiting followers whose step was kept as missed, and
/// the missed steps applied first that raised a level.</summary>
public sealed record AreaFollowerLevelReport(IReadOnlyList<SessionFollowerLevelResult> Raised, IReadOnlyList<string> Deferred,
    IReadOnlyList<SessionFollowerLevelResult> MissedApplied);
