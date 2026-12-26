using Arcanum.Simulation;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;

namespace Arcanum.Session;

/// <summary>ARC-MAGIC-1506: what an NPC carries as the encumbrance level reads it (0x45F790): the total weight of its list (0x461410, the NPC as holder), its effective carry weight (stat 8) and the level they give.</summary>
public sealed record SessionNpcCarry(int Weight, int CarryWeight, int Level);

/// <summary>ARC-COMBAT-5649: a strength write that changes an NPC's encumbrance level: the rule of effect 158 and the level after the write, for <see cref="GameSessionOwner.RecalculateNpcEncumbrance"/>.</summary>
internal sealed record NpcEncumbranceChange(SessionEffectDefinition Rule, int Level);

/// <summary>
/// ARC-MAGIC-1506 (the strength case of the base stat setter 0x4B0980, ledger RM3b): the setter reads the encumbrance level before it stores the new strength (0x45F790: the total weight of the NPC's list, 0x461410,
/// against its effective carry weight, stat 8, which the strength gives) and runs the recalculation 0x45F820 after it, which acts only when the level changed (WE5). The session knows an NPC's list when the map's inventory
/// seed holds it (the seed's items without the ones taken or dropped, then the made items the session added; a worn item is in it), so the level is readable for such an NPC, and the carry weight from the NPC's stored stats
/// with its effect list laid over them (the poison level and crippled legs of its life state under the getter 0x4B0490; no sector aptitude, as the hero's carry takes none).
/// </summary>
public sealed partial class GameSessionOwner
{
    /// <summary>
    /// The encumbrance of an NPC of the attached seed of <paramref name="map"/> if its base strength were <paramref name="strength"/> (the other stored stats as <paramref name="stored"/> gives them), or null when the session cannot
    /// say: no seed of the map, an NPC that is no holder of it, stats or a list that do not fit the character rules, an item the weight rules refuse.
    /// </summary>
    public SessionNpcCarry? QueryNpcCarry(SessionMapId map, SessionLifeTarget target, IReadOnlyList<int> stored, int strength)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(stored);
        if (target.IsHero || !NpcEffectEntity(target.Entity) || NpcCarriedItems(map, target.Entity!) is not { } items) return null;
        return NpcCarryStats(target, stored, strength) is { } stats ? NpcCarry(items, stats) : null;
    }

    // What an NPC's list in the map's seed holds, as the weight reads it, or null when the seed does not list the NPC.
    private CarriedItem[]? NpcCarriedItems(SessionMapId map, string npc) =>
        _inventory.Seeds.TryGetValue(map, out var seed) && seed.Holders.TryGetValue(npc, out var holder) && holder.Kind == SessionHolderKind.Npc
            ? [.. _inventory.Current(seed, holder, item => DroppedCell(map, seed, item)).Select(item => Incoming(item.Entity, item.Facts))] : null;

    // The effective carry weight, aptitude (in the equipment rules' range) and strength of an NPC with that base strength, under its effect list and life state; null for stats the character rules refuse.
    private (int CarryWeight, int Aptitude, int Strength)? NpcCarryStats(SessionLifeTarget target, IReadOnlyList<int> stored, int strength)
    {
        var life = _life.Critters.TryGetValue(target.Entity!, out var record) ? record.State : target.Loaded;
        var context = new CharacterStatContext(Math.Clamp(NpcSectorAptitude?.Invoke(target.Entity!) ?? 0, -CharacterStatRules.MaxSectorAptitudeAdjustment, CharacterStatRules.MaxSectorAptitudeAdjustment), Math.Clamp(life.PoisonLevel, 0, CharacterStatRules.MaxPoisonLevel), life.Conditions.HasFlag(LifeConditions.CrippledLegsBoth));
        if (NpcStats(target, stored, CharacterStat.Strength, strength) is not { } owner || owner.Query(context).Snapshot is not { } snapshot) return null;
        return (snapshot.GetEffective(CharacterStat.CarryWeight), Math.Clamp(snapshot.GetEffective(CharacterStat.MagickTechAptitude), EquipmentLimits.MinAptitude, EquipmentLimits.MaxAptitude), snapshot.GetEffective(CharacterStat.Strength));
    }

    // The load of a list for those stats; null for an item the weight rules refuse.
    private static SessionNpcCarry? NpcCarry(IReadOnlyList<CarriedItem> items, (int CarryWeight, int Aptitude, int Strength) stats)
    {
        try
        {
            var weight = CarryRules.TotalWeight(items, CarryHolder.Critter, stats.Aptitude);
            return new(weight, stats.CarryWeight, CarryRules.Level(weight, stats.CarryWeight));
        }
        catch (ArgumentOutOfRangeException) { return null; }
    }

    /// <summary>
    /// ARC-COMBAT-5649: what a write of an NPC's base strength from <paramref name="current"/> to <paramref name="next"/> does to its encumbrance, asked before the write by both writers (a spell's TraitIdx and a follower's auto-level scheme):
    /// the level is read before the store and the recalculation acts only when the level after it differs. The level is read from the list the session holds for the NPC: <paramref name="map"/>'s, else that of
    /// the attached map that lists it (a follower that walked with the hero to another map). Refused: InventoryUnavailable when the level cannot be read, EffectsUnavailable when it changes and there is no rule of effect 158 to add.
    /// </summary>
    /// <remarks>The strength case of the setter 0x4B0980, with the level 0x45F790 and the recalculation 0x45F820.</remarks>
    internal (GameSessionFailure Failure, NpcEncumbranceChange? Change) PlanNpcStrengthWrite(SessionLifeTarget target, SessionMapId map, IReadOnlyList<int> stored, int current, int next)
    {
        var listed = NpcCarryMap(map, target.Entity);
        if (QueryNpcCarry(listed, target, stored, current) is not { } before || QueryNpcCarry(listed, target, stored, next) is not { } after) return (GameSessionFailure.InventoryUnavailable, null);
        if (before.Level == after.Level) return (GameSessionFailure.None, null);
        return EncumbranceRule() is { } rule ? (GameSessionFailure.None, new(rule, after.Level)) : (GameSessionFailure.EffectsUnavailable, null);
    }

    // The map whose list the NPC's load is read from: the given one when its seed lists the NPC, else the attached map that does; the given one when none does (the level is then unreadable).
    private SessionMapId NpcCarryMap(SessionMapId map, string? npc) =>
        npc is null || _inventory.Seeds.TryGetValue(map, out var seed) && seed.Holders.ContainsKey(npc) || !NpcHolderSeed(npc, out var home, out _, out _) ? map : home;

    /// <summary>
    /// The rule of effect 158 the recalculation adds (<see cref="CarryRules.EffectNumber"/>): the one the host attached for the hero's recalculation (<see cref="AttachEncumbranceEffect"/>, read from the effect table), else the
    /// effect rules of the NPC lists (<see cref="NpcEffectRules"/>), else null: without a rule no entry can be added.
    /// </summary>
    internal SessionEffectDefinition? EncumbranceRule() =>
        _encumbranceEffect ?? (NpcEffectRules?.Invoke(CarryRules.EffectNumber) is { Number: CarryRules.EffectNumber } rule && EffectDomain.IsValid(rule) ? rule : null);

    /// <summary>
    /// The encumbrance recalculation of an NPC for the level it reaches (<paramref name="level"/>) on <paramref name="map"/>: every entry of effect 158 leaves its list (whatever added it) and the effect with the item cause is added
    /// <see cref="CarryRules.EffectEntries"/> times (one a level, eight at the heaviest); a level with a drain interval (4 and above) schedules the NPC's encumbrance fatigue timer unless one is pending
    /// (<see cref="ScheduleNpcEncumbranceDrain"/>, the caller asked <see cref="CanScheduleNpcEncumbrance"/> first). Two revisions when both the removal and the add change the list, none with <paramref name="revise"/> false (part of the change that caused it, as the hero's). Not the animation speed.
    /// </summary>
    /// <remarks>The recalculation 0x45F820 with the removal 0x4EA200, the add 0x4E9F70, the timer 0x45E820 (mode 1) and the animation speed 0x436FA0.</remarks>
    internal SessionEffectResult RecalculateNpcEncumbrance(SessionLifeTarget target, SessionMapId map, SessionEffectDefinition rule, int level, bool revise = true)
    {
        // The timer comes whether or not the list's own change is refused, as in the original, whose list add cannot fail.
        if (CarryRules.DrainIntervalMs(level) is { } delay) ScheduleNpcEncumbranceDrain(target, map, delay);
        var removed = ChangeNpcOps(Version, target, [new(null, default, 0, CarryRules.EffectNumber, int.MaxValue, null)], dryRun: false, revise);
        if (removed.Disposition == GameSessionDisposition.Rejected) return removed;
        var entries = CarryRules.EffectEntries(level);
        return entries == 0 ? removed : ChangeNpcOps(Version, target, [new(rule, EffectCause.Item, entries, null, 0, null)], dryRun: false, revise);
    }
}
