using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation.Character;

namespace Arcanum.World;

/// <summary>
/// ARC-MAGIC-1551 (FR-MAGIC-007): an NPC's stored fields as a reader of its raw stored stats sees them once a TraitIdx spell wrote into them (<see cref="SessionCritterIndexedWrites"/>, laid over the row's
/// fields by <see cref="SessionCritterIndexedWrites.Apply"/>). One helper for the readers that take an NPC's fields from its map row and not through the combat host (which lays the written entries over by
/// itself since ARC-MAGIC-1475): the greeting facts, the follow candidate's level and alignment, the hover window. The entity is the row's identity (<see cref="AreaConversationState.EntityId"/>), the one the
/// session keeps the written entries on, wherever the NPC stands.
/// </summary>
public static class AreaWrittenCritterFields
{
    /// <summary>The row's stored fields with the entries written into its NPC laid over them; null when the row's fields do not read. The stored fields themselves without a session or nothing written.</summary>
    public static CombatFields? Read(GameSessionOwner? session, AreaObjectRecord row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return Over(session, row, CombatFieldReader.Read(row).Fields);
    }

    /// <summary>Already-read stored fields of the row with the written entries laid over them (the fields themselves without a session or nothing written, or null for null).</summary>
    public static CombatFields? Over(GameSessionOwner? session, AreaObjectRecord row, CombatFields? fields)
    {
        ArgumentNullException.ThrowIfNull(row);
        return session is null || fields is null ? fields : session.QueryCritterIndexedWrites(AreaConversationState.EntityId(row)).Apply(fields);
    }

    /// <summary>
    /// ARC-MAGIC-1642, ARC-WORLD-5119: <paramref name="facts"/> (follow facts built once, for a companion template or an admitted visitor) with the level and alignment the stat getter (0x4B0490) gives now: the base a
    /// TraitIdx write or a script's adjust stat (action 137) put into the row's NPC, else the stored one, under the changes of the effect list the session holds for the NPC (a script's or spell's added effect), else of the
    /// stored list, clamped as <see cref="AreaCompanionData.Facts"/> does. A value whose base is neither written nor known (measured facts) stays as it is; the facts themselves without a session or when both values are the same.
    /// Not covered: the consent readers put the advancement record's level of a levelled NPC in place of this level, without the level effects (#5359; no installed effect changes stat 17).
    /// </summary>
    public static AreaCompanionFacts Refresh(GameSessionOwner? session, AreaObjectRecord row, AreaCompanionFacts facts)
    {
        ArgumentNullException.ThrowIfNull(row); ArgumentNullException.ThrowIfNull(facts);
        if (session is null) return facts;
        var entity = AreaConversationState.EntityId(row);
        var written = session.QueryCritterIndexedWrites(entity).Stats;
        var held = session.QueryHeldNpcEffects(entity);
        var level = Now(AreaCompanionData.LevelStat, facts.StoredLevel, facts.LevelModifiers, AreaCompanionData.MinLevel, AreaCompanionData.MaxLevel) ?? facts.Level;
        var alignment = Now(AreaCompanionData.AlignmentStat, facts.StoredAlignment, facts.AlignmentModifiers, AreaCompanionData.MinAlignment, AreaCompanionData.MaxAlignment) ?? facts.Alignment;
        return level == facts.Level && alignment == facts.Alignment ? facts : facts with { Level = level, Alignment = alignment };

        int? Now(int stat, int? stored, IReadOnlyList<EffectModifier> loaded, int min, int max) =>
            (written.TryGetValue(stat, out var value) ? value : stored) is { } from
                ? Math.Clamp(EffectModifiers.Apply(from, held is null ? loaded : AreaAiHost.EffectChangesOf(held, stat)), min, max) : null;
    }

    /// <summary>
    /// The NPC's intelligence now, as the dumb test (0x45FC00) of a line's speaker reads it through the stat getter (0x4B0490): <paramref name="fields"/> (its stored fields with the written entries, <see cref="Read"/>), a follower's
    /// advancement record over them, under its effect list (<see cref="GameSessionOwner.QueryNpcScriptStat"/>, the scripts' own reader). The stored value for an NPC whose life facts do not build; null without critter stats.
    /// </summary>
    public static int? Intelligence(GameSessionOwner session, AreaObjectRecord row, CombatFields? fields)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(row);
        if (fields?.Critter is not { } critter || critter.BaseStats.Count != CombatFieldReader.BaseStats) return null;
        var entity = AreaConversationState.EntityId(row);
        var now = SessionCritterCombat.From(entity, fields).Combat is { } built ? session.QueryNpcScriptStat(entity, built.Target, critter.BaseStats, IntelligenceStat, 0) : null;
        return now ?? critter.BaseStats[IntelligenceStat];
    }

    private const int IntelligenceStat = 4;

    /// <summary>A key that names the entries written into the row's NPC and the effect list the session holds for it (empty without a session or when there is neither), for a cache of values built from them.</summary>
    public static string Signature(GameSessionOwner? session, AreaObjectRecord row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (session is null) return "";
        var entity = AreaConversationState.EntityId(row);
        var written = session.QueryCritterIndexedWrites(entity).Signature;
        return session.QueryHeldNpcEffects(entity) is { } held ? $"{written}|effects:{string.Join(',', held.Entries.Select(entry => entry.Number))}" : written;
    }
}
