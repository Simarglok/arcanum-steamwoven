using Arcanum.Data.Objects;
using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-SCRIPT-4321: the request port is the shared HeroAdapter (Arcanum.World); this file keeps the viewer's live reads of it (ViewerHeroLive).
// ARC-DEV-145 (MIG13 S10a): the hero's request boundary in the viewer. A ground click is a WalkRequest, the right button's release a
// StopRequest (RR5: the level-3 interrupt and the turn toward the pointer), and both are applied by the world runtime's
// HeroRequestHost through this port over the viewer's own hosts (route, approach intents, attack, body). ARC-DEV-146 (S10b): the walk, the
// interrupt and the turn are runs of the goal table behind the same port (AreaHeroRunsHost); the route and the grid actor still take the steps.
public partial class TerrainViewerApp : IObjectPressPort
{
    private HeroRequestHost? _heroRequestHost;
    private HeroAdapter? _heroAdapter;
    private ViewerHeroLive? _heroLive;

    /// <summary>ARC-SCRIPT-4321: the hero adapter the viewer shares with the scenario kit (the feet, the starts of the hero's goals, the turn) over the viewer's live reads.</summary>
    internal HeroAdapter HeroAdapter => _heroAdapter ??= new(_heroLive ??= new ViewerHeroLive(this));

    private protected HeroRequestHost HeroRequests => _heroRequestHost ??= new(HeroAdapter);

    /// <summary>The hero's goal 53 (the turn toward a tile) is a run of the table or waits for the hero to stand.</summary>
    internal bool HeroTurning => HeroAdapter.Turning; // through the shown session's host: a replaced session's is given up first

    /// <summary>A turn asked for while the hero finishes a step begins when it stands (see <see cref="HeroAdapter.ProcessTurn"/>).</summary>
    private void ProcessHeroTurn() => HeroAdapter.ProcessTurn();

    // What the press on an object by its key asks; the answers of its branches stand beside what each branch does (attack, talk, use, door, inventory).
    // What the pointer could name: the index keeps the row of a placed or created object after it is gone, and an awake creature hidden at run time is refused as the pick refuses it.
    bool IObjectPressPort.Stands(AreaObjectKey key) =>
        HoverIndex() is { } index && index.Contains(key) && !AreaHoverIndex.ClickThrough(index.Row(key)) && _canvas?.AreaHidden?.Contains(key) != true && _areaCompanions?.Absent.Contains(key) != true
            && (key.SourceSha256 is not ("placed" or CreatedObjectRows.Source) || _groundOnly.ContainsKey(key))
            && (index.Row(key).Type != AreaHoverIndex.NpcType || AreaPointerPick.Settle(key, _areaSession, ShownCastMapNow(), null, AreaPointerPick.PressMask, _ => false) is not null);
    void IObjectPressPort.ReadyWeapon() => ToggleCombatMode();
    bool IObjectPressPort.ActsFromHere(HeroClickGoal goal, string target) => HeroAdapter.ActsFromHere(goal, target);
    bool IObjectPressPort.StrikesFromHere(AreaObjectRecord target) => _worldActor.Session is AreaGridSession grid && _areaSession is { } session && AreaHeroAttackSteps.Refusal(session) is null
        && session.QueryHeroAttack() is { } weapon && InAttackReach(target, Arcanum.World.HeroAdapter.WorldTile(grid, grid.State.CommittedCell), weapon);
    bool IObjectPressPort.HeroActing => _areaSession is { } session && HeroActing(session);
    (bool BodyOfAir, bool Polymorphed) IObjectPressPort.HeroForm => HeroClickSpells();
    bool IObjectPressPort.CombatMap => AttackMapActive;
    bool IObjectPressPort.HeroInCombatMode => HeroInCombatMode;
    bool IObjectPressPort.EntersCombatMode(AreaObjectKey key, ObjectPressKeys keys) => AttackerPressed(key, keys) is not null;
    bool IObjectPressPort.ThrowsByDefault => HeroTakesDefaultThrow();
    HeroClickFacts IObjectPressPort.ClickFacts(string target, bool alt, bool shift) => HeroRequests.ClickFactsOf(target, alt, shift);
    bool IObjectPressPort.WorldHoldsPress() => WorldPressHeld(false);
    /// <summary>A thing on the cursor, a cast or an open choice of a target takes the next press.</summary>
    private bool TargetChoiceOpen => _gameCursorItem is not null || _spellTargeting is not null || _spellGoal is not null || _pendingOrder is not null || ItemTargetOpen || PickPocketArmed || DisarmArmed;
    bool IObjectPressPort.ChoiceHoldsPress()
    {
        if (!TargetChoiceOpen) return false;
        DropWorldClick("ignored (a choice of a target or a cast is open)"); RefreshReadyStatus();
        return true;
    }
    void IObjectPressPort.NewOrder() => HeroAdapter.Ordered(repeat: false);
    void IObjectPressPort.EndDoorWalk() => CancelPortalApproach("another click replaced it", keepArmed: true);
    bool IObjectPressPort.AnotherHasTheTurn => HeroCombat.AnotherHasTheTurn;
    void IObjectPressPort.WaitForTurn() => HeroTurnAwaited(false);
    void IObjectPressPort.EndAttack() => CancelAreaAttack("another click replaced it");
    void IObjectPressPort.SetApproachGait() => SetObjectApproachGait();

