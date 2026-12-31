using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Hotkeys;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// R6913-1: a right click on the bar closes an open target cursor on the hero's turn and does nothing else; on another participant's turn the cursor stays. The end of a hotkey drag closes none, over the bar and off it.
    /// R6917: without a cursor the click does what one over the world does (combat mode or concealment ends, the walk stops), without the turn, on the hero's turn only.
    /// The clicks go through the window's input, with the bars shown and hidden.
    /// </summary>
    private async Task RightClickOnBarAsync(GameSessionOwner session, AreaMapRuntime map, Func<bool, bool> turn, Action<string, bool, string> fact)
    {
        var (entries, simulated) = (session.QueryHotkeys().Entries.ToArray(), _gameBarForSelfTest);
        foreach (var hidden in new[] { false, true })
        {
            // An automated run shows no bars of itself.
            _gameBarForSelfTest = true; SyncGameBar();
            await FramesAsync(3);
            if (hidden) await HdScreenBarsAsync(FramesAsync);
            try
            {
                var bars = hidden ? "hidden bar" : "bar";
                turn(true);
                Put(3, null); Put(4, HotkeyEntry.ForSkill(SkillBarButton.Prowling)); Put(5, null);
                await FramesAsync(3);
                var view = hidden ? _hiddenHotkeys!.View : _hotkeyBarView!;
                foreach (var (place, at) in BarPlaces(view, hidden))
                {
                    fact($"{bars}, {place}: the bar takes the pointer", BarTakesPointer(at), $"{at}");
                    await ArmAsync();
                    turn(false);
                    await RightAsync(at, at);
                    fact($"{bars}, {place}: a right click on another's turn leaves the cursor", Armed(), Seen());
                    turn(true);
                    session.SetCombatMode(session.Version, SessionCombatant.Hero, true, new());
                    var (before, ready) = (session.Version, HeroInCombatMode);
                    await RightAsync(at, at);
                    fact($"{bars}, {place}: a right click closes the cursor and does nothing else",
                        ready && HeroInCombatMode && session.Version == before && _lockpickArmed is null && TargetsMatchStack && !AnyWindowOpen && _hotkeyDrag is null, $"ready {ready}/{HeroInCombatMode} version {before}/{session.Version} {Seen()}");
                }

                // From the bar to the world: one click, which the game view gets where it ends.
                await ArmAsync();
                await RightAsync(view.SlotCentreForSelfTest(3), GetViewport().GetVisibleRect().Size / 2);
                fact($"{bars}: a right click let go over the world closes the cursor", _lockpickArmed is null && HeroInCombatMode, Seen());
                await ArmAsync();
                await RightAsync(GetViewport().GetVisibleRect().Size / 2, view.SlotCentreForSelfTest(3));
                fact($"{bars}: and one from the world to the bar, once", _lockpickArmed is null && HeroInCombatMode, Seen());

                await ArmAsync();
                await RightAsync(view.SlotCentreForSelfTest(4), view.SlotCentreForSelfTest(5));
                fact($"{bars}: a drag to another slot moves the entry and leaves the cursor", Armed() && Entry(4).IsEmpty && !Entry(5).IsEmpty, Seen());
                await RightAsync(view.SlotCentreForSelfTest(5), GetViewport().GetVisibleRect().Size / 2);
                fact($"{bars}: a drag off the bar empties the entry and leaves the cursor", Armed() && Entry(5).IsEmpty, Seen());
                CancelTargetModes("the smoke goes on");
                RefreshFollowerPortraits();
                await FramesAsync(2);
                var toggle = _followerPortraits?._toggle;
                fact($"{bars}: the portraits' show/hide button is there", toggle is not null, Seen());
                foreach (var (place, at) in BarPlaces(view, hidden).Concat(toggle is null ? [] : [("the portraits' show/hide button", toggle.GetGlobalTransformWithCanvas() * (toggle.Size / 2))]))
                    await BarReleaseActsAsync(session, turn, fact, $"{bars}, {place}", at);
                await BarReleaseStopsWalkAsync(session, map, fact, bars, view.SlotCentreForSelfTest(3));
                if (!hidden) await BarPressClosesWindowAsync(session, fact);
                Round(session);
            }
            finally
            {
                CancelTargetModes("the smoke ended");
                for (var i = 3; i <= 5; i++) Put(i, entries[i]);
                if (hidden) await HdScreenBarsAsync(FramesAsync);
                _gameBarForSelfTest = simulated; SyncGameBar();
            }
        }

        bool Armed() => _lockpickArmed is not null && TargetModeOpen(InterfaceMode.ItemTarget) && TargetsMatchStack;
        HotkeyEntry Entry(int i) => session.QueryHotkeys().Entries[i];
        void Put(int i, HotkeyEntry? entry) { if (entry is { IsEmpty: false }) session.AssignHotkey(session.Version, i, entry); else session.ClearHotkey(session.Version, i); }
        string Seen() => $"lockpick {_lockpickArmed} drag {_hotkeyDrag} '{_hotkeyNotice}' stack {StackText()}";
        async Task ArmAsync()
        {
            for (var frame = 0; frame < 20 && !WorldClickInputOpen; frame++) AreaSmokeFrame();
            ArmLockpicksForBarSmoke();
            await FramesAsync(1);
            fact("the cursor is open before the click", Armed() && WorldClickInputOpen, Seen());
        }
    }

    /// <summary>R6917-1, R6917-2: a right click at a point of the bar with no cursor open: in a round on another's turn and on the hero's, then out of combat for a concealed hero. The hero looks away from the point first, so a turn would show.</summary>
    private async Task BarReleaseActsAsync(GameSessionOwner session, Func<bool, bool> turn, Action<string, bool, string> fact, string place, Vector2 at)
    {
        EndRound(session);
        await LookAwayAsync(fact, place, at);
        var facing = _worldActor.State.Facing;
        string Seen() => $"combat {HeroInCombatMode} concealed {session.IsConcealed(SessionCombatant.Hero)} facing {facing}/{_worldActor.State.Facing} turns {HeroTurning} input {WorldClickInputOpen} '{_combatModeNotice}'";
        Round(session);
        session.SetCombatMode(session.Version, SessionCombatant.Hero, true, new());
        turn(false);
        await RightAsync(at, at);
        fact($"{place}: a right click on another's turn leaves combat mode on", HeroInCombatMode && AnotherHasTheTurnForSmoke, Seen());
        turn(true);
        await ReadyAsync();
        await RightAsync(at, at, ctrl: true);
        fact($"{place}: a Ctrl+click, macOS' left click, leaves combat mode on", HeroInCombatMode, Seen());
        await RightAsync(at, at);
        fact($"{place}: on the hero's turn it leaves combat mode, and nobody turns", !HeroInCombatMode && !HeroTurning && _worldActor.State.Facing == facing, Seen());
        EndRound(session);
        if (!session.IsConcealed(SessionCombatant.Hero)) session.ToggleHeroConcealment(session.Version);
        await ReadyAsync();
        var hidden = session.IsConcealed(SessionCombatant.Hero);
        await RightAsync(at, at);
        fact($"{place}: out of combat it ends concealment and enters no combat mode, and nobody turns",
            hidden && !session.IsConcealed(SessionCombatant.Hero) && !HeroInCombatMode && !HeroTurning && _worldActor.State.Facing == facing, $"hidden {hidden} {Seen()}");
    }

    /// <summary>R6917-1: the click on the bar ends the hero's walk.</summary>
    private async Task BarReleaseStopsWalkAsync(GameSessionOwner session, AreaMapRuntime map, Action<string, bool, string> fact, string bars, Vector2 at)
    {
        EndRound(session);
        await ReadyAsync();
        var goal = RunGoal(map, ((AreaGridSession)_worldActor.Session!).State.CommittedCell);
        fact($"{bars}: there is a cell to walk to", goal is not null, $"{goal}");
        if (goal is not { } cell) return;
        AreaSmokeClick(ScreenOf(cell));
        NoteLeftRelease();
        var walked = HeroWalking;
        await RightAsync(at, at);
        fact($"{bars}: a right click there stops the hero's walk", walked && !HeroWalking, $"walked {walked}/{HeroWalking} '{_worldRouteClick}'");
        await ReadyAsync();
    }

    /// <summary>R6917-3: a right press on the bar closes the logbook, and its release acts as any other.</summary>
    private async Task BarPressClosesWindowAsync(GameSessionOwner session, Action<string, bool, string> fact)
    {
        var strip = _gameBarPanel!.StripRectForSelfTest(AreaBarStrip.Bottom).GetCenter();
        await LookAwayAsync(fact, "the logbook", strip);
        foreach (var overWorld in new[] { false, true })
        {
            session.SetCombatMode(session.Version, SessionCombatant.Hero, true, new());
            var target = overWorld ? Beside(strip, away: false) : strip;
            InventoryKey(Key.L);
            await FramesAsync(2);
            var (open, facing) = (LogbookOpen && HeroInCombatMode, _worldActor.State.Facing);
            await RightAsync(strip, target);
            var turned = HeroTurning || _worldActor.State.Facing != facing;
            fact($"a right press on the bar closes the logbook, and its release over the {(overWorld ? "world" : "bar")} leaves combat mode{(overWorld ? " and turns the hero" : "")}",
                open && !AnyWindowOpen && !HeroInCombatMode && turned == overWorld, $"open {open}/{AnyWindowOpen} combat {HeroInCombatMode} turned {turned} '{_combatModeNotice}'");
            await ReadyAsync();
        }
    }

    // The hero turns to the side away from the point by a right click over the world, which is the turn the bar's click must not make.
    private async Task LookAwayAsync(Action<string, bool, string> fact, string place, Vector2 at)
    {
        await ReadyAsync();
        SmokeRightClick(Beside(at, away: true));
        await ReadyAsync();
        var facing = _worldActor.State.Facing;
        SmokeRightClick(Beside(at, away: false));
        var turns = HeroTurning;
        await ReadyAsync();
        SmokeRightClick(Beside(at, away: true));
        await ReadyAsync();
        fact($"{place}: the world's right click turns the hero there and back", turns && _worldActor.State.Facing == facing, $"turns {turns} facing {facing}/{_worldActor.State.Facing} {Beside(at, true)} {Beside(at, false)}");
    }

    // The point of the open world 120 units from the hero that lies nearest to the given one, or farthest from it.
    private Vector2 Beside(Vector2 at, bool away)
    {
        var hero = ScreenOf(((AreaGridSession)_worldActor.Session!).State.CommittedCell);
        var open = Enumerable.Range(0, 8).Select(i => hero + Vector2.FromAngle(i * MathF.PI / 4) * 120).Where(OnGameView).OrderBy(point => point.DistanceTo(at)).ToArray();
        return open.Length == 0 ? hero : away ? open[^1] : open[0];
    }

    private Vector2 ScreenOf(CellCoord cell)
    {
        var centre = AreaCellPicking.Center(cell);
        return _canvas!.GetGlobalTransformWithCanvas() * new Vector2((float)centre.X, (float)centre.Y);
    }

    // Frames until the hero stands with nothing to finish and the world takes a click. A smoke frame does not tick the area clock, which steps a turn.
    private async Task ReadyAsync()
    {
        for (var i = 0; i < 60 && (i == 0 || HeroTurning || HeroWalking || !HeroCombat.HeroIdle || !WorldClickInputOpen); i++)
        {
            if (HeroTurning || HeroWalking) TickAreaClock(_talkSmokeHostMs += 100);
            AreaSmokeFrame();
        }
        await FramesAsync(1);
    }

    private void Round(GameSessionOwner session) { if (session.QueryCombatRound() is null) session.StartCombatRound(session.Version, AreaCombatWorldNow()); }

    private static void EndRound(GameSessionOwner session)
    {
        if (session.QueryCombatRound() is not null) session.EndCombatRound(session.Version);
        session.SetCombatMode(session.Version, SessionCombatant.Hero, false, new());
    }

    private IEnumerable<(string Place, Vector2 At)> BarPlaces(AreaHotkeyBarView view, bool hidden)
    {
        yield return ("an empty slot", view.SlotCentreForSelfTest(3));
        if (hidden) yield break;
        yield return ("a button", _gameBarPanel!.ButtonCentreForSelfTest(AreaBarButton.Character));
        yield return ("the clock", _gameBarPanel!.ClockCentreForSelfTest());
        yield return ("the message window", _gameBarPanel!.StripRectForSelfTest(AreaBarStrip.Bottom).GetCenter());
    }

    private void ArmLockpicksForBarSmoke() { if (OpenTargetMode(InterfaceMode.ItemTarget, _ => _lockpickArmed = null)) _lockpickArmed = "smoke:lockpicks"; }

    private async Task FramesAsync(int count) { for (var i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    /// <summary>A right click through the window's input: down at one point, up at another.</summary>
    private async Task RightAsync(Vector2 from, Vector2 to, bool ctrl = false)
    {
        foreach (var (at, down) in new[] { (from, true), (to, false) })
        {
            GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, inLocalCoords: true);
            GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = down, CtrlPressed = ctrl, Position = at, GlobalPosition = at, ButtonMask = down ? MouseButtonMask.Right : 0 }, inLocalCoords: true);
            await FramesAsync(1);
        }
    }
}
