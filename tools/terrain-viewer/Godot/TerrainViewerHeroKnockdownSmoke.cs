using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-COMBAT-021 native observation (with --hero, on the installed exterior and in map mode): the windowed stub (ARC-DEV-4516). A fatigue packet leaves the hero unconscious; it falls, the fall's last
    // frame is drawn and uploaded and the status line names it; a press on the ground and the stick do nothing (the viewer's own gates); healed, it gets up (drawn), stands and takes a press again.
    // The game state (the recovery event, the stun, the knock-down goal, the dying animations, the monster body, an NPC's stun) is the opt-in QuestScenarioHeroKnockdownRealDataTests.
    private async Task RunAreaHeroKnockdownSmokeAsync(TerrainLoadResult? mapMode = null)
    {
        if (_areaSession is not { } session || session.QueryHero() is null || _worldActor.Session is not AreaGridSession)
        { GD.Print($"ARC-COMBAT-021 native-smoke knockdown NONE map={_readyMapName} (needs a hero)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-COMBAT-021 knockdown smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_KNOCKDOWN_SMOKE_FAILED");
        }
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime;
        _worldFocusSimulationForSelfTest = true;
        var before = session.QueryHeroLife()!.Record.State.FatigueDamage;
        try
        {
            _worldFocused = true; SelectSimulatedPadForSelfTest();
            var map = mapMode is { Area: { } area, AreaStepSnapshot: { } mapSteps }
                ? new AreaMapRuntime(area.Snapshot, mapSteps, area.Plan.Chart) : _areaTransitions!.Current;
            var start = AreaSmokeStandable(map, map.Chart.Spawn, 2);
            var far = RunGoal(map, start);
            Require(far is not null, "a cell the PC can walk to at least 8 cells from its start");
            AreaSmokePlace(map, start);
            _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
            PublishWorldSelection();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            SyncHeroBody();
            var profile = _worldActor.Profile;
            Require(profile.FallDown is not null && profile.GetUp is not null, "the hero's body has its fall-down and get-up ARTs: " + _heroBodyStatus);
            Vector2 Screen(CellCoord cell)
            {
                var center = AreaCellPicking.Center(cell);
                return _canvas!.GetGlobalTransformWithCanvas() * new Vector2((float)center.X, (float)center.Y);
            }
            _areaSmokeTime *= 20; _worldTestTime = SimulationTime.At(_areaSmokeTime, 20);
            void Frame(Vec2 stick = default)
            {
                _areaSmokeTime++;
                WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(stick) }, .05, true, SimulationTime.At(_areaSmokeTime, 20));
            }
            var grid = (AreaGridSession)_worldActor.Session!;

            // The fatigue packet: current fatigue to −3, as in the owner's report.
            var fatigue = session.QueryHeroLife()!.Status.Fatigue;
            Require(fatigue > 0 && !HeroLyingDown, $"the hero starts conscious and standing (fatigue {fatigue})");
            session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new LifeDamage { Fatigue = fatigue + 3 });
            Require(session.QueryHeroLife()!.Status is { IsUnconscious: true, IsDead: false }, "the packet left the hero unconscious");
            for (var i = 0; i < 100 && _heroKnockdown.Stage != AreaKnockdownStage.Down; i++) Frame();
            Frame();
            Require(_heroKnockdown.Stage == AreaKnockdownStage.Down && _worldActor.DownPose is { Action: ActorDiagnosticAction.FallDown } pose && pose.Frame == profile.FallDown!.FramesPerGroup - 1
                && _readyActor is { Action: ActorDiagnosticAction.FallDown } drawn && drawn.Frame == pose.Frame && _cache.TryGet(drawn.TextureKey, out _),
                $"the fall's last frame is drawn and uploaded: {_heroKnockdown.Stage} {_worldActor.DownPose} {_readyActor?.Action} {_readyActor?.Frame}");
            RefreshAreaStatus();
            Require(GetSelfTestSnapshot().Hud.Contains("hero: unconscious", StringComparison.Ordinal), "the status line names the unconscious hero");

            RequireNoWorldMapWordForDownedHero();

            // Lying, the hero takes no press and does not walk on the stick.
            var cell = grid.State.CommittedCell;
            var dropsBefore = _worldClickDrops;
            WorldRouteClick(Screen(far!.Value));
            Require(_worldRouteClick == "ignored (the hero is down)" && !HeroWalking, $"a ground press while down does nothing: {_worldRouteClick}");
            Require(_worldClickDrops == dropsBefore + 1 && _worldClickDropReason == _worldRouteClick, "ARC-INPUT-3133: the dropped press is counted with its reason");
            for (var i = 0; i < 20; i++) Frame(new Vec2(1, 0));
            Require(grid.State.CommittedCell == cell && grid.State.Phase == MovementPhase.Settled && _heroKnockdown.Stage == AreaKnockdownStage.Down, $"the stick did not move the lying hero: {cell} -> {grid.State.CommittedCell}");

            // Healed, it gets up (drawn), stands and takes a press again.
            session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Fatigue = fatigue + 3 });
            var rose = 0;
            for (var i = 0; i < 200 && _heroKnockdown.Lying; i++)
            {
                Frame();
                if (_readyActor?.Action == ActorDiagnosticAction.GetUp) rose++;
            }
            Frame();
            Require(_heroKnockdown.Stage == AreaKnockdownStage.Standing && rose > 1 && _worldActor.DownPose is null && _readyActor?.Action == ActorDiagnosticAction.Idle,
                $"the hero got up over {rose} drawn frames and stands: {_heroKnockdown.Stage} {_readyActor?.Action}");
            WorldRouteClick(Screen(far.Value));
            Require(HeroWalkGoal == far && _worldRouteClick != "ignored (the hero is down)", $"the standing hero takes a press again: {_worldRouteClick}");
            HeroRunsHost()?.Interrupt(Arcanum.Simulation.Goals.GoalInterruptRules.OrdinaryActions, "SMOKE_DONE"); StopWorldRoute("SMOKE_DONE");
            GD.Print($"ARC-COMBAT-021 native-smoke knockdown PASS map={_readyMapName ?? "crash-site"} rose={rose}");
        }
        finally
        {
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus;
            _areaSmokeTime = (_areaSmokeTime + 19) / 20;
            var damage = session.QueryHeroLife()!.Record.State.FatigueDamage;
            if (damage > before) session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Fatigue = damage - before });
            for (var i = 0; i < 3; i++) AreaSmokeFrame();
            _worldFocused = focused; RestoreWorldTestTime(testTime);
            PublishWorldSelection();
        }
    }
}
