// smoke zones: as src/Arcanum.World/Combat/AreaHeroBlows.cs
using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;

namespace Arcanum.World;

/// <summary>
/// The attack event (0x4A9650) of the hero's blow or shot on an object that is no critter (a door, window, container, scenery or trap; ledger R5766-9): the hero's direct followers take the object as their focus, without the lock.
/// A blow raises it from the dispatcher (0x4B3170 at 0x4B337B), a shot where it strikes (0x4B2690). The event for a critter is the critter blow's own (<see cref="AreaHeroBlows.Critter"/>).
/// </summary>
public static class AreaHeroAttackEvents
{
    /// <summary>The id the AI host knows an object by: the cast map's, which names rows the session's <paramref name="entity"/> does not (as the attack order's, <see cref="AreaCompanionOrders.Target"/>).</summary>
    public static string ObjectId(IProjectileLive live, AreaObjectKey key, string entity)
    {
        ArgumentNullException.ThrowIfNull(live);
        return live.CastMap?.IdOf(key) ?? entity;
    }

    /// <summary>The id the AI host knows the goal's target by; null for a wall, whose event ends at once.</summary>
    public static string? IdOf(IProjectileLive live, AreaHeroAttackGoal goal)
    {
        ArgumentNullException.ThrowIfNull(goal);
        return goal.Wall ? null : goal.Combat is not null ? goal.Entity : ObjectId(live, goal.Row.Key, goal.Entity);
    }

    /// <summary>
    /// The event of a blow on the object <paramref name="struck"/> that did not fly and was not refused. <paramref name="blocked"/> is the aimed target when the object stopped the line of fire to it (EX15): the Original setting then tells
    /// of the aimed target, Steamwoven of the object with the accidental bit, for which a follower does nothing (<see cref="HostilityRules.RangedBlockerNotice"/>).
    /// </summary>
    public static void ObjectBlow(IProjectileLive live, SessionObjectAttackResult result, string struck, AreaHeroAttackGoal? blocked, Loudness noise)
    {
        ArgumentNullException.ThrowIfNull(live); ArgumentNullException.ThrowIfNull(result);
        if (result.Shot is not null || !Took(result)) return;
        if (blocked is null) live.AiBuilt?.HeroAttacked(struck, noise);
        else live.AiBuilt?.HeroBlockerAttacked(IdOf(live, blocked), struck, noise);
    }

    /// <summary>The event of a shot at its strike on an object: deliberate for the object it was sent at (<paramref name="aimed"/>, a blocker the shot was redirected to included), accidental for one it met on its way (EX14).</summary>
    public static void ObjectShot(IProjectileLive live, SessionObjectAttackResult result, AreaObjectAttackTarget struck, bool aimed)
    {
        ArgumentNullException.ThrowIfNull(live); ArgumentNullException.ThrowIfNull(result); ArgumentNullException.ThrowIfNull(struck);
        if (!Took(result)) return;
        var id = ObjectId(live, struck.Row.Key, struck.Entity);
        if (aimed) live.AiBuilt?.HeroAttacked(id);
        else live.AiBuilt?.HeroStrayAttacked(id);
    }

    private static bool Took(SessionObjectAttackResult result) => result.Disposition != GameSessionDisposition.Rejected && result.Resolution?.Refusal == AttackRefusal.None;
}
