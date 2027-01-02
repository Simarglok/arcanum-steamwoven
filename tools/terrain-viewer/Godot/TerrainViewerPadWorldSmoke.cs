using Arcanum.Data.Area;
using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>The part of the stage "pad-target" for the world as a whole: the target, its prompts and the HUD stand beside one another; View opens the pages, which take both away, and leads back to them; what a
    /// refused page tells covers none of it; in a round the HUD and the target tell the same as the game, and an A held over a page does nothing.</summary>
    private async Task PadWorldTogetherAsync(AreaObjectKey talker, Func<AreaObjectKey, Task<bool>> choose, Func<InputEvent, Task> send, Func<int, Task> frames, Func<JoyButton, Task> press, Func<string, Task> picture, Action<bool, string> require)
    {
        var session = _areaSession!;
        var world = _pad._world;
        static bool Meet(PadBox a, PadBox b) => a.X < b.Right && b.X < a.Right && a.Y < b.Bottom && b.Y < a.Bottom;
        void Apart(string when)
        {
            require(_pad.Layers.Top is PadWorldPage or PadTurnPage && _pad.Hud.Stands && _pad.Hud.Canvas is { Visible: true } && _gameBarPanel is not { Visible: true }, $"{when}: the world has its target and its HUD, not the strips");
            var hud = _pad.Hud.Elements.Select(element => element.Box).ToArray();
            var plate = _pad.Layers.Top.Elements().Where(element => element.Kind is PadElementKind.Label or PadElementKind.Panel).Select(element => element.Box).ToArray();
            var line = _pad.Canvas!.Marks.Where(mark => (mark.Kind == PadMarkKind.Fill || mark.Part?.Name == "prompt") && mark.Box.Bottom == PadPicture.PromptLine.Bottom - _pad.Layers.LineRaise).Select(mark => mark.Box).ToArray();
            require(plate.Length > 0 && line.Length > 0 && hud.Length > 0, $"{when}: plate {plate.Length}, prompts {line.Length}, HUD {hud.Length}");
            require(!plate.Any(box => hud.Concat(line).Any(other => Meet(box, other))) && !line.Any(box => hud.Any(other => Meet(box, other))),
                $"{when}: plate, prompts and HUD do not cover one another: plate {string.Join(" ", plate)}, prompts {string.Join(" ", line)}, HUD {string.Join(" ", hud)}");
        }
        async Task Hold(JoyButton button, bool down) => await send(new InputEventJoypadButton { ButtonIndex = button, Pressed = down, Device = SimulatedPadId });

        for (var i = 0; i < 3; i++) PostMessage(AreaMessageEntry.Text(AreaMessageKind.Plain, $"A long message, the number {i}, that needs more than one line of the place the messages have over the world."), "pad smoke");
        require(await choose(talker), "the talker is the target"); await frames(2);
        Apart("calm"); await picture("world-calm");

        // A held while View opens a page, let go on the page, and one pressed there and let go in the world.
        // View acts when it is let go and A held has an action of its own, so the three follow one another at once.
        foreach (var (button, down) in new[] { (JoyButton.A, true), (JoyButton.Back, true), (JoyButton.Back, false) })
        {
            GetViewport().PushInput(new InputEventJoypadButton { ButtonIndex = button, Pressed = down, Device = SimulatedPadId });
            await frames(2);
        }
        require(PadPageShown() is not null && world.Target is null && !_pad.Hud.Stands, $"View opens a page, and target and HUD go: {StackText()}");
        await Hold(JoyButton.A, false);
        await PadGoToAsync(PadTab.Logbook, require, press); await picture("page");
        await Hold(JoyButton.A, true); await press(JoyButton.Back); await Hold(JoyButton.A, false); await frames(4);
        require(PadWorldShown() && ShownHeroRunsHost?.TalkRun is null && !ConversationOpen, $"View leads back and no A of the page acts in the world: {StackText()}");
        require(world.Target is not null, "the target is back"); Apart("after the page");

        // In a round, first on the hero's own turn and then on another's.
        var turns = _turnBasedSetting; _turnBasedSetting = true;
        var host = 29_000_000L;
        bool Heros(bool his) => session.QueryCombatRound() is { } now && now.Actor.IsHero == his && _worldGate.IsOpen;
        // A round's event is on the session's real list, which only the frame step moves; the world listens to the pad again after some frames at rest.
        async Task Turn(bool his)
        {
            for (var i = 0; i < 60 && !Heros(his); i++)
            {
                if (session.QueryRealStep(SessionRealStep.TurnBasedStep) is not null) TickAreaClock(host += 50);
                WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .1, true, SimulationTime.At(++_areaSmokeTime));
            }
            require(Heros(his), $"the turn of {(his ? "the hero" : "another")}: {session.QueryCombatRound()?.Actor}, gate {_worldGate.IsOpen}");
            await frames(2);
        }
        try
        {
            ToggleCombatMode();
            require(session.QueryCombatRound() is not null, "a round runs: " + _combatModeNotice);
            await Turn(his: true);
            require(await choose(talker), "the talker is the target in the round"); await frames(2);
            require(Heros(true) && PadHudTexts.Contains("Your turn", StringComparison.Ordinal) && PadHudTexts.Contains($" {Math.Abs(session.QueryCombatRound()!.ActionPoints - _pad.Turn.Lamps!.Value.Takes)} point", StringComparison.Ordinal), $"the HUD tells that it is the hero's turn and what the blow leaves or lacks: {PadHudTexts}");
            require(world.Word == new PadTargetWord("Attack", true), $"and A attacks: {world.Word}");
            var chance = ((IViewerPadWorldPort)this).ObjectText(talker)?.Entry.CombatPanel;
            require(chance is not null && _pad.Canvas!.Marks.Any(mark => mark.Text == $"{chance.Percent}%"), $"the target tells the chance of the game: {chance?.Percent}");
            Apart("round"); await picture("world-round");

            HeroCombat.EndTurnOfRefusedOrder();
            if (Heros(false))
            {
                await frames(3);
                require(!Heros(false) || PadHudTexts.Contains(" acts", StringComparison.Ordinal) && _pad.Turn.View is null, $"in the turn of another the HUD says who acts and A does nothing: {PadHudTexts}, {_pad.Turn.View?.Word}");
                if (Heros(false)) GD.Print($"pad-target another's turn: {PadHudTexts}");
            }
            else GD.Print($"pad-target another's turn: not seen, {session.QueryCombatRound()?.Actor} acts");
        }
        finally { if (HeroInCombatMode) ToggleCombatMode(); session.EndCombatRound(session.Version); _turnBasedSetting = turns; }
        for (var i = 0; i < 12; i++) AreaSmokeFrame();
        await frames(4);

        // A page that refused is told for some seconds, also in the world: beside the HUD.
        var (map, cell) = (new SessionMapId(CurrentAreaMap), PcCell());
        var (x, y) = ((int)(cell.X / 64), (int)(cell.Y / 64));
        await PadGoToAsync(PadTab.Logbook, require, press);
        require(session.SetSectorBlocked(session.Version, map, x, y, true).Disposition == GameSessionDisposition.Changed, "the sector is blocked");
        try { await press(JoyButton.RightShoulder); await press(JoyButton.Back); }
        finally { session.SetSectorBlocked(session.Version, map, x, y, false); }
        require(await choose(talker), "the talker is the target again"); await frames(2);
        require(PadWorldShown() && _pad.Layers.Notice!() is { Length: > 0 }, $"in the world the pad still tells why the map did not open: {StackText()} '{_pad.Layers.Notice!()}'");
        Apart("told"); await picture("world-told");
    }
}