    /// <summary>
    /// ARC-SCRIPT-4321: what the shared hero adapter reads of the viewer: the shown session, the route and the grid actor, the settings, the hero's state and the cancels of the viewer's own approaches. The
    /// classes of object (doors, attack, use keys, inventory targets, speakers) are the viewer's and stay here.
    /// </summary>
    private sealed class ViewerHeroLive(TerrainViewerApp app) : IHeroLive
    {
        private ViewerHeroPorts? _ports;

        public GameSessionOwner? Session => app._areaSession;
        public AreaHeroRunsHost? Runs => app.HeroRunsHost();
        public AreaGridSession? Grid => app._worldActor.Session as AreaGridSession;
        public int ActorFacing => app._worldActor.State.Facing;
        public int StepFacing(int rotation) => app._worldActor.StepFacing(rotation);
        public bool FastTurnBased => app._gameSettings.FastTurnBased;
        // ARC-COMBAT-5524: the fast walk. A step taken at once is published as an advance's step is; the hold of a jump or a push on the view ends, as with any step.
        public bool StepAtOnce(CellCoord cell)
        {
            if (app._worldActor.Session is not { } session || app._worldActor.StepAtOnce(cell) is not { } stepped) return false;
            app._camera?.ReleaseWorld();
            app.PublishWorldAdvance(session, stepped);
            app.PublishWorldSelection();
            return true;
        }
        public bool EnteredTileWaits => app._mapEntered.Acts(app._mapTransfers);
        public bool NoticesTrap(CellCoord cell) => app._worldActor.Session is AreaGridSession grid && app.HeroTrapWalkCheck(grid, cell) is not null;
        public bool TrapHoldsBack(CellCoord next, Func<string, bool> noticed) => app.AreaTrapsNow()?.HoldsHeroBack(next, noticed) == true;
        public void NextTurnDecides() => app.HeroCombat.StepNextTurn();
        public void EndHeroTurn() => app.HeroCombat.EndTurnOfRefusedOrder();
        public IAreaHeroPush Push => new Arcanum.Presentation.AreaHeroPush(new ViewerHeroPush(app));
        public GaitTiming? GaitTiming => app._worldActor.AreaGaitTiming;
        public void SetTurnedFacing(int octant, NeighborDirection from) { app._worldActor.TurnedFacing = (octant, from); app.PublishWorldSelection(); }
        public SimulationTime Now => app.WorldTime;
        public MovementGait StepGait => app.StepGait();
        public void NoteGait(bool run, bool held) => app.SetWorldGait(run ? MovementGait.Run : MovementGait.Walk, held ? "stick" : "ground click");
        public bool Repace(MovementGait gait) => app._worldActor.Repace(gait, Now);
        public void NoteWalkGait(bool running)
        {
            if ((app._worldGait == MovementGait.Run) != running) app.SetWorldGait(running ? MovementGait.Run : MovementGait.Walk, "the walk's run flag");
        }

        public RouteFollower? RouteOf(AreaGridSession grid) => app.WorldRoute(grid);
        public RouteFollower? FollowedRoute => app._worldRoute is { } route && ReferenceEquals(app._worldRouteSession, app._worldActor.Session) ? route : null;
        public bool RouteFollowing => app._worldRoute is { Status: Arcanum.Simulation.Navigation.RouteFollowStatus.Following };
        public AreaRouteSource RouteSource(AreaGridSession grid) => app.RouteSourceFor(grid);
        public void StopRoute(string reason) => app.StopWorldRoute(reason);
        public void StopRouteOnly(string reason) => app.StopWorldRouteOnly(reason);
        public (AreaStepCell Goal, AreaStepCell Toward)? FarGoal { get => app._mapFarGoal; set => app._mapFarGoal = value; }

        public bool Acting => app._areaSession is { } session && app.HeroActing(session);
        public bool OnlyHeld => app._areaSession is { } session && app.HeroOnlyHeld(session);
        public bool Lying => app.HeroLyingDown;
        public bool AreaMode => app.CombatModeActive;
        public bool Entangled => app.HeroHolds().Entangled;
        public bool StepsHeld => app.HeroStepsHeld();
        public bool StickHeld { get => app._stickHeld; set => app._stickHeld = value; }
        public bool Attacking => app._attack is not null;
        public bool SpellGoal => app._spellGoal is not null;
        public bool StepUnpaid { get => app.HeroCombat.StepUnpaid; set => app.HeroCombat.StepUnpaid = value; }
        public bool ChargeReplanStep(CellCoord at, bool running) => app.HeroCombat.ChargeReplanStep(at, running);
        public void StartRunSegment(int count) => app.HeroCombat.StartRunSegment(count);
        public int RunSteps => app.HeroCombat.RunSteps;
        public HeroInputOptions Options() => new(app._alwaysRunOption, app._numLockRun, app._gameSettings.AutoAttack);
        public void Log(string line) => GD.Print(line);

