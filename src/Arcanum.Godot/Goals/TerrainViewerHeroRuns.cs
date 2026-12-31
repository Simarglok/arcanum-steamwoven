using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-SCRIPT-4321: the feet and the starts of the hero's goals are the shared HeroAdapter (Arcanum.World); the ports below are the viewer's own (attack, cast, targets, doors, the body states).
// ARC-DEV-146 (MIG13 S10b): the hero's walk is a run of the goal table (goal 3, or 4 when the always-run rule makes the hero a runner; owner pc), and so is its turn (goal 53). The tile click's walk starter and the right release's interrupt
// go through the table (AreaHeroRunsHost); the frame step hands the run to the hero host through the router; the run's end node stops the route, whose feet (the route follower and the grid actor) still take the
// steps (goal-table.md S10b: the stepper does not walk the hero yet).
public partial class TerrainViewerApp
{
    /// <summary>
    /// ARC-DEV-164: the hero can act: it lives and is not lying down. A session without a hero (the viewer's diagnostic PC profile, without <c>--hero</c>, and the synthetic fixtures; the original
    /// never has one) has no life to read, so its actor acts as it did before the walk went through the table (ARC-DEV-146).
    /// </summary>
    private protected bool HeroActing(GameSessionOwner session) => !HeroLyingDown && (session.QueryHeroLife() is not { } life || life.Status.IsActive);

    /// <summary>ARC-DEV-302: the hero lives, is conscious, stands and is not stunned, and only a paralysis or stone keeps it from acting (AreaSpellHolds, ARC-DEV-4766).</summary>
    private bool HeroOnlyHeld(GameSessionOwner session) => AreaSpellHolds.HeroOnlyHeld(session, HeroLyingDown);

    private protected readonly KeptWith<GameSessionOwner, AreaHeroRunsHost> _heroRunsHost = new();

    /// <summary>ARC-DEV-149: the hero walks: a run of its walk is on the table (the table plans and gives the route its steps), or the route follows a goal of its own (an approach).</summary>
    internal bool HeroWalking => _worldRoute is { Status: RouteFollowStatus.Following } || HeroRunsHost()?.WalkRun is not null;

    /// <summary>The hero host as far as it belongs to the shown session; null when there is none or when it still belongs to a replaced session (a quick load, a carried session: its session is disposed). The goal-step router and the smokes go through this; <see cref="HeroRunsHost"/> replaces the stale host.</summary>
    private protected AreaHeroRunsHost? ShownHeroRunsHost => _heroRunsHost.Of(_areaSession);

    /// <summary>The hero host of the shown session (null without one: the synthetic fixtures have none). A new session (a reload, a carried session) gives up the old host's runs first.</summary>
    private protected AreaHeroRunsHost? HeroRunsHost()
    {
        // A frame between two scenes finds no shown session while a landing, an exit or a window move carries it: its hero's runs (an effect that goes on) are not the frame's to end (ARC-WORLD-6380, ledger ES11).
        if (_areaSession is null && _mapHandoff?.Session is { } carried && ReferenceEquals(_heroRunsHost.Last?.Session, carried)) return null;
        if (_areaSession is not { } session) { _heroRunsHost.Last?.LoseAll("the session ended"); _heroRunsHost.Clear(); return null; }
        if (_heroRunsHost.Of(session) is { } host) return host;
        _heroRunsHost.Last?.LoseAll("the session changed");
        return _heroRunsHost.Set(session, new(session, HeroAdapter) { KnockbackEnds = KnockbackRunEnded });
    }

    // The end nodes of a hero walk run the session ended by itself (a round's start sweep, a map's close); the shown host answers for them.
    private void HeroRunEnded(GoalRunEnd end) => ShownHeroRunsHost?.EndNodes(end);

    private protected static CellCoord WorldTile(AreaGridSession grid, CellCoord chartTile)
    {
        var world = grid.Chart.ToWorld(chartTile);
        return new(checked((int)world.X), checked((int)world.Y));
    }

    private sealed class ViewerHeroPorts(TerrainViewerApp app) : IHeroPorts
    {
        private AreaGridSession? Grid => app._worldActor.Session as AreaGridSession;

        public void HeroStunEnds() => app.HeroStunEnded();
        public SessionGoalStepAnswer? StepHeroStun(GoalRun run) => app._aiHost?.StepHeroStun(run);
        public SessionGoalStepAnswer? StepHeroFidget(GoalRun run) => app._aiHost?.StepHeroFidget(run);
        public void HeroFidgetEnds() => app._aiHost?.ClearHeroArt();
        public void HeroFalls(bool on) => app.HeroForcedDown(on);
        public bool HeroFellDown => app.HeroFellDownNow;
        public bool HeroStandsUp => app.HeroStandsUpNow;
        public HeroOrderRise HeroRisesForOrder() => app._heroKnockdown.RisesForOrder();
        public bool HeroLosesStun() => app._heroKnockdown.LosesStun();
        public bool HeroStateMayWait(bool getUp) => app.HeroStateMayWait(getUp);
        public void HeroDyingEnded() => app.SpellCasterNow()?.DyingAnimationEnded(Arcanum.Session.SessionSpellCaster.Hero);

