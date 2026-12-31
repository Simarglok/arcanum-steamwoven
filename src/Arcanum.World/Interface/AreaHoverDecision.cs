using Arcanum.Data.Area;
using Arcanum.Simulation.Ai;

namespace Arcanum.World;

/// <summary>A creature the pointer is on, as the combat mode sees it: <paramref name="Fights"/> false when it has no combat build.</summary>
public readonly record struct AreaHoverFoe(bool Dead, bool Follower, bool Fights, int Distance);

/// <summary>An inventory object the pointer is on: a placed item, a container or a dead body. <paramref name="TalksDead"/> is the body's spoken-with-dead spell flag.</summary>
public readonly record struct AreaHoverItem(bool Ground, bool TalksDead, int Distance);

/// <summary>
/// What the shown world answers about the pointed spot (ARC-DEV-4749), for <see cref="AreaHoverDecision"/>. Each question is asked only when the decision reaches it,
/// in the order below. Distances are Chebyshev cells from the hero, except the speaker's, which is the conversation's own.
/// </summary>
public interface IAreaHoverLive
{
    /// <summary>The spell targeting cursor's test of the point; null when no spell is being aimed.</summary>
    bool? SpellPasses();
    bool HasObject { get; }
    /// <summary>The map is fought on and the hero is in combat mode.</summary>
    bool CombatAim { get; }
    AreaHoverFoe? Foe();
    bool AltHeld { get; }
    bool LeftAltHeld { get; }
    /// <summary>The distance to the dead foe's body when it can be looted; null when it cannot.</summary>
    int? CorpseDistance();
    /// <summary>The weapon's range; null when the hero has no supported attack or cannot act.</summary>
    int? HeroReach();
    /// <summary>The distance to a present speaker the hero may talk to; null when there is none.</summary>
    int? SpeakerDistance();
    /// <summary>The distance to a use trigger (a door, a ladder); null when the object is none.</summary>
    int? TriggerDistance();
    AreaHoverItem? Item();
    /// <summary>The bare ground's answer, <see cref="AreaHover.Ground"/>; <see cref="AreaHoverAction.None"/> off the chart.</summary>
    AreaHoverAction Ground();
}

/// <summary>ARC-UI-005: what a left click would do at the pointed spot (talk, then use, then ground), given open guards.</summary>
public static class AreaHoverDecision
{
    public static AreaHoverAction Decide(IAreaHoverLive live)
    {
        ArgumentNullException.ThrowIfNull(live);
        // ARC-MAGIC-015: the targeting cursor answers for every point.
        if (live.SpellPasses() is { } passes) return passes ? AreaHoverAction.Cast : AreaHoverAction.CastNoTarget;
        if (!live.HasObject) return live.Ground();
        // ARC-COMBAT-005: in combat mode a living NPC is attacked; a corpse is looted only with Alt, a follower attacked only with left Alt (as the click decides).
        if (live.CombatAim && live.Foe() is { } foe)
        {
            // Without Alt the pick sees through a corpse (ARC-INPUT-1937), so a corpse reaches here only with an Alt key held.
            if (foe.Dead) return live.AltHeld && live.CorpseDistance() is { } corpse
                ? corpse <= AreaInventoryHost.Reach ? AreaHoverAction.Loot : AreaHoverAction.WalkToLoot
                : AreaHoverAction.None;
            if (foe.Follower && !live.LeftAltHeld || !foe.Fights || live.HeroReach() is not { } reach) return AreaHoverAction.None;
            return foe.Distance <= reach ? AreaHoverAction.Attack : AreaHoverAction.WalkToAttack;
        }
        // ARC-DEV-169: the hero talks from less than 5 cells (goal 21 node 4).
        if (live.SpeakerDistance() is { } speaker) return speaker < AiExecutorRules.HeroTalkRange ? AreaHoverAction.Talk : AreaHoverAction.WalkToTalk;
        if (live.TriggerDistance() is { } trigger) return trigger <= AreaTransitionCoordinator.UseRange ? AreaHoverAction.Use : AreaHoverAction.WalkToUse;
        if (live.Item() is { } item)
        {
            // ARC-DEV-175: the hero picks an item up standing on its tile (goal 15 walks with range 0); a body or a container is looted from the next cell (goal 81, range 1).
            if (item.Ground) return item.Distance <= 0 ? AreaHoverAction.PickUp : AreaHoverAction.WalkToPickUp;
            // ARC-DEV-304: a body with the spoken-with-dead spell flag is talked to by the click (goal 21), so the cursor says so.
            return AreaHover.Body(item.TalksDead, item.Distance, AreaInventoryHost.Reach, AiExecutorRules.HeroTalkRange);
        }
        return live.Ground();
    }
}

