using Arcanum.Data.Lighting;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;

namespace Arcanum.Session;

/// <summary>
/// A broken night lamp that waits for its respawn, at a load of its sector (ledger R5759-3, R6292-1 to R6292-3). The original's sector fold writes the off flag of night scenery from the hour and the tile and does not
/// ask whether the scenery is broken; its hourly refresh does ask. So the lamp stands again after a load by night or on an indoor tile, keeps standing past the morning, and goes again at a load by day; its respawn event stays.
/// The condition word of the lamp holds what the fold needs, its cell and whether the tile is outdoor, because the session holds no list of the map's static objects.
/// </summary>
internal static class BrokenNightScenery
{
    // Above the condition byte and the 49 bits of the packed cell.
    private const long OutdoorBit = 1L << 60;

    /// <summary>The recorded word of <paramref name="condition"/>: for night scenery that waits for its respawn with its cell and tile, for any other object the bare condition.</summary>
    internal static long Word(SessionObjectCondition condition, SessionObjectBaseline baseline) =>
        AwaitsRespawn(condition) && baseline.NightOutdoor is { } outdoor ? (long)condition | GameSessionOwner.SpillValue(baseline.Cell) | (outdoor ? OutdoorBit : 0) : (long)condition;

    /// <summary>Whether a scenery of this condition is broken and has its respawn event pending (scenery flag 0x400), switched off or standing again.</summary>
    internal static bool AwaitsRespawn(SessionObjectCondition? condition) => condition is SessionObjectCondition.Off or SessionObjectCondition.StandsBroken;

    /// <summary>
    /// The load of <paramref name="loaded"/> sectors of <paramref name="map"/> at <paramref name="hour"/>: each broken night lamp in them is switched on or off as the original's fold (0x4F7940) does when <paramref name="returns"/>
    /// (<see cref="LifecycleRuleProfile.SectorLoadReturnsBrokenNightScenery"/>), and is off otherwise. True when a lamp changed.
    /// </summary>
    internal static bool Fold(SessionMapChanges maps, SessionMapId map, IReadOnlySet<ResidentSector> loaded, int hour, bool returns)
    {
        var changed = false;
        foreach (var (entity, word) in maps.FieldValues(map, GameSessionOwner.ObjectConditionProperty))
        {
            if (GameSessionOwner.RecordedObject(maps, map, entity) is not { Condition: { } condition, Spill: { } cell } || !AwaitsRespawn(condition) || !loaded.Contains(ResidentSector.Of(cell))) continue;
            var next = returns && !NightScenery.Off((word & OutdoorBit) != 0, hour) ? SessionObjectCondition.StandsBroken : SessionObjectCondition.Off;
            if (next == condition) continue;
            maps.Set(map, MapChangeKey.ForEntity(entity, GameSessionOwner.ObjectConditionProperty), word & ~0xFFL | (long)next);
            changed = true;
        }
        return changed;
    }
}
