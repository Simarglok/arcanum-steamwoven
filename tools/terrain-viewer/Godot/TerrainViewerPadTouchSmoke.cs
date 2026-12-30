using Arcanum.Data.Area;
using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // A finger as the machine reports it: the engine makes its own mouse of it, as it does on the handheld. The place is in units of 1920 x 1080.
    private async Task PadFingerAsync(double x, double y, Func<int, Task> frames, Action? held = null, bool lifts = true)
    {
        void Send(bool pressed)
        {
            Godot.Input.ParseInputEvent(new InputEventScreenTouch { Index = 0, Position = GetViewport().GetFinalTransform() * PadPixel(x, y), Pressed = pressed });
            Godot.Input.FlushBufferedEvents();
        }
        Send(true); await frames(3);
        held?.Invoke();
        if (!lifts) return;
        Send(false); await frames(4);
    }

    private Vector2 PadPixel(double x, double y)
    {
        var size = GetViewport().GetVisibleRect().Size;
        var (scale, left, top) = PadPicture.Place(size.X, size.Y);
        return new((float)(left + x * scale), (float)(top + y * scale));
    }

    // The mouse Windows sends after a finger, as a device of its own.
    private async Task PadEchoAsync(double x, double y, Func<int, Task> frames)
    {
        var at = PadPixel(x, y);
        GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at, Relative = new(80, 0) }, inLocalCoords: true);
        foreach (var pressed in new[] { true, false }) GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = pressed, Position = at, GlobalPosition = at }, inLocalCoords: true);
        await frames(2);
    }

    private PadBox PadElementBox(string id) => _pad.Layers.Top.Elements().First(element => element.Id == id).Box;

    private PadBox PadPromptBox(string sign)
    {
        var (family, holds) = (_pad.Controllers.PadFamily, _pad.Controllers.Settings.Preferences.Holds);
        return PadPicture.Pills(_pad.Layers.Prompts(family, holds), _pad.Canvas!.Measure).First(pill => pill.Prompt.Sign == sign).Box;
    }

    /// <summary>A place where the pointer finds the thing and no element of the interface lies over it, in units of 1920 x 1080.</summary>
    private (double X, double Y)? PadPointOf(AreaObjectKey thing)
    {
        var body = _hoverIndex!.Bodies.Concat(((IViewerPadWorldPort)this).AreaMovingCommands() ?? []).Last(other => other.Identity == thing);
        var drawn = AreaDrawItem.RasterTransform(GetViewport()) * new Rect2(body.Destination.X, body.Destination.Y, body.Destination.Width, body.Destination.Height);
        var (scale, left, top) = PadPicture.Place(GetViewport().GetVisibleRect().Size.X, GetViewport().GetVisibleRect().Size.Y);
        for (var row = 1; row < 12; row++)
            for (var column = 1; column < 12; column++)
            {
                var pixel = drawn.Position + drawn.Size * new Vector2(column / 12f, row / 12f);
                var (x, y) = ((pixel.X - left) / scale, (pixel.Y - top) / scale);
                if (_pad._world.SeenAt(x, y) is [var first, ..] && first == thing && !_pad.Hud.Elements.Concat(_pad.Layers.Top.Elements()).Any(element =>
                    element.Kind is not (PadElementKind.Ring or PadElementKind.Ground) && x >= element.Box.X && x < element.Box.Right && y >= element.Box.Y && y < element.Box.Bottom)) return (x, y);
            }
        return null;
    }

    /// <summary>The part of the stage "pad-target" for the touch screen: a finger on the ground is a walk and one on a person A on him, both only when it is lifted; the mouse that the engine and Windows make of it reaches nothing
    /// and leaves the pad in hand.</summary>
    private async Task PadTouchWorldAsync(AreaObjectKey talker, Func<int, Task> frames, Action settle, Action<bool, string> require)
    {
        IViewerPadWorldPort port = this;
        var world = _pad._world;
        void Untouched(string when)
        {
            require(_pad.Plays && _pad.Controllers.Device == ActiveDevice.Pad && _pad.Layers.Top is PadWorldPage, $"{when}: the pad's interface stands there: {_pad.Controllers.Device}, {_pad.Layers.Top.Layer.Id}");
        }
        var (drops, clicks) = (_worldClickDrops, _worldRouteClick);
        var hero = ActorCell()!.Value;
        var walked = false;
        foreach (var (dx, dy) in new[] { (2, 0), (-2, 0), (0, 2), (0, -2), (2, 2), (-2, -2), (1, 0), (-1, 0), (0, 1), (0, -1) })
        {
            var cell = (X: hero.X + dx, Y: hero.Y + dy);
            var box = world.GroundBox(cell);
            if (!world.InView(cell) || world.SeenAt(box.CentreX, box.CentreY).Count > 0 || world.CellAt(box.CentreX, box.CentreY) != cell) continue;
            await PadFingerAsync(box.CentreX, box.CentreY, frames, () => require(port.HeroMotion == PadHeroMotion.Stands, "nothing acts while the finger is down"));
            if (port.HeroMotion != PadHeroMotion.Sent) continue;
            walked = true;
            await PadEchoAsync(box.CentreX, box.CentreY, frames);
            for (var i = 0; i < 200 && port.HeroMotion == PadHeroMotion.Sent; i++) { TickAreaClock(_talkSmokeHostMs += 100); AreaSmokeFrame(); }
            require(ActorCell() == cell, $"the hero went where the finger was: {ActorCell()} for {cell}");
            break;
        }
        require(walked, "a finger on the ground is a walk");
        Untouched("after the walk");
        await frames(20);
        Untouched("some time later");

        // The person, at a point where the pointer finds him.
        _camera!.ResetWorld(WorldAnchor, WorldViewport, 1); await frames(2);
        var at = PadPointOf(talker);
        require(at is not null, "the talker can be touched");
        await PadFingerAsync(at!.Value.X, at.Value.Y, frames, () => require(ShownHeroRunsHost?.TalkRun is null && !ConversationOpen, "nothing acts while the finger is down on him"));
        require(ShownHeroRunsHost?.TalkRun is not null || ConversationOpen, $"a finger on him began the talk: {_conversationNotice}, target {world.Target?.Name}, word {world.Word}");
        await PadEchoAsync(at.Value.X, at.Value.Y, frames);
        require(ShownHeroRunsHost?.TalkRun is not null || ConversationOpen, "and its echo did not take it back");
        AreaSmokeFramesUntilConversation(400);
        require(ConversationOpen && _conversationSpeaker?.Row.Key == talker, "his conversation opened: " + _conversationNotice);
        settle(); await frames(2);
        require((_worldClickDrops, _worldRouteClick) == (drops, clicks), $"no echo reached the world as a click: {_worldRouteClick}, {_worldClickDropReason}");
    }

    /// <summary>The part of the stage "pad" for the touch screen: a finger on a tab, a part, a sign and a prompt of a page, sliding off, a long touch and what the mouse makes of it, a slot of the HUD, and a row of the game menu, whose
    /// picture is the original's.</summary>
    private async Task PadTouchPagesAsync(Action<bool, string> require, Func<int, Task> frames, Func<double, Task> wait, Func<JoyButton, Task> press)
    {
        async Task On(PadBox box) { await PadFingerAsync(box.CentreX, box.CentreY, frames); await wait(.4); }
        foreach (var hd in new[] { true, false })
        {
            _gameSettings = _gameSettings with { HdInterface = hd }; SyncInterfaceHd();
            await PadGoToAsync(PadTab.Logbook, require, press); await frames(2);
            require(_pad.Layers.Top is PadLogbookPage && PadPageShown() == PadTab.Logbook, "the logbook is open: " + StackText());
            var tab = PadElementBox("tab 1");
            await PadFingerAsync(tab.CentreX, tab.CentreY, frames, () => require(PadPageShown() == PadTab.Logbook, "nothing opens while the finger is down"), lifts: false);
            // Held longer than the time in which an echo is known by the clock alone.
            await wait(1.2);
            Godot.Input.ParseInputEvent(new InputEventScreenDrag { Index = 0, Position = GetViewport().GetFinalTransform() * PadPixel(tab.CentreX, tab.Bottom + 200), Relative = new(0, 200) });
            Godot.Input.ParseInputEvent(new InputEventScreenTouch { Index = 0, Position = GetViewport().GetFinalTransform() * PadPixel(tab.CentreX, tab.Bottom + 200), Pressed = false });
            Godot.Input.FlushBufferedEvents();
            await frames(3);
            await PadEchoAsync(tab.CentreX, tab.Bottom + 200, frames); await wait(.4);
            require(PadPageShown() == PadTab.Logbook && _pad.Plays, $"sliding off cancels, and the pad stays in hand: {StackText()}, {_pad.Controllers.Device}");
            await On(tab);
            require(PadPageShown() == PadTab.Character, "a finger on a tab opens its page: " + StackText());
            await On(PadElementBox("tab 4"));
            require(PadPageShown() == PadTab.Logbook, "and the logbook again: " + StackText());
            var parts = _pad.Layers.Top.Elements().Where(element => element.Id is "part 0" or "part 2").Select(element => element.Marked).ToArray();
            await On(PadElementBox("part 2"));
            require(_pad.Layers.Top.Elements().First(element => element.Id == "part 2").Marked, $"a finger on a part opens it: {string.Join(",", parts)}");
            await On(PadElementBox("part 0"));
            await On(PadPromptBox("B"));
            require(PadWorldShown(), "a finger on the sign of B leads back: " + StackText());

            await press(JoyButton.Start); await frames(2);
            require(MainMenuOpen && _pad.Layers.Top is PadMenuPage, "the game menu is open: " + StackText());
            var menu = _mainMenu!.Window;
            // The row of the options is pressed where the original's window has it.
            var view = _mainMenuPanel!.FindChildren("*", recursive: true, owned: false).OfType<AreaMenuArtView>().First(shown => shown.IsVisibleInTree());
            var (x, y, width, height) = view._buttons[Array.FindIndex([.. _mainMenu.Shown], button => button.Target == AreaMenuWindow.Options)];
            var row = view.GetGlobalTransformWithCanvas() * new Vector2(x + width / 2f, y + height / 2f);
            var (scale, left, top) = PadPicture.Place(GetViewport().GetVisibleRect().Size.X, GetViewport().GetVisibleRect().Size.Y);
            await PadFingerAsync((row.X - left) / scale, (row.Y - top) / scale, frames, () => require(_mainMenu!.Window == menu, "nothing acts while the finger is down on the menu")); await wait(.4);
            require(_mainMenu is { Window: AreaMenuWindow.Options }, $"a finger on the row opens the options: {_mainMenu?.Window}");
            await On(PadPromptBox("B")); await On(PadPromptBox("B"));
            require(!MainMenuOpen && PadWorldShown() && _pad.Plays, "and the sign of B leads back to the world: " + StackText());
        }
    }
}
