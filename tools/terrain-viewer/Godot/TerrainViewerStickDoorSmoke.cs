using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Locks;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// The native stages "stick-door" (the town) and "stick-door-inside" (an interior), only when named, with a hero: the stick of a simulated pad leads the hero through a shut door that is not locked, walking, running and prowling,
    /// straight and aslant from the tile before it. A push along the wall and a tap open nothing, a locked door tells it once and stays shut, a round takes 2 points for the door. The walk of a click opens it by the same goal.
    /// </summary>
    private void RunStickDoorSmoke(string stage)
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("stick-door smoke FAIL: " + why);
            throw new InvalidOperationException("STICK_DOOR_SMOKE_FAILED");
        }
        if (_areaPortals is not { } portals || _areaSession is not { } session || session.QueryHero() is null || _areaDoors is not { } doors || _readyArea is not { } area || _worldActor.Session is not AreaGridSession grid)
        { GD.Print($"native-smoke {stage} NONE map={_readyMapName} (needs --hero and a map with doors)"); return; }

        var map = new AreaMapRuntime(area.Snapshot, grid.Snapshot, grid.Chart);
        CellCoord Cell() => ((AreaGridSession)_worldActor.Session!).State.CommittedCell;
        static CellCoord Next(CellCoord at, NeighborDirection way, int steps = 1) { for (; steps > 0; steps--) at = RoutePlanner.Neighbor(at, way); return at; }
        bool Free(CellCoord at, NeighborDirection way) => map.Chart.Contains(Next(at, way)) && RouteSourceFor(grid).Assess(at, way) == RouteStepVerdict.Open;
        // A door the hero can walk two tiles up to and one beyond, with a wall beside it that shuts a slanting step.
        (AreaPortal Door, CellCoord Before, NeighborDirection Way, NeighborDirection Aslant)? found = null;
        foreach (var portal in portals.All.Where(p => p.Art.Door && p.OpenFrame != 0 && !p.UnlockScript && !IsTeleportingDoor(p) && portals.Frame(session, p) == 0 && doors.GoalOf(p) is null
            && portals.Decide(session, p) == AreaPortalUse.Opened)
            // One without a lock first: the last part locks it, and a lock that keeps hours would not hold.
            .OrderBy(p => p.Baseline.Flags != 0).ThenBy(p => p.Entity, StringComparer.Ordinal))
        {
            foreach (var way in new[] { NeighborDirection.XMinus, NeighborDirection.YPlus, NeighborDirection.XPlus, NeighborDirection.YMinus })
                foreach (var before in new[] { map.Chart.ToChart(portal.Cell), Next(map.Chart.ToChart(portal.Cell), (NeighborDirection)(((int)way + 4) % 8)) })
                {
                    var back = (NeighborDirection)(((int)way + 4) % 8);
                    if (found is not null || !map.Chart.Contains(before) || !Free(before, way) || !grid.Assess(before, Next(before, way), way).Portals.Contains(portal.Key)
                        || !Free(Next(before, way), way) || !map.Chart.Contains(Next(before, back, 2)) || !Free(Next(before, back), way) || !Free(Next(before, back, 2), way)) continue;
                    foreach (var turn in new[] { 1, 7 })
                    {
                        var aslant = (NeighborDirection)(((int)way + turn) % 8);
                        if (found is null && map.Chart.Contains(Next(before, aslant)) && grid.Assess(before, Next(before, aslant), aslant).WallBlocker is not null) found = (portal, before, way, aslant);
                    }
                }
            if (found is not null) break;
        }
        if (found is not var (door, stand, toward, slanting)) { GD.Print($"native-smoke {stage} NONE map={_readyMapName} doors={portals.All.Count(p => p.Art.Door)} openable={portals.All.Count(p => p.Art.Door && !p.UnlockScript && portals.Decide(session, p) == AreaPortalUse.Opened)} (no free way through a shut door)"); return; }

        Vec2 Stick(NeighborDirection way) => (from x in new[] { -1, 0, 1 } from y in new[] { -1, 0, 1 } where (x, y) != (0, 0) select new Vec2(x, y).Normalized())
            .First(v => DiagnosticGridActor.Resolve(v, _worldSettings.InvertActorX, _worldSettings.InvertActorY) == way);
        var (settings, focused, simulated, testTime, numLock) = (_gameSettings, _worldFocused, _worldFocusSimulationForSelfTest, _worldTestTime, _numLockRun);
        var tenths = 0L;
        void Frame(Vec2 stick)
        {
            TickAreaClock(_portalSmokeHostMs += 100);
            WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(stick) }, .1, true, SimulationTime.At(++tenths, 10));
        }
        void Place(CellCoord at)
        {
            // He leaves the doorway first: a door stays open while somebody stands on its tile.
            AreaSmokePlace(map, Next(stand, (NeighborDirection)(((int)toward + 4) % 8), 2));
            tenths = _areaSmokeTime * 10;
            for (var i = 0; i < 200 && (portals.Frame(session, door) != 0 || doors.GoalOf(door) is not null); i++) Frame(default);
            Require(portals.Frame(session, door) == 0 && doors.GoalOf(door) is null, $"the door is shut again: frame {portals.Frame(session, door)} goal {doors.GoalOf(door)}");
            AreaSmokePlace(map, at);
            tenths = _areaSmokeTime * 10;
            Frame(default); Frame(default);
            _portalNotice = "";
        }
        bool Beyond() => toward switch
        {
            NeighborDirection.XMinus => Cell().X < stand.X, NeighborDirection.XPlus => Cell().X > stand.X, NeighborDirection.YPlus => Cell().Y > stand.Y, _ => Cell().Y < stand.Y,
        };
        bool Shut() => portals.Frame(session, door) == 0 && doors.GoalOf(door) is null;
        var done = new List<string>();
        void Goes(string what, CellCoord from, NeighborDirection way, double push)
        {
            Place(from);
            var frames = 0;
            for (; frames < 80 && !Beyond(); frames++) Frame(Stick(way) * push);
            Require(Beyond(), $"{what}: the hero went through {door.Entity} at {door.Cell}: he stands at {Cell()}, door frame {portals.Frame(session, door)}, '{_portalNotice}', {HeroUseState(session)}");
            Require(_portalNotice.EndsWith(": Opened", StringComparison.Ordinal), $"{what}: his own door goal opened it: '{_portalNotice}'");
            Frame(default);
            done.Add($"{what} {frames}");
        }

        _worldFocusSimulationForSelfTest = true; _worldFocused = true; _numLockRun = false;
        PortalSmokeClockStart();
        try
        {
            _gameSettings = settings with { Control = ControlChoice.Gamepad, PadPreferences = PadPreferences.Default }; ResetControllersForSelfTest(); ConfigureControllers();
            SelectSimulatedPadForSelfTest(); Controllers.Observe(DeviceSignal.PadButton(1, SimulatedPadId)); Controllers.Update(2);
            var back = (NeighborDirection)(((int)toward + 4) % 8);
            var far = Next(stand, back, 2);
            Goes("walk", far, toward, .6);
            Goes("run", far, toward, 1);
            var conceals = !session.IsConcealed(SessionCombatant.Hero);
            if (conceals) PaletteProwlToggle();
            Require(session.IsConcealed(SessionCombatant.Hero), "the hero prowls: " + _prowlNotice);
            Goes("prowl", far, toward, .6);
            // A hidden hero without training has no straight line under Original, but the stick is not the original's.
            var ruled = session.Rules.Navigation.HiddenWalkerHasNoStraightLine ? RuleMode.Original : RuleMode.Steamwoven;
            session.SelectRules(RuleMode.Original);
            try { Goes("prowl under Original", far, toward, .6); }
            finally { session.SelectRules(ruled); }
            if (conceals && session.IsConcealed(SessionCombatant.Hero)) PaletteProwlToggle();
            Goes("aslant", stand, slanting, .6);
            // The held walk slides along the wall beside the door: it must end at the door and go through, not past it.
            var side = (NeighborDirection)(((int)slanting * 2 - (int)toward + 8) % 8);
            var aside = Next(stand, (NeighborDirection)(((int)side + 4) % 8));
            var slides = map.Chart.Contains(aside) && Free(aside, side) && !Free(aside, slanting) && !Free(aside, toward);
            if (slides) Goes("along the wall", aside, slanting, .6); else done.Add("no wall to slide along");

            // Taps at the door, and a push along its wall.
            Place(stand);
            for (var i = 0; i < 4; i++) { Frame(Stick(toward) * .6); Frame(Stick(toward) * .6); Frame(default); Frame(default); }
            Require(Shut() && Cell() == stand, $"taps opened nothing: {Cell()}, '{_portalNotice}'");
            foreach (var along in new[] { ((int)toward + 2) % 8, ((int)toward + 6) % 8 })
            {
                Place(stand);
                for (var i = 0; i < 15; i++) Frame(Stick((NeighborDirection)along) * .6);
                Frame(default);
                Require(Shut() && _portalNotice.Length == 0, $"a walk along the wall opened nothing: '{_portalNotice}'");
            }

            // Locked: told once, however long he pushes, and he stays before it.
            Place(far);
            var locked = session.QueryOpenable(portals.Openable(door), door.Baseline).Locked;
            Require(session.SetOpenableLocked(session.Version, portals.Openable(door), door.Baseline, true).Disposition == GameSessionDisposition.Changed && portals.Decide(session, door) == AreaPortalUse.Locked, $"the door is locked: flags {door.Baseline.Flags:x}, {portals.Decide(session, door)}");
            var (told, last, left) = (0, "", false);
            for (var i = 0; i < 60 && !Beyond(); i++) { Frame(Stick(toward) * .6); if (_portalNotice.Length > 0) { told++; last = _portalNotice; left |= last.EndsWith(": Opened", StringComparison.Ordinal); _portalNotice = ""; } }
            var lockedCell = Cell();
            Frame(default);
            session.SetOpenableLocked(session.Version, portals.Openable(door), door.Baseline, locked);
            // From the inside the original lets him out of a locked house.
            Require(told == 1 && (left ? Beyond() : last.EndsWith(": Locked", StringComparison.Ordinal) && Shut() && lockedCell == stand), $"the locked door told it once and stayed shut, or let him out: told {told}, he stands at {lockedCell}, '{last}'");
            done.Add(left ? "locked: he leaves the house" : "locked");

            // A round: the door takes the 2 points of a use, once. The pad's own turn moves a marker, so the stick walks him there only with the original's windows.
            Place(stand);
            _gameSettings = settings with { Control = ControlChoice.Original }; ResetControllersForSelfTest(); ConfigureControllers(); SelectSimulatedPadForSelfTest();
            var turns = _turnBasedSetting; _turnBasedSetting = true;
            try
            {
                if (!HeroInCombatMode) ToggleCombatMode();
                bool Heros() => session.QueryCombatRound() is { Actor.IsHero: true } && _worldGate.IsOpen;
                for (var i = 0; i < 60 && !Heros(); i++) Frame(default);
                Require(Heros(), $"a round with the hero's turn: {session.QueryCombatRound()?.Actor}, {_combatModeNotice}");
                var points = session.QueryCombatRound()!.ActionPoints;
                for (var i = 0; i < 40 && Shut(); i++) Frame(Stick(toward) * .6);
                Require(!Shut() && _portalNotice.EndsWith(": Opened", StringComparison.Ordinal), $"the door opened in the round: '{_portalNotice}', {HeroUseState(session)}");
                Require(session.QueryCombatRound() is { Actor.IsHero: true } now && points - now.ActionPoints == 2, $"it took 2 of {points} points: {session.QueryCombatRound()?.ActionPoints} left");
                done.Add("round");
            }
            finally { if (HeroInCombatMode) ToggleCombatMode(); session.EndCombatRound(session.Version); _turnBasedSetting = turns; }

            // The walk of a mouse click opens the door by the hero's own goal.
            Place(far);
            Require(HeroRequests.Apply(new WalkRequest(Next(stand, toward), Ctrl: false)).Outcome == HeroRequestOutcome.Done, "a click walks him through");
            for (var i = 0; i < 80 && !Beyond(); i++) Frame(default);
            Require(Beyond() && _portalNotice.EndsWith(": Opened", StringComparison.Ordinal), $"the walk of a click goes through by the hero's door goal: {Cell()}, '{_portalNotice}'");
            done.Add("click");
            Place(far);
            GD.Print((stage == "stick-door" ? "native-smoke stick-door PASS " : "native-smoke stick-door-inside PASS ") + System.Text.Json.JsonSerializer.Serialize(new { Map = _readyMapName, door.Entity, Way = toward.ToString(), Aslant = slanting.ToString(), Done = done }));
        }
        finally
        {
            PortalSmokeClockEnd();
            _gameSettings = settings; _numLockRun = numLock; ResetControllersForSelfTest(); ReleaseSimulatedPadForSelfTest();
            _areaSmokeTime = Math.Max(_areaSmokeTime, (int)(tenths / 10) + 1);
            _worldFocusSimulationForSelfTest = simulated; _worldFocused = focused; RestoreWorldTestTime(testTime);
        }
    }
}
