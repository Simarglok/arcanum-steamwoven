using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>What the hero's blow strikes when its line of fire is stopped by another object.</summary>
public enum AreaHeroBlockerKind
{
    /// <summary>A living critter with combat values: the critter attack.</summary>
    Critter,
    /// <summary>A door, window, container, scenery or trap: the object attack.</summary>
    Object,
    /// <summary>A wall: the shot takes it and nothing else (ledger RH5).</summary>
    Wall,
    /// <summary>Anything else (a critter without combat values, an item): striking it is not ready.</summary>
    NotReady,
}

/// <summary>The thing that stopped the hero's line of fire, as the blow takes it: <see cref="Critter"/> or <see cref="Object"/> by <see cref="Kind"/>.</summary>
public sealed record AreaHeroBlocker(AreaHeroBlockerKind Kind, AreaObjectRecord Row, AreaCombatTarget? Critter = null, AreaObjectAttackTarget? Object = null)
{
    /// <summary>What the session's throw is told of it (ARC-COMBAT-6465).</summary>
    public SessionThrowObject Thrown => new() { Target = Object?.Object, Item = Object?.Item, ItemFacts = Object?.ItemFacts, Wall = Kind == AreaHeroBlockerKind.Wall };
}

/// <summary>
/// ARC-DEV-4725 (viewer rules slice S3 remainder (f)): what the hero's blow on the ranged path strikes (0x4B3170 with flag 0x200, ledger RA4): the line of fire to the aimed object, and what its blocker is. The viewer and
/// the quest kit call these; the hit itself is the session's (<see cref="AreaHeroAttackRequests"/>).
/// </summary>
public static class AreaHeroStrikes
{
    /// <summary>The line of fire from the hero's cell <paramref name="from"/> to <paramref name="target"/>'s live cell, as the reach test reads it (<see cref="LineOfFireRules.ReachTrace"/>); null without a
    /// line-of-fire map or a target cell.</summary>
    public static LineOfFireTrace<AreaObjectRecord>? Trace(IProjectileLive live, GameSessionOwner owner, CellCoord from, AreaObjectRecord target)
    {
        return Trace(live, owner, from, target, live.HeroLineOfFire());
    }

    /// <summary>The same line over a given map; null without one.</summary>
    public static LineOfFireTrace<AreaObjectRecord>? Trace(IProjectileLive live, GameSessionOwner owner, CellCoord from, AreaObjectRecord target, AreaLineOfFire? map)
    {
        if (target.WorldX is null || target.WorldY is null || map is null) return null;
        return LineOfFireRules.ReachTrace(from, 0, 0, live.NpcCell(target), map, owner.Rules.Combat);
    }

    /// <summary>ARC-COMBAT-015: what the shared check reads of a line traced to <paramref name="struck"/> (SC8): its cost and whether another object stops it.</summary>
    public static SessionLineOfFire? ShotLine(LineOfFireTrace<AreaObjectRecord>? trace, AreaObjectRecord struck) =>
        trace is null ? null : new SessionLineOfFire(Math.Min(trace.Cost, AttackResolver.MaxMagnitude), trace.Blocker is { } b && b.Key != struck.Key);

    /// <summary>ARC-COMBAT-012: the object of <paramref name="trace"/> that takes the blow in place of the aimed one; null when nothing but the aimed object stops the line.</summary>
    public static AreaObjectRecord? Interceptor(LineOfFireTrace<AreaObjectRecord>? trace, AreaObjectRecord aimed) =>
        trace?.Blocker is { } blocker && blocker.Key != aimed.Key ? blocker : null;

    /// <summary>ARC-COMBAT-012/015: what the blow on <paramref name="blocker"/> is. A companion on the line is struck like any critter (ARC-COMBAT-2568, RH6).</summary>
    public static AreaHeroBlocker Blocker(IProjectileLive live, GameSessionOwner owner, AreaObjectRecord blocker)
    {
        if (live.TargetOf(blocker.Key) is { Dead: false, Build.Combat: not null } npc) return new(AreaHeroBlockerKind.Critter, blocker, Critter: npc);
        if (live.ObjectTargets?.Target(owner, blocker.Key, live.Trapped) is { Refusal: null } thing && thing.Kind is not DamageableObjectKind.Item)
            return new(AreaHeroBlockerKind.Object, blocker, Object: thing);
        return new(blocker.Type == 0 ? AreaHeroBlockerKind.Wall : AreaHeroBlockerKind.NotReady, blocker);
    }
}