        public void IdleRestart(GoalHandle ending) => app._aiHost?.IdleRestart(AiSchedulerRules.Pc, ending);


        // ---- ARC-DEV-169 (MIG13 S11a): the hero's talk goal 21 and its approach 8 ----

        // The speaker the goal names, standing here: its world cell (where a moving companion stands now). A speaker that is no longer here (gone, dead, carried off) ends the goal.
        public AiHeroTarget? ObjectTarget(string target)
        {
            // ARC-DEV-176: a door or window of the shown map is named by its session entity; a destroyed one is gone.
            if (app._areaDoors is { } doors && doors.PortalOf(target) is { } portal)
                return doors.DoorValid(target) ? new(new(checked((int)portal.Cell.X), checked((int)portal.Cell.Y)), Portal: true) : null;
            if (app.UseKeyOf(target) is { } used)
            {
                // ARC-DEV-175: a thing to pick up or loot (an item on the ground, a body, a container, a junk pile) is an inventory target; a pickup's range is the goal's own (0), a loot's is the container's (1, goal 81 node 1).
                if (IsInventoryTarget(target) && app.InventoryActive && app.AreaInventoryTargetOf(used) is { } inventory)
                {
                    var (ix, iy) = app.LiveWorldCell(inventory.Row);
                    return AreaInventoryApproach.Target(app.HeroAdapter, Grid, inventory.Kind, ix, iy);
                }
                if (app._mapTransfers is { } transfers && transfers.Site(used) is not null && Grid is { } grid)
                    return Arcanum.World.HeroAdapter.ExitTarget(transfers, used, grid, app.RouteSourceFor(grid),
                        app._areaSession?.Rules.Navigation.FarClickDoesNotMove != true);
                return app.UseObjectRow(used) is { WorldX: { } ux, WorldY: { } uy } ? new(new(checked((int)ux), checked((int)uy)), UseRange: app.UseRange) : null;
            }
            // ARC-DEV-184: the victim of a pick pocket is named by its session entity (the steal window's holder).
            if (app.PickPocketRowOf(target) is { } victim) { var (vx, vy) = app.LiveWorldCell(victim); return new(new(checked((int)vx), checked((int)vy))); }
            // ARC-DEV-365: an object the item cursor picked is named by the cast host's id; goal 39 reads its cell here.
            if (app.SpeakerOfTarget(target) is not { } speaker) return app.ItemAimObjectTarget(target);
            // ARC-AI-1320 (GT122): goal 21 does not refuse a dead target (node 1 tests only that the target is there): a body stays the talk's target.
            if (!app.SpeakerPresent(speaker, includeDead: true)) return null;
            var (x, y) = app.SpeakerCell?.Invoke(speaker) ?? (speaker.WorldX, speaker.WorldY);
            return new(new(checked((int)x), checked((int)y)));
        }

        // A plain object's use asks its own rule, which the use itself asks again; the inventory's targets and doors take the general test.
        public bool? UsableFromHere(string target) =>
            Grid is { } grid && app._mapTransfers is not null && app._areaDoors?.PortalOf(target) is null && !IsInventoryTarget(target) && app.UseKeyOf(target) is { } used && app.UseObjectRow(used) is not null
                ? app.UsableFrom(used)(grid.State.CommittedCell) : null;

        // The cell next to the speaker the approach walks to (goal 8's plan, range 1), as the objects' approaches pick theirs.
        public CellCoord? ApproachTile(string target, int range)
        {
            if (app._areaDoors?.PortalOf(target) is { } door)
                return Grid is { } doorGrid && app.HeroAdapter.ReachCell(doorGrid, door.Cell.X, door.Cell.Y, range, portal: true) is { } doorCell ? WorldTile(doorGrid, doorCell) : null;
            if (app.UseKeyOf(target) is { } used)
            {
                if (IsInventoryTarget(target) && app.InventoryActive && app.AreaInventoryTargetOf(used) is { } inventory)
                {
                    var (ix, iy) = app.LiveWorldCell(inventory.Row);
                    return AreaInventoryApproach.ApproachTile(app.HeroAdapter, Grid, inventory.Kind, ix, iy, range);
                }
                return Grid is { } usedGrid && app.UseApproachCell(usedGrid, used, range) is { } usedCell ? WorldTile(usedGrid, usedCell) : null;
            }
            if (Grid is { } victimGrid && app.PickPocketRowOf(target) is { } victimRow)
            {
                var (vx, vy) = app.LiveWorldCell(victimRow);
                return app.HeroAdapter.ReachCell(victimGrid, vx, vy, range) is { } victimCell ? WorldTile(victimGrid, victimCell) : null;
            }
            if (Grid is not { } grid || app.SpeakerOfTarget(target) is not { } speaker) return app.ItemAimApproach(target, range);
            var (x, y) = app.SpeakerCell?.Invoke(speaker) ?? (speaker.WorldX, speaker.WorldY);
            return app.HeroAdapter.ReachCell(grid, x, y, AiExecutorRules.HeroTalkApproachRange) is { } cell ? WorldTile(grid, cell) : null;
        }

