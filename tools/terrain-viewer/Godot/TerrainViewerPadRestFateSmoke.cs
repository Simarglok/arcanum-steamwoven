using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    private PadElement PadElementOf(string id) => _pad.Layers.Top.Elements().Single(element => element.Id == id);
    private bool PadCutsText() => _pad.Canvas!.Marks.Any(mark => mark.Text.EndsWith('…'));

    // The clock of the rest runs by hand in an automated run.
    private async Task PadRestTimeAsync(Func<int, Task> frames, long milliseconds) { TickSleep(_clockHostMs + milliseconds); await frames(2); }

    // The lengths of the game's own window; a rest that B stops after an hour, and one of an hour that ends by itself at the time the page told.
    private async Task PadRestAsync(string look, Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<Task> mouse, Func<bool> drawn)
    {
        long Now() => _areaSession!.QueryClockSnapshot().GameTimestampMs;
        foreach (var (length, stops) in new[] { (4, true), (0, false) })
        {
            await PadGoToAsync(PadTab.Rest, require, press);
            var (layers, window) = (_pad.Layers, _sleepPanel!);
            string[] rows = [.. layers.Top.Elements().Where(element => element.List is not null).Select(element => element.Text)];
            require(drawn() && rows.SequenceEqual(window._labels) && rows.Length == AreaRestRules.ButtonCount(_rest!.Wait) && !PadCutsText(), $"{look}: the lengths are the window's: {string.Join(" | ", rows)}");
            require(PadPauseHeld, $"{look}: the world stands still while the length is chosen");
            layers.SetFocus("length " + length); await frames(2);
            await mouse();
            require(!drawn() && SleepOpen, $"{look}: with the mouse the original's window of the rest stands there");
            await press(JoyButton.LeftStick);
            require(drawn() && layers.Focus == "length " + length, $"{look}: the page is back");
            var (before, end, sounds) = (Now(), PadElementOf("end").Detail, window._view.SoundsForSelfTest);
            sounds.Clear();
            await press(JoyButton.A);
            require(_rest is { Pending: true } && !PadPauseHeld && layers.Prompts(Controllers.PadFamily).Select(prompt => prompt.Text).SequenceEqual(["Stop"]), $"{look}: A starts the rest, the time runs and B stops it: {PromptStripForSelfTest}");
            require(!window.OriginalLook || sounds.SequenceEqual([AreaGameBarLayout.PressSound, AreaGameBarLayout.ReleaseSound]), $"{look}: it sounds as a click: {string.Join(",", sounds)}");
            await PadRestTimeAsync(frames, AreaRestFade.DurationMs);
            require(Now() == before + AreaRestRules.StepGameMs, $"{look}: an hour passed: {Now() - before} ms");
            if (stops)
            {
                require(layers.Top is PadRestPassing && drawn() && PadElementOf("hours").Text == "1 of 24 hours", $"{look}: the passing hours lie over the page: {PadElementOf("hours").Text}");
                require(layers.Layers[0].Elements().Single(element => element.Id == "end").Detail == end, $"{look}: the end stands while the hours pass");
                require(_pad.Canvas!._view.Modulate == Colors.White, $"{look}: the clock is seen while the world is dark");
                await press(JoyButton.B);
                await PadRestTimeAsync(frames, 10 * AreaRestRun.StepGapMs);
                require(Now() == before + AreaRestRules.StepGameMs, $"{look}: B stopped it, no other hour passes");
            }
            else require(AreaLogbook.Date(Now(), 1885).Contains(end.Split("  ")[1], StringComparison.Ordinal), $"{look}: it ends at the hour the page told, {end}");
            require(_rest is null && PadWorldShown(), $"{look}: the world is there again: {StackText()}");
            await PadRestTimeAsync(frames, AreaRestFade.DurationMs); await PadRestTimeAsync(frames, 100);
            require(window.Cover == 0, $"{look}: and the screen is clear");
        }
    }

    // A kind is called and taken back; the healing asks first, and only its first answer heals.
    private async Task PadFateAsync(string look, Action<bool, string> require, Func<JoyButton, Task> press, Func<Task> mouse, Func<bool> drawn)
    {
        var session = _areaSession!;
        while (session.QueryHeroFate()!.Value.Points < 2) require(session.GrantHeroFatePoint(session.Version).Disposition == GameSessionDisposition.Changed, look + ": a fate point");
        session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new LifeDamage { HitPoints = 1 });
        int Damage() => session.QueryHeroLife()!.Record.State.HitPointDamage;
        require(Damage() > 0, look + ": the hero is hurt");
        await PadGoToAsync(PadTab.Fate, require, press);
        var (layers, before) = (_pad.Layers, session.QueryHeroFate()!.Value);
        var texts = _fate.Content!.Texts;
        for (var kind = 0; kind < AreaFateLayout.Kinds; kind++)
        {
            layers.SetFocus("fate " + kind); SyncControllerPrompts();
            require(drawn() && PadElementOf("open title").Text == texts.Line(kind) && !PadCutsText(), $"{look}: the kind {kind} stands whole: {texts.Line(kind)}");
        }
        layers.SetFocus("fate " + (int)FateKind.CriticalHit);
        await press(JoyButton.A);
        require(session.HeroFateArmed(FateKind.CriticalHit) && session.QueryHeroFate()!.Value.Points == before.Points - 1 && _fateView!.Buttons.IsOn((int)FateKind.CriticalHit), $"{look}: A calls it: {session.QueryHeroFate()}");
        await mouse();
        require(!drawn() && FateOpen, $"{look}: with the mouse the original's window of the fate points stands there");
        await press(JoyButton.LeftStick);
        await press(JoyButton.A);
        require(session.QueryHeroFate() == before, $"{look}: A takes it back: {session.QueryHeroFate()}");
        layers.SetFocus("fate 0");
        await press(JoyButton.A);
        require(layers.Top is PadQuestionPage && layers.Focus == PadQuestionPage.Second && Damage() > 0, $"{look}: the healing asks first");
        await press(JoyButton.A);
        require(PadPageShown() == PadTab.Fate && session.QueryHeroFate() == before && Damage() > 0, $"{look}: not now");
        await press(JoyButton.A); await press(JoyButton.DpadLeft); await press(JoyButton.A);
        require(PadPageShown() == PadTab.Fate && Damage() == 0 && session.QueryHeroFate()!.Value.Points == before.Points - 1, $"{look}: the hero is healed for a point: {session.QueryHeroFate()} {Damage()}");
        await press(JoyButton.B);
        require(PadWorldShown(), $"{look}: B leaves the fate points: {StackText()}");
    }

    private async Task PadRestFateCapturesAsync(Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<Task> mouse, Func<string, Task> save)
    {
        var session = _areaSession!;
        await PadGoToAsync(PadTab.Rest, require, press);
        await save("rest");
        await mouse(); await save("rest-mouse"); await press(JoyButton.LeftStick);
        _pad.Layers.SetFocus("length 5"); await frames(2);
        await save("rest-morning");
        _pad.Layers.SetFocus("length 3"); await frames(2);
        await press(JoyButton.A); await PadRestTimeAsync(frames, AreaRestFade.DurationMs / 2);
        await save("rest-begins");
        await PadRestTimeAsync(frames, AreaRestFade.DurationMs / 2); await PadRestTimeAsync(frames, AreaRestRun.StepGapMs); await PadRestTimeAsync(frames, AreaRestRun.StepGapMs);
        await save("rest-passing");
        await press(JoyButton.B); await PadRestTimeAsync(frames, AreaRestFade.DurationMs); await PadRestTimeAsync(frames, 100);
        while (session.QueryHeroFate()!.Value.Points < 3) require(session.GrantHeroFatePoint(session.Version).Disposition == GameSessionDisposition.Changed, "a fate point");
        await PadGoToAsync(PadTab.Fate, require, press);
        foreach (var kind in new[] { FateKind.PickLocks, FateKind.CriticalHit }) { _pad.Layers.SetFocus("fate " + (int)kind); await press(JoyButton.A); }
        await save("fate");
        await mouse(); await save("fate-mouse"); await press(JoyButton.LeftStick);
        foreach (var kind in new[] { FateKind.PickLocks, FateKind.CriticalHit }) { _pad.Layers.SetFocus("fate " + (int)kind); await press(JoyButton.A); }
        _pad.Layers.SetFocus("fate 0");
        await press(JoyButton.A);
        await save("fate-question");
        await press(JoyButton.B); await press(JoyButton.Back);
    }
}
