using Arcanum.Data.Traversal;
using Arcanum.Input;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// The player's walks over the strict synthetic area fixture (blocker at 5,1): presses through the production unhandled-input seam and native GUI dispatch become walk requests, the goal table's run steps the hero;
    /// the stick, the palette and a new press take over, and a started step always ends at a cell centre.
    /// </summary>
    internal async Task AreaRouteMatrixForSelfTestAsync(SubViewport viewport, TerrainLoadResult result)
    {
        if (!SelfTestBootstrap || _readyArea is null || _readyMode != TerrainViewerMode.Area || result.AreaStepSnapshot is null)
            throw new InvalidOperationException("AREA_ROUTE_TEST_READY_REQUIRED");
        var simulatedFocus = _worldFocusSimulationForSelfTest;
        _worldFocusSimulationForSelfTest = true;
        try { await AreaRouteMatrixScriptAsync(viewport, result.AreaStepSnapshot); }
        finally
        {
            _worldAdvanceObserverForSelfTest = null;
            if (WorldModal) ToggleWorldSettings();
            ReleaseSimulatedPadForSelfTest();
            _worldFocusSimulationForSelfTest = simulatedFocus;
        }
    }

    private async Task AreaRouteMatrixScriptAsync(SubViewport viewport, AreaStepSnapshot steps)
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("AREA route: " + why); }
        var level = StickLevel(default);
        var events = new List<MovementEvent>();
        var names = new List<string>();
        _worldAdvanceObserverForSelfTest = advance => events.AddRange(advance.Movement.Events);
        void Run(int frames) { for (var i = 0; i < frames; i++) AreaWorldFrameForSelfTest(level); }
        void Stick(bool down, params Key[] keys)
        {
            _worldTestTime = SimulationTime.At(_areaWorldTime);
            foreach (var key in keys) SimulatedSectorKey(key, down);
            level = SimulatedPadLevel();
        }
        MovementState State() => _worldActor.Session!.State;
        RouteFollower Route() => _worldRoute ?? throw new InvalidOperationException("AREA route: follower missing");
        CellCoord[] Committed() => events.Where(e => e.Kind == MovementEventKind.CellCommitted).Select(e => e.Key.To).ToArray();
        bool Interrupted() => events.Any(e => e.Kind is MovementEventKind.StepCancelled or MovementEventKind.StepRejected);
        void Click(CellCoord cell, double dx = 0, double dy = 0) => AreaWorldClickForSelfTest(cell, dx, dy);
        bool Over() => ShownHeroRunsHost?.WalkRun is null;
        // frames: a step of the longest walk here takes 5 of them
        void Finish() { for (var i = 0; i < 120 && !(Over() && State().Phase == MovementPhase.Settled); i++) Run(1); }
        string Walk() => $"walk {ShownHeroRunsHost?.WalkRun?.Bottom.Goal.ToString() ?? "over"} goal {HeroWalkGoal?.ToString() ?? "none"} at {State().CommittedCell} {State().Phase}, route {DescribeWorldRoute(Route())}";
        void Prepare() { level = StickLevel(default); AreaWorldPrepareForSelfTest(steps, StepDuration.Of(4), zoom: 1); events.Clear(); }
        void Settled(CellCoord cell, string why) => Require(State().Phase == MovementPhase.Settled && State().CommittedCell == cell
            && State().LatestIntent == ActorIntent.Neutral, $"{why}: settled at {State().CommittedCell} {State().Phase} intent {State().LatestIntent} route {DescribeWorldRoute(Route())}");
        void Case(string name) => names.Add(name);

        // Detour: the straight step west hits the blocker at (5,1); the click goal is still reached.
        Prepare(); Click(new(3, 1), dx: 25, dy: 5); // any point inside the diamond picks its cell
        Require(HeroWalkGoal == new CellCoord(3, 1), "click picked its diamond: " + Walk());
        Finish();
        Require(Over(), "detour arrived: " + Walk());
        Settled(new(3, 1), "detour");
        Require(!Committed().Contains(new CellCoord(5, 1)) && !Interrupted(), "detour never enters the blocker or interrupts a step");
        Require(_readyActorInput is { } placed && placed.MapX == 3 && placed.MapY == 1, "presentation follows the authoritative session");
        Require(GetSelfTestSnapshot().Hud.Contains("LMB click-to-move route Arrived target=", StringComparison.Ordinal), "HUD route status");
        Case("detour");

        // A new click mid-step: the started step ends at its cell centre, then the new goal is walked.
        Prepare(); Click(new(10, 1)); Run(2);
        Require(State().Segment is { } first && first.To == new CellCoord(7, 1), "first step east in progress");
        Click(new(6, 4)); Finish();
        Settled(new(6, 4), "retarget");
        Require(Committed().FirstOrDefault() == new CellCoord(7, 1) && !Interrupted(), "started step completed before the new goal");
        Case("retarget-mid-step");

        // The same goal again is kept: the walk's run goes on, no new one starts.
        Prepare(); Click(new(9, 1)); Run(2); var run = ShownHeroRunsHost!.WalkRun;
        Click(new(9, 1));
        Require(run is not null && ReferenceEquals(ShownHeroRunsHost!.WalkRun, run) && HeroWalkGoal == new CellCoord(9, 1), "same goal kept: " + Walk());
        Finish(); Settled(new(9, 1), "same goal");
        Case("same-goal");

        // The stick takes over a walk to a click: the started step ends, he walks on the stick's way and stands when it is let go.
        Prepare(); Click(new(14, 1)); Run(6);
        Stick(true, Key.S, Key.D); events.Clear(); Run(20);
        Require(Committed() is { Length: >= 3 } ways && ways[^1].Y >= 3 && ways[^1].X < 14, "he walks the stick's way: " + string.Join(' ', Committed()));
        Stick(false, Key.S, Key.D); Run(12);
        Require(State().Phase == MovementPhase.Settled && !Interrupted() && Over(), "he stands when the stick is let go");
        Case("stick-takeover");

        // A click while the stick is held takes him from it: he walks to the click, whenever the stick is let go, and round the blocker as after any click; a shake of the stick is no turn.
        foreach (var after in (int[])[0, 1, 4, 400])
        {
            Prepare(); Stick(true, Key.S, Key.D); Run(8);
            Require(_stickHeld && !Over(), "the stick walks him before the click: " + Walk());
            Click(new(8, 5)); events.Clear();
            Require(!_stickHeld && HeroWalkGoal == new CellCoord(8, 5), "the click takes him from the stick: " + Walk());
            for (var i = 0; i < after && !(Over() && State().Phase == MovementPhase.Settled); i++) { level = StickLevel(i % 2 == 0 ? new(.9, .5) : new(.5, .9)); Run(1); }
            if (after == 400) { Settled(new(8, 5), "the click under a held stick"); Run(30); Settled(new(8, 5), "the stick stays silent after he arrived"); }
            Stick(false, Key.S, Key.D); Finish();
            Settled(new(8, 5), $"the stick let go {after} frames after the click");
            Require(!Interrupted(), "the step under way at the click ended");
        }
        Case("click-before-stick-release");

        // The stick walks him again when it turns to another direction while it is still held, and when it is pushed anew.
        foreach (var turns in (bool[])[true, false])
        {
            Prepare(); Stick(true, Key.S, Key.D); Run(8); Click(new(14, 5)); Run(4);
            Stick(false, Key.S, Key.D); if (!turns) Run(1);
            Require(!_stickHeld && HeroWalkGoal == new CellCoord(14, 5), "he walks to the click: " + Walk());
            Stick(true, Key.W, Key.A); Run(1);
            Require(_stickHeld && HeroWalkGoal != new CellCoord(14, 5), $"the stick takes over again, turned while held {turns}: " + Walk());
            Stick(false, Key.W, Key.A); Finish();
            Require(State().CommittedCell != new CellCoord(14, 5), "and its release ends its own walk");
        }
        Case("stick-after-click");

        // A mouse button is held and repeats its press; the stick pushed after it takes him, and the button repeats no more, also when the stick is let go.
        Prepare();
        try
        {
            var under = (AreaWorldScreenForSelfTest(new(14, 5)), false);
            HeldMouseForSelfTest(true, 10_000, under);
            NoteLeftPress(); WorldRouteClick(under.Item1);
            HeldMouseForSelfTest(true, 10_251, under); Run(1);
            Require(_heldRepeats > 0 && HeroWalkGoal == new CellCoord(14, 5), "the held button repeats its press: " + Walk());
            var repeats = _heldRepeats;
            // One more is due in the very frame the push begins in.
            HeldMouseForSelfTest(true, 10_502, under); Stick(true, Key.S, Key.D); Run(1);
            Require(_heldRepeats == repeats + 1 && _stickHeld, "the push that begins is later than the repeat of its frame");
            for (var ms = 10_753UL; ms < 11_600; ms += 251) { HeldMouseForSelfTest(true, ms, under); Run(1); Require(_heldRepeats == repeats + 1 && _stickHeld && HeroWalkGoal != new CellCoord(14, 5), "the stick steers him alone: " + Walk()); }
            Stick(false, Key.S, Key.D); Run(1); HeldMouseForSelfTest(true, 12_000, under); Run(12);
            Require(_heldRepeats == repeats + 1 && Over() && State().Phase == MovementPhase.Settled, "he stands, the button still down: " + Walk());
        }
        finally { HeldMouseForSelfTest(null, null, null); NoteLeftRelease(); }
        Case("stick-over-held-button");

        // The palette (a quarantine) stops the route; the started step ends at its cell centre.
        Prepare(); Click(new(14, 1)); Run(6);
        var stepping = State().Segment ?? throw new InvalidOperationException("AREA route: palette case needs a step in progress");
        ToggleWorldSettings();
        Require(WorldModal && Over(), "palette stops the walk: " + Walk());
        Run(10);
        Settled(stepping.To, "palette");
        Require(!Interrupted(), "palette never cancels the started step");
        Click(new(3, 1));
        Require(Over(), "a click under the palette is ignored: " + Walk());
        ToggleWorldSettings(); Run(3);
        Require(!WorldModal && _worldGate.IsOpen && State().CommittedCell == stepping.To, "palette closed, no motion");
        Case("palette-stop");

        // An occupied goal: with no path the original walks straight at it (ARC-WORLD-073, LR4), and the source refuses that first step, so the walk ends with no motion.
        Prepare(); Click(new(5, 1)); Require(HeroWalkGoal == new CellCoord(5, 1), "occupied goal taken: " + Walk()); Finish();
        Require(Over(), "occupied goal given up: " + Walk());
        Settled(new(6, 1), "occupied goal");
        Require(!events.Any(e => e.Kind == MovementEventKind.StepStarted), "no step toward an occupied goal");
        Case("occupied-goal");

        // Native dispatch: a ground click reaches _UnhandledInput; a click on the HUD panel is GUI's.
        // This harness disables _Input (SetProcessInput(false)), so InputWorldObserved is not on this path; it never
        // marks a mouse button handled, which the WORLD palette/lifecycle matrices cover on their own route.
        Prepare();
        var hud = _hud!.Rect;
        var ground = AreaWorldScreenForSelfTest(new(12, 6));
        Require(hud.Size.X > 0 && hud.Size.Y > 0 && !hud.HasPoint(ground) && viewport.GetVisibleRect().HasPoint(ground), $"ground point {ground} outside HUD {hud}");
        async Task Press(Vector2 at)
        {
            viewport.PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = at, GlobalPosition = at });
            viewport.PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = at, GlobalPosition = at });
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        await Press(ground);
        Require(HeroWalkGoal == new CellCoord(12, 6), "native ground click sets the goal: " + Walk());
        await Press(hud.GetCenter());
        Require(HeroWalkGoal == new CellCoord(12, 6), "a HUD click never sets a goal: " + Walk());
        Finish(); Settled(new(12, 6), "native click");
        Case("native-dispatch");

        // Gait: without an explicit duration a step takes the human gait's time. A plain press walks, Ctrl runs (also as macOS sends it, a right press), Num Lock's key makes a plain press run.
        var (alwaysRun, numLock) = (_alwaysRunOption, _numLockRun);
        try
        {
            (_alwaysRunOption, _numLockRun) = (false, false);
            void Walks(string why, MovementGait gait, CellCoord to, bool ctrl = false, bool macRight = false)
            {
                AreaWorldPrepareForSelfTest(steps, null, zoom: 1); events.Clear();
                AreaWorldClickForSelfTest(to, ctrl: ctrl, macRight: macRight); Finish(); Settled(to, why);
                var permits = events.Where(e => e.Kind == MovementEventKind.StepStarted).Select(e => e.Assessment!).ToArray();
                Require(permits.Length > 0 && permits.All(p => p.Provenance.Contains(GaitTiming.Provenance(gait))), $"{why}: {gait}, steps {string.Join(' ', permits.SelectMany(p => p.Provenance).Distinct())}");
            }
            Walks("a plain press", MovementGait.Walk, new(9, 1));
            Walks("a Ctrl press", MovementGait.Run, new(9, 1), ctrl: true);
            Walks("a Ctrl press on macOS", MovementGait.Run, new(9, 1), ctrl: true, macRight: true);
            InputWorld(new InputEventKey { Keycode = Key.Numlock, PhysicalKeycode = Key.Numlock, Pressed = true });
            InputWorld(new InputEventKey { Keycode = Key.Numlock, PhysicalKeycode = Key.Numlock, Pressed = false });
            Require(_numLockRun, "Num Lock turns the always-run lock on");
            Walks("a plain press under Num Lock", MovementGait.Run, new(9, 1));
            // The palette's option: a plain press runs, Ctrl walks once.
            _numLockRun = false; PaletteAlwaysRunToggle();
            Require(_alwaysRunOption && GetSelfTestSnapshot().Hud.Contains("Always Run on", StringComparison.Ordinal), "the palette turns Always Run on and the HUD says so");
            Walks("a plain press under Always Run", MovementGait.Run, new(9, 1));
            Walks("a Ctrl press under Always Run", MovementGait.Walk, new(9, 1), ctrl: true);
            PaletteAlwaysRunToggle(); Require(!_alwaysRunOption, "the palette turns Always Run off");
            Case("gait");
        }
        finally { (_alwaysRunOption, _numLockRun, _worldGait, _gaitOrigin) = (alwaysRun, numLock, MovementGait.Walk, "no move yet"); }

        GD.Print("ARC-WORLD-007 AREA route synthetic PASS cases=" + string.Join(",", names));
    }
}