        // ARC-DEV-181 (MIG13 S12a): the attack goals' ports are the viewer's attack (the target, the reach, the swing, the hit and the repeat).
        public AiHeroAttackTarget? AttackTarget(string target) => app.HeroAttackTarget(target);
        public bool AttackPossible(string target) => app.HeroAttackPossible(target);
        public bool InAttackReach(string target) => app.HeroInAttackReach(target);
        public CellCoord? AttackApproachTile(string target) => app.HeroAttackApproachTile(target);
        public bool AttackWalkInReach(string target, CellCoord cell) => app.HeroAttackWalkInReach(target, cell);
        public AiAttackSwing? HeroBeginAttack(string target) => app.HeroBeginAttack(target);
        public void HeroFaceAttack(string target) => app.HeroFaceAttack(target);
        public void HeroAttackHit(string target) => app.HeroAttackHit(target);
        public Arcanum.Simulation.Combat.AttackFireOn? HeroFireOnTiming(string target) => app.HeroFireOnTiming(target);
        public bool HeroFiresOn(string target) => app.HeroFiresOn(target);
        public bool HeroAttackRepeats(string target) => app.HeroAttackRepeats(target);
        public void AttackEnds(string target, AiExecutorReason reason) => app.HeroAttackEnds(target, reason);
        public void HeroClickNoWalkEnds(GoalType goal, string target) { if (goal == GoalType.UseItem) app.ItemAimHost.NotReached(behindWindow: false); else app.HeroClickNoWalkEnds(goal, target); }
        public void HeroClickWindowEnds(GoalType goal, string target) { if (goal == GoalType.UseItem) app.ItemAimHost.NotReached(behindWindow: true); else app.HeroClickNoWalkEnds(goal, target, "the walk ended behind the window"); }
        public void HeroClickHeldEnds(GoalType goal, string target) { if (goal == GoalType.UseItem) app.ItemAimHost.NotReachedHeld(); else app.HeroClickNoWalkEnds(goal, target, AreaItemAimHost.HeldLine); }
        public AiAttackSwing? HeroBeginThrow(string item, CellCoord tile) => app.HeroBeginThrow(item, tile);
        public bool HeroThrowItem(string item, CellCoord tile) => app.HeroThrowItem(item, tile);
        public void HeroThrowEnds(string item, AiExecutorReason reason) => app.HeroThrowEnds(item, reason);
        public AiCastGoalStart HeroStartCast(int run) => app.HeroStartCast(run);
        public bool HeroFaceCast(int run) => app.HeroFaceCast(run);
        public AiCastSwing HeroBeginCast(int run) => app.HeroBeginCast(run);
        public bool HeroCastActionFrame(int run) => app.HeroCastActionFrame(run);
        public bool HeroReleaseCast(int run) => app.HeroReleaseCast(run);
        public void HeroCastEnds(int run, HeroCastEnd how) => app.HeroCastEnds(run, how);
        public void HeroCastInterrupted(int run, string why) => app.HeroCastInterrupted(run, why);
        public bool HeroFaceSkill(string target) => app.HeroFaceSkill(target);
        public void HeroPickPocket(string target, string item, bool plant) => app.HeroPickPocketAsked(target, item, plant);
        public int? HeroPickPocketClip(string target) => app._pickPocketPending is not null ? null : app._heroSkillClip.Begin(app._areaSession, app.HeroRunsHost()?.SkillRun, app._worldActor, app.WorldMilliseconds());
        public void HeroPickLock(string target, string item) => app.HeroPickLockAsked(target, item);

        // ARC-DEV-365 (T-g): the item use goals 39 and 41.
        public CellCoord? ItemTileApproach(CellCoord tile, int range) => app.ItemTileApproach(tile, range);
        public void HeroUseItem(string item, string target) => app.HeroUseItem(item, target);
        public void HeroUseItemOnTile(string item, CellCoord tile) => app.HeroUseItemOnTile(item, tile);

        // ARC-DEV-176: the door goals' ports are the shown map's door host.
        public IAiDoorWorld? Doors => app._areaDoors;
        public bool WindowOn(CellCoord from, CellCoord next) => app._aiHost?.WindowBetween(from, next) == true;

        public void OpenDialog(string target) => app.RequestTalkDialog(target);

        // The use goal's last node (0x428A10): the use is asked for; the viewer applies it at the frame's next safe point.
        // ARC-WORLD-3987 (GT125): the 2 action points of the use node; a loot pays in its own act (ActOnInventoryTarget), a portal in its door goal.
        public bool ChargeUse(string target) => IsInventoryTarget(target) || app.ChargeHeroAction(TurnBasedRules.UseObjectCost, "use");
        public void UseObject(string target) { if (app.UseKeyOf(target) is { } key) { app._useOpenPending = key; app._useOpenInventory = IsInventoryTarget(target); } }

        // ARC-DEV-175: the pickup is asked for as the use is, and applied at the same safe point (ApplyUse reads the target's kind).
        public void PickUpObject(string target) { if (app.UseKeyOf(target) is { } key) { app._useOpenPending = key; app._useOpenInventory = IsInventoryTarget(target); } }
    }
}
