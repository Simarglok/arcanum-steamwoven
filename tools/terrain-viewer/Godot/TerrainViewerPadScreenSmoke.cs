using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // The layers under which the stage "pad" has seen the world without anything of the original's.
    private readonly SortedSet<string> _padScreens = new(StringComparer.Ordinal);

    /// <summary>What of the original's interface stands on the screen, in words; empty when nothing does.</summary>
    private string PadOriginals() => string.Join(", ", new (string Name, bool Shown)[]
    {
        ("the strips", _gameBarPanel is { Visible: true }), ("the small windows of a hidden bar", _hiddenHotkeys is { Visible: true }), ("the message of a hidden bar", _messagePopupView is { Visible: true }),
        ("the vials", _heroGauges is { Visible: true }), ("the frames of the followers", _followerPortraits is { Visible: true }), ("the lamps of a round", _combatHud is { Visible: true }),
        ("the text at the pointer", _hoverPanel is { Visible: true }),
    }.Where(part => part.Shown).Select(part => part.Name));

    /// <summary>After any frame of the stage "pad": where the pad's layers have the screen and leave the world in view, nothing of the original's stands there. No list of layers: whatever the stage opens is held to it.</summary>
    private void PadScreenHolds(Action<bool, string> require)
    {
        if (!_pad.Plays || !_pad.Layers.OverWorld || _pad.Hud.StepsAside || !((IViewerPadHudPort)this).StripsMayGo) return;
        require(PadOriginals() is { Length: 0 }, $"nothing of the original's stands behind the pad's layers {string.Join(" > ", _pad.Layers.Layers.Select(page => page.Layer.Id))}: {PadOriginals()}");
        foreach (var page in _pad.Layers.Layers) _padScreens.Add(page.Layer.Id);
    }

    /// <summary>A talk, with the pad and with the mouse, over a bar the player hid and in a round too; the messages that come meanwhile are told once after it. In the talk the view stands on the pair, after it on the hero as before.</summary>
    private async Task PadTalkScreenAsync(string look, Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<Task> mouse, Func<Task> shift)
    {
        var session = _areaSession!;
        await press(JoyButton.Misc1); // the view glides back from the talk before on the clock of the stage
        require(_camera!.Lift == 0, $"{look}: the view of the world is not lifted: {_camera.Lift}");
        var at = _canvas!.GetGlobalTransformWithCanvas().Origin;
        BeginConversation(PadTalker().Speaker);
        AreaSmokeFramesUntilConversation();
        await press(JoyButton.LeftStick);
        require(_pad.Layers.Top is PadTalkPage && _pad.Hud is { HasScreen: true, Stands: false, Canvas: not { Visible: true } } && PadOriginals().Length == 0, $"{look}: the talk stands alone: {PadOriginals()}");
        foreach (var change in new[] { mouse, shift })
        {
            await change(); await frames(2);
            require(!_pad.Hud.HasScreen && _gameBarPanel is { Visible: true } && _camera.Lift == 0, $"{look}: with the mouse or a key the strips are there and the view is not lifted: {PadOriginals()}, {_camera.Lift}");
            RequireTalkView(PadTalker().Speaker, $"{look}, with the mouse or a key");
            await press(JoyButton.LeftStick); await frames(2);
            require(PadOriginals().Length == 0, $"{look}: with the pad they are gone again: {PadOriginals()}");
        }
        _interfaceWindows.Bar.Toggle(); await frames(2);
        require(_interfaceWindows.Bar.Hidden && PadOriginals().Length == 0, $"{look}: nor do the small windows of a hidden bar stand there: {PadOriginals()}");
        _interfaceWindows.Bar.Toggle();
        var round = session.StartCombatRound(session.Version, AreaCombatWorldNow()).Disposition == GameSessionDisposition.Changed;
        await frames(2);
        require(round && PadOriginals().Length == 0, $"{look}: nor the lamps of a round: {round} {PadOriginals()}");
        session.EndCombatRound(session.Version); await frames(2);

        var kept = _messageLog.Keep();
        string[] told = ["You gain 90 experience.", "Logbook: the first quest.", "You lose a letter.", "You receive a ring."];
        foreach (var text in told) PostMessage(AreaMessageEntry.Text(AreaMessageKind.Plain, text), "pad smoke");
        // The clock of the messages is the pad's, which the presses move on: until then by that clock.
        async Task Past(double seconds) { var end = _pad.ControllerNow + seconds; for (long until = 0; _pad.ControllerNow < end && SmokeWaiting(ref until);) await press(JoyButton.Misc1); require(_pad.ControllerNow >= end, $"{look}: the clock of the messages goes on"); }
        var longest = told.Max(PadHudMessages.SecondsFor);
        await Past(longest);
        // As a trade opens: the talk is over, the pad has seen the world, and in the same frame a window covers it for longer than a message stands.
        EndConversation(); SyncControllerPrompts(); OpenInventory();
        await Past(longest);
        require(InventoryOpen && !_pad.Hud.Stands, $"{look}: a window after the talk: {StackText()}");
        await press(JoyButton.B); await frames(3);
        require(_pad.Layers.Top is PadWorldPage && _pad.Hud.Stands && told[..PadHudMessages.Most].All(text => PadHudTexts.Contains(text, StringComparison.Ordinal)), $"{look}: what came in the talk is told after it: {PadHudTexts}");
        bool Told(string text) => PadHudTexts.Contains(text, StringComparison.Ordinal);
        require(!Told(told[^1]), $"{look}: there is no room for the last one yet: {PadHudTexts}");
        // The last one begins when the first of the others goes, so it stands when all of them are gone.
        var end = _pad.ControllerNow + longest;
        for (long until = 0; told[..PadHudMessages.Most].Any(Told) && _pad.ControllerNow < end && SmokeWaiting(ref until);) await press(JoyButton.Misc1);
        require(Told(told[^1]) && !told[..PadHudMessages.Most].Any(Told), $"{look}: the last one had to wait, the first ones are not told twice: {PadHudTexts}");
        kept(); await frames(2);
        require(_canvas.GetGlobalTransformWithCanvas().Origin == at, $"{look}: the view is back where it stood");
        _floaters?.Bubbles.Remove(AreaConversationState.EntityId(PadTalker().Speaker.Row));
    }

    /// <summary>In the open talk no answer lies over the feet of the two who talk, and the line over neither head.</summary>
    private void RequirePadSpeakersFree(string when, Action<bool, string> require)
    {
        var (view, client) = (GetViewport().GetVisibleRect().Size, (IViewerPadPort)this);
        var (scale, x, y) = PadPicture.Place(view.X, view.Y);
        require(client.TalkFeet is not null, when + ": the two who talk stand on the map");
        foreach (var at in new[] { client.TalkFeet!.Value.Hero, client.TalkFeet!.Value.Speaker })
            require(!_pad.Layers.Top.Elements().Any(element => element.Kind == PadElementKind.Entry && element.Box.X * scale + x < at.X && element.Box.Right * scale + x > at.X && element.Box.Y * scale + y < at.Y), $"{when}: the answers leave {at} free, lifted by {client.WorldLift} of {client.WorldLiftRoom}");
        var said = _pad.Layers.Top.Elements().Single(element => element.Id == "line ground").Box;
        var (speaker, hero) = client.TalkHeads!.Value;
        foreach (var head in new[] { speaker, hero!.Value })
            require(said.X * scale + x > head.X || said.Right * scale + x < head.X || said.Bottom * scale + y <= head.Y + 2, $"{when}: the line {said} leaves the head at {head} free");
    }
}