/// <summary>A pickable creature: its session entity, whether it is dead and its map row.</summary>
public readonly record struct AreaPickTarget(string Entity, bool Dead, AreaObjectRecord Row);

/// <summary>What the pick's click-through set reads (ARC-DEV-4749), for <see cref="AreaPickSparing"/>.</summary>
public interface IAreaPickLive
{
    bool AttackMapActive { get; }
    bool HeroInCombatMode { get; }
    /// <summary>A spell or item cursor, a lockpick, pick pocket or disarm is armed: another interface mode with its own mask.</summary>
    bool OtherCursorArmed { get; }
    /// <summary>The whole follower tree of the PC, followers of followers too.</summary>
    IReadOnlySet<string> FollowerTree();
    /// <summary>The tile box of the dead critters the pick hides; null when the original lists none.</summary>
    PickHideRules.Box? DeadBox();
    /// <summary>ARC-INPUT-2579: the tile the object stands on now (a walked NPC has left its map row's cell), the cell the pick's box tests a corpse on.</summary>
    (long X, long Y) LiveCell(AreaObjectRecord row);
    bool IsCompanion(AreaObjectKey key);
    AreaPickTarget? Target(AreaObjectKey key);
}

public static class AreaPickSparing
{
    /// <summary>ARC-INPUT-1937 (0x551F80, 0x4F28A0): what the mode-0 left-press pick sees through: in combat mode with no Alt key held the PC's followers and
    /// the dead critters (the click lands on the object or tile behind them), see <see cref="AreaHover.PickSeesThrough"/>; null when nothing is hidden. The hover pick
    /// (0x551910) takes the same mask, with the Alt state at that moment, so the tooltip and the cursor name what the press would reach.</summary>
    public static Func<AreaObjectKey, bool>? Spared(IAreaPickLive live, bool altHeld)
    {
        ArgumentNullException.ThrowIfNull(live);
        // The armed cursors and skills are other interface modes (the open spell and item cursors, lockpicks, pick pocket, disarm): they keep their own mask.
        return altHeld || live.OtherCursorArmed ? null : InCombat(live);
    }

    /// <summary>What the plain press in combat mode sees through, whatever cursor is armed now; null out of combat mode. Whom that press would name the pad names under an armed cursor too.</summary>
    public static Func<AreaObjectKey, bool>? InCombat(IAreaPickLive live)
    {
        ArgumentNullException.ThrowIfNull(live);
        if (!live.AttackMapActive || !live.HeroInCombatMode) return null;
        // ARC-INPUT-2517 (0x441260, 0x4411C0): the whole follower tree is hidden (a follower of a follower waiting under its NPC leader is no entry of the leader's array).
        var tree = live.FollowerTree();
        var box = live.DeadBox();
        return key => live.IsCompanion(key) || live.Target(key) is { } t
            && AreaHover.PickSeesThrough(true, false, t.Dead && InBox(box, live.LiveCell(t.Row)), tree.Contains(t.Entity));
    }

    private static bool InBox(PickHideRules.Box? box, (long X, long Y) cell) => box is { } b && b.Contains(cell.X, cell.Y);
}
