using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Hotkeys;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// R6913-1: a right click on the bar closes an open target cursor on the hero's turn and does nothing else; on another participant's turn the cursor stays. The end of a hotkey drag closes none, over the bar and off it.
    /// The clicks go through the window's input, with the bars shown and hidden.
    /// </summary>
    private async Task RightClickOnBarAsync(GameSessionOwner session, Func<bool, bool> turn, Action<string, bool, string> fact)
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
                    await RightAsync(at, at);
                    fact($"{bars}, {place}: without a cursor the right click does what it did", HeroInCombatMode && session.Version == before, Seen());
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
    private async Task RightAsync(Vector2 from, Vector2 to)
    {
        foreach (var (at, down) in new[] { (from, true), (to, false) })
        {
            GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, inLocalCoords: true);
            GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = down, Position = at, GlobalPosition = at, ButtonMask = down ? MouseButtonMask.Right : 0 }, inLocalCoords: true);
            await FramesAsync(1);
        }
    }
}