        public void CancelApproaches(string why) { app.CancelAreaUseApproach(why); app.CancelTalkApproach(why); app.CancelInventoryApproach(why); }

        public void CancelOrdinary(string why)
        {
            app.CancelTalkApproach(why); app.CancelAreaUseApproach(why); app.CancelInventoryApproach(why); app.CancelPortalApproach(why, keepArmed: true);
            app._mapFarGoal = null;
            app.CancelAreaAttack(why);
        }

        public bool IdleRestart() => app._aiHost?.RestartHeroIdle() ?? false;

        public int? ThrowStarts(string item) => app._heroThrow.ThrowStarts(item);

        public string PickPocketTarget(string victim) => app.PickPocketTargetOf(victim);

        public IHeroPorts Ports => _ports ??= new ViewerHeroPorts(app);

        // ARC-DEV-169: the click decision's facts for a press on a dialog NPC (the viewer's other object clicks are not requests yet).
        public HeroClickFacts ClickFacts(string target, bool alt, bool shift)
        {
            // ARC-COMBAT-1943: the hero's Body of Air and polymorph spell flags go with every click's facts.
            var (air, polymorphed) = app.HeroClickSpells();
            return ClickFactsOf(target, alt, shift) with { HeroBodyOfAir = air, HeroPolymorphed = polymorphed };
        }

        private HeroClickFacts ClickFactsOf(string target, bool alt, bool shift)
        {
            var session = app._areaSession;
            // ARC-DEV-176: a door or window is a portal for the click rules (a use out of combat mode and in it).
            if (app._areaDoors?.PortalOf(target) is not null)
                return new(session is not null && app.HeroActing(session), false, false, false, app.HeroInCombatMode, HeroClickTarget.Portal, Alt: alt, Shift: shift);
            // ARC-DEV-181: the attack the viewer decided on (a creature, or with Alt an object) is an attack for the click rules, in combat mode.
            if (target.StartsWith("atk:", StringComparison.Ordinal))
                return AreaHeroClickFacts.Attack(session is not null && app.HeroActing(session), app._attack, alt, shift);
            // A trigger object (an exit, a scripted object) is scenery for the click rules; anything else is a speaker.
            if (app.UseKeyOf(target) is { } key)
            {
                // ARC-DEV-175: a thing to pick up or loot is an item, a container (a chest, a junk pile) or a dead creature for the click rules.
                var inventory = IsInventoryTarget(target) && app.InventoryActive ? app.AreaInventoryTargetOf(key) : null;
                return AreaHeroClickFacts.Inventory(session is not null && app.HeroActing(session), app.HeroInCombatMode, inventory, app.SpokenWithDead, alt, shift);
            }
            var speaker = app.SpeakerOfTarget(target);
            var present = speaker is not null && app.SpeakerPresent(speaker);
            // (Stoned or stunned heroes are not active, which refuses the click first; the dead without the spoken-with-dead spell flag and the player characters are no speakers.)
            return AreaHeroClickFacts.Speaker(session is not null && app.HeroActing(session), app.HeroInCombatMode, present, speaker is not null && app.SpeakerDead(speaker), alt, shift);
        }

        // ARC-INPUT-1946 (0x4445A0): the Alt click out of combat mode moves a loose item or a dead NPC's body within one tile onto the hero's tile (no goal, no action points).
        public HeroImmediateResult ImmediateAction(string target)
        {
            if (app._areaSession is not { } session || !IsInventoryTarget(target) || !app.InventoryActive || app.UseKeyOf(target) is not { } key
                || app.AreaInventoryTargetOf(key) is not { } found || app.ActorCell() is not { } hero) return HeroImmediateResult.None;
            var heroCell = new CellCoord((int)hero.X, (int)hero.Y);
            var result = found.Kind switch
            {
                AreaInventoryTargetKind.GroundItem => AreaHeroPull.PullItem(session, found.Entity, heroCell),
                AreaInventoryTargetKind.DeadNpc => AreaHeroPull.PullBody(app._aiHost, found.Entity, heroCell),
                _ => HeroImmediateResult.None,
            };
            // ARC-INPUT-2563 (0x4445A0, the hero passes the clicker check 0x40D9F0): the far case prints line 3000.
            if (result == HeroImmediateResult.TooFar) app.ShowFarPullMessage();
            return result;
        }
    }
}
