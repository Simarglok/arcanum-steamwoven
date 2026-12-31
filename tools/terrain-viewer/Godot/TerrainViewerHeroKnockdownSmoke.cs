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
    /// <summary>A round of the hero and one other, who is no object of the map: the hero can be alone in a window (a town sector).</summary>
    private sealed class HeroAndOne(CellCoord hero) : ISessionCombatWorld
    {
        public IReadOnlyList<SessionCombatCandidate> ScanCombatants(SessionMapId map) => [new(SessionCombatant.Hero, hero), new(SessionCombatant.Critter("smoke:another"), new(hero.X + 2, hero.Y))];
        public SessionCombatantFacts? CombatantFacts(SessionMapId map, string entity) => new() { Speed = 7, Life = new LifeFacts() };
    }

    // ARC-COMBAT-021 native observation (with --hero, on the installed exterior and in map mode): the windowed stub (ARC-DEV-4516). A fatigue packet leaves the hero unconscious; it falls, the fall's last
    // frame is drawn and uploaded and the status line names it; a press on the ground and the stick do nothing (the viewer's own gates); healed, it gets up (drawn), stands and takes a press again; knocked out once more and killed in the fall, it is drawn lying at the next step.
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

            async Task Shot(string name)
            {
                if (System.Environment.GetEnvironmentVariable("ARC_AREA_HERO_FALL_KILL_CAPTURE") is not { Length: > 0 } prefix || DisplayServer.GetName() == "headless") return;
                var hud = _hud?.Visible ?? false;
                if (_hud is not null) _hud.Visible = false;
                for (var i = 0; i < 2; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var image = GetViewport().GetTexture().GetImage();
                if (_hud is not null) _hud.Visible = hud;
                GD.Print($"ARC-COMBAT-6322 smoke capture {name} hero={Screen(grid.State.CommittedCell)}");
                Require(image.SavePng($"{prefix}-{name}.png") == Error.Ok, "the view was saved: " + name);
            }

            // Ledger R5781-1: a hero killed at a middle frame of its fall is drawn on the fall's last frame at the next step. ARC_AREA_HERO_FALL_KILL_CAPTURE=PREFIX saves the view at the kill, one step after it and after the raise (a windowed run).
            async Task KillInTheFall()
            {
                for (var i = 0; i < 100 && grid.State.Phase != MovementPhase.Settled; i++) Frame();
                session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new LifeDamage { Fatigue = session.QueryHeroLife()!.Status.Fatigue + 3 });
                var last = profile.FallDown!.FramesPerGroup - 1;
                for (var i = 0; i < 100 && _readyActor is not { Action: ActorDiagnosticAction.FallDown, Frame: >= 3 }; i++) Frame();
                Require(_heroKnockdown.Stage == AreaKnockdownStage.Falling && _readyActor!.Frame < last - 1, $"the fall is under way: {_heroKnockdown.Stage} {_readyActor?.Frame} of {last}");
                await Shot("kill");
                var killed = session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new LifeDamage { HitPoints = 5000, Location = HitLocation.Head });
                Require(killed.Outcome is { } blow && blow.Events.HasFlag(LifeEvents.Died), "the blow kills the falling hero: " + killed.Failure);
                Frame();
                await Shot("after");
                Require(_heroKnockdown.FellDown && _readyActor is { Action: ActorDiagnosticAction.FallDown } lies && lies.Frame == last, $"the killed hero lies on the fall's last frame: {_heroKnockdown.Stage} {_readyActor?.Action} {_readyActor?.Frame} of {last}");
                HeroRunsHost()?.Interrupt(Arcanum.Simulation.Goals.GoalInterruptRules.MaxLevel, "SMOKE_DONE");
                session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
                // Ledger R6321-1: the raise shows the standing art at once; the view a few steps later is where a get-up would be under way.
                Frame();
                var (raisedStage, raisedAction) = (_heroKnockdown.Stage, _readyActor?.Action);
                for (var i = 0; i < 4; i++) Frame();
                await Shot("raised");
                Require(raisedStage == AreaKnockdownStage.Standing && raisedAction == ActorDiagnosticAction.Idle && !_heroKnockdown.Lying
                    && session.QueryHeroLife()!.Status is { IsDead: false, IsUnconscious: false }, $"the raised hero stands at the next step: {raisedStage} {raisedAction}");
            }

            // Ledger BP11: a hero raised in the middle of its death leaves its pool of blood, and none at a later faint.
            async Task RaiseInTheFall()
            {
                int Pools() => session.QueryBloodPools(new SessionMapId(CurrentAreaMap)).Count(p => p.Critter == SessionEventKinds.PlayerEntity);
                void Step() { Frame(); SyncAreaInventory(); }
                Step();
                await FreeVoicesAsync(4);
                var pools = Pools();
                var cries = _cuePlays.GetValueOrDefault("hero dying");
                Require(session.Kill(session.Version, SessionLifeTarget.Hero).Outcome is { } blow && blow.Events.HasFlag(LifeEvents.Died), "the standing hero is killed");
                for (var i = 0; i < 100 && _heroKnockdown is not { Stage: AreaKnockdownStage.Falling, Pose.Frame: > 1 }; i++) Step();
                Require(_heroKnockdown.Stage == AreaKnockdownStage.Falling && Pools() == pools, $"the dying hero falls and its pool waits: {_heroKnockdown.Stage} {Pools()} of {pools}");
                Require(_audio is null || _cuePlays.GetValueOrDefault("hero dying") == cries + 1, $"the dying hero is heard once: {_cuePlays.GetValueOrDefault("hero dying")} after {cries}, last {_cueNotice}");
                session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
                Step(); Step();
                Require(_heroKnockdown.Stage == AreaKnockdownStage.Standing && Pools() == pools + 1, $"the hero raised in its fall stands over its pool: {_heroKnockdown.Stage} {Pools()} of {pools + 1}");
                session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new LifeDamage { Fatigue = session.QueryHeroLife()!.Status.Fatigue + 3 });
                for (var i = 0; i < 100 && _heroKnockdown.Stage != AreaKnockdownStage.Down; i++) Step();
                Step();
                Require(_heroKnockdown.Stage == AreaKnockdownStage.Down && Pools() == pools + 1, $"a later faint leaves no pool: {_heroKnockdown.Stage} {Pools()} of {pools + 1}");
                session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
                for (var i = 0; i < 200 && _heroKnockdown.Lying; i++) Step();
                Require(!_heroKnockdown.Lying, $"the hero got up from the faint: {_heroKnockdown.Stage}");
                // The goal table does not step on these frames; the kit's scenario holds the end of the dying goal.
                HeroRunsHost()?.Interrupt(Arcanum.Simulation.Goals.GoalInterruptRules.MaxLevel, "SMOKE_DONE");
            }

            // Ledger R6875-1 to R6875-4: the real open of the hero's sheet in his fall and in his get-up, in both rule modes.
            async Task SheetInTheFall()
            {
                var mode = session.Rules;
                try
                {
                    foreach (var original in new[] { true, false })
                        foreach (var rising in new[] { false, true })
                        {
                            session.SelectRules(original ? RuleMode.Original : RuleMode.Steamwoven);
                            session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new LifeDamage { Fatigue = session.QueryHeroLife()!.Status.Fatigue + 3 });
                            var wanted = rising ? AreaKnockdownStage.GettingUp : AreaKnockdownStage.Falling;
                            for (var i = 0; i < 200 && !(_heroKnockdown.Stage == wanted && _heroKnockdown.Pose?.Frame > 1); i++)
                            {
                                if (rising && _heroKnockdown.Stage == AreaKnockdownStage.Down) session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
                                Frame();
                            }
                            Require(_heroKnockdown.Stage == wanted, $"the hero is at {wanted}: {_heroKnockdown.Stage}");
                            var name = $"original={original} rising={rising}";
                            OpenSheet();
                            Require(SheetOpen, "the sheet opens over a hero off his feet: " + name);
                            Require((_heroKnockdown.FallCut, _heroKnockdown.StandsUp) == (original && !rising, original && rising), $"what the sheet did, {name}: {_heroKnockdown.Stage} cut={_heroKnockdown.FallCut}");
                            if (original) Require(HeroRunsHost()?.DownRun is null, "no knock-down or get-up run is left: " + name);
                            EndSheet();
                            for (var i = 0; i < 4; i++) Frame();
                            await Shot($"sheet-{(original ? "original" : "steamwoven")}-{(rising ? "getup" : "fall")}");
                            session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
                            for (var i = 0; i < 200 && _heroKnockdown.Lying; i++) Frame();
                            Require(!_heroKnockdown.Lying, "the hero stands again: " + name);
                            HeroRunsHost()?.Interrupt(Arcanum.Simulation.Goals.GoalInterruptRules.MaxLevel, "SMOKE_DONE");
                            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                        }
                }
                finally { session.SelectRules(mode); }
                GD.Print("ARC-UI-6875 native-smoke sheet in the fall PASS");
            }

            // Ledger R6878-1 to R6878-3: a conscious hero felled on another's subturn stands 200 ms after his fall in Original, for nothing; in Steamwoven he lies until his own and pays. With no AI host a foe's
            // subturn ends in the round's next frame, so while it is held only the knock-down's own frame runs, and the fall is forced as the knock-down goal's step forces it (goal and round: QuestScenarioHeroKnockdownRealDataTests).
            async Task FelledOnAnothersSubturn()
            {
                void Held() { _areaSmokeTime++; _worldTestTime = SimulationTime.At(_areaSmokeTime, 20); ProcessHeroKnockdown(); }
                var mode = session.Rules;
                try
                {
                    foreach (var original in new[] { true, false })
                    {
                        session.SelectRules(original ? RuleMode.Original : RuleMode.Steamwoven);
                        var world = new HeroAndOne(HeroWorldCell()!.Value);
                        Require(session.StartCombatRound(session.Version, world).Disposition == GameSessionDisposition.Changed, "a round starts");
                        if (session.QueryCombatRound() is { Actor.IsHero: true } own) session.EndCombatTurn(session.Version, own.Actor, world);
                        Require(session.QueryCombatRound() is { Actor.IsHero: false }, "another has the turn");
                        HeroForcedDown(true);
                        for (var i = 0; i < 100 && _heroKnockdown.Stage != AreaKnockdownStage.Down; i++) Held();
                        HeroForcedDown(false);
                        Require(_heroKnockdown.Stage == AreaKnockdownStage.Down, $"the fall ends: {_heroKnockdown.Stage}");
                        var drawn = 0;
                        for (var i = 0; i < 20; i++) { Held(); if (_heroKnockdown.Stage == AreaKnockdownStage.GettingUp) drawn++; }
                        Require(session.QueryCombatRound() is { Actor.IsHero: false } && drawn == 0, "still another's subturn, and no get-up plays");
                        Require(_heroKnockdown.Lying == !original && (_worldActor.DownPose is null) == original, $"original={original}: {_heroKnockdown.Stage} {_worldActor.DownPose}");
                        await Shot($"others-subturn-{(original ? "original" : "steamwoven")}");
                        for (var i = 0; i < 64 && session.QueryCombatRound() is { Actor.IsHero: false } other; i++) session.EndCombatTurn(session.Version, other.Actor, world);
                        var points = session.QueryCombatRound()?.ActionPoints ?? 0;
                        Require(points >= TurnBasedRules.GetUpCost, $"the hero's own subturn came: {points}");
                        for (var i = 0; i < 200 && _heroKnockdown.Lying; i++) { Frame(); if (_heroKnockdown.Stage == AreaKnockdownStage.GettingUp) drawn++; }
                        Require(!_heroKnockdown.Lying && (drawn > 1) == !original, $"original={original}: he got up over {drawn} frames");
                        Require(session.QueryCombatRound() is { Actor.IsHero: true } after && after.ActionPoints == points - (original ? 0 : TurnBasedRules.GetUpCost), $"original={original}: {points} -> {session.QueryCombatRound()?.ActionPoints}");
                        session.EndCombatRound(session.Version);
                        HeroRunsHost()?.Interrupt(Arcanum.Simulation.Goals.GoalInterruptRules.MaxLevel, "SMOKE_DONE");
                        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    }
                }
                finally { if (session.QueryCombatRound() is not null) session.EndCombatRound(session.Version); session.SelectRules(mode); }
                GD.Print("knockdown native-smoke felled on another's subturn PASS");
            }

            // Ledger R6880-1: outside a round a hero paralysed in his fall stands 200 ms after it in Original; in Steamwoven he lies until he can act. The fall is forced as above.
            async Task ParalysedInTheFall()
            {
                void Paralyse(bool on) => session.WriteObjectFlag(session.Version, SessionSpellCaster.Hero, SessionObjectFlagField.Critter, SessionSpellCaster.ParalysedCritterFlag, on);
                var mode = session.Rules;
                try
                {
                    foreach (var original in new[] { true, false })
                    {
                        session.SelectRules(original ? RuleMode.Original : RuleMode.Steamwoven);
                        HeroForcedDown(true);
                        Frame();
                        Paralyse(true);
                        for (var i = 0; i < 100 && _heroKnockdown.Stage != AreaKnockdownStage.Down; i++) Frame();
                        HeroForcedDown(false);
                        Require(_heroKnockdown.Stage == AreaKnockdownStage.Down && session.QueryCombatRound() is null, $"the fall ends outside a round: {_heroKnockdown.Stage}");
                        var drawn = 0;
                        for (var i = 0; i < 20; i++) { Frame(); if (_heroKnockdown.Stage == AreaKnockdownStage.GettingUp) drawn++; }
                        await Shot($"paralysed-{(original ? "original" : "steamwoven")}");
                        Require(drawn == 0 && _heroKnockdown.Lying == !original && (_worldActor.DownPose is null) == original, $"paralysed, original={original}: {_heroKnockdown.Stage} {_worldActor.DownPose}");
                        Paralyse(false);
                        for (var i = 0; i < 200 && _heroKnockdown.Lying; i++) Frame();
                        Require(!_heroKnockdown.Lying, "the hero who can act stands");
                    }
                }
                finally { Paralyse(false); session.SelectRules(mode); }
                GD.Print("knockdown native-smoke paralysed in the fall PASS");
            }

            // The fatigue packet: current fatigue to −3, as in the owner's report.
            var fatigue = session.QueryHeroLife()!.Status.Fatigue;
            Require(fatigue > 0 && !HeroLyingDown, $"the hero starts conscious and standing (fatigue {fatigue})");
            var heldAtFall = HoldForPutBackSounds(session) ?? throw new InvalidOperationException("ARC-UI-6502: the hero holds nothing that can be lifted");
            ProcessGameCursorItem();
            Require(_gameCursorItem?.Item == heldAtFall, "a standing hero keeps the held item");
            session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new LifeDamage { Fatigue = fatigue + 3 });
            Require(session.QueryHeroLife()!.Status is { IsUnconscious: true, IsDead: false }, "the packet left the hero unconscious");
            ProcessGameCursorItem();
            Require(_gameCursorItem is null, "the held item goes back in the frame of the fall");
            RequireHeardItemSounds("the hero's fall with an item on the game cursor", $"drop {heldAtFall}");
            GD.Print($"ARC-UI-6502 put back at the hero's fall: {heldAtFall}");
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
            var heldDown = HoldForPutBackSounds(session);
            WorldRouteClick(Screen(far!.Value));
            Require(_worldRouteClick == "ignored (the hero is down)" && !HeroWalking, $"a ground press while down does nothing: {_worldRouteClick}");
            Require(_worldClickDrops == dropsBefore + 1 && _worldClickDropReason == _worldRouteClick, "ARC-INPUT-3133: the dropped press is counted with its reason");
            Require(_gameCursorItem is null, "the press of a lying hero puts the held item back");
            if (heldDown is not null) RequireHeardItemSounds("a press of a lying hero", $"drop {heldDown}");
            GD.Print($"ARC-UI-6493 put back by a lying hero's press: {heldDown ?? "not driven (nothing to lift)"}");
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
            // First: the game clock stands still here, so a second death of the hero has the time of the first and counts as seen.
            await SheetInTheFall();
            await FelledOnAnothersSubturn();
            await ParalysedInTheFall();
            await RaiseInTheFall();
            await KillInTheFall();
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
