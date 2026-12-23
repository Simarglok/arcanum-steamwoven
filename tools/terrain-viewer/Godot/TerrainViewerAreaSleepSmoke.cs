using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-WORLD-1160 (E3-a) native observation (stage "sleep", only when named, with --hero, on a map with no town map at the start): the sleep window on the real data. The hero is wounded first. The open decision
    // opens the ground window (eight buttons, texts from sleepUI.mes when it reads); a press keeps the buttons and fades the screen out (a second press restarts the chain, the fade goes on); the first step comes when the screen is black (ARC-UI-5434) and jumps the clock by exactly an hour; the
    // one-hour rest ends there and the screen fades back in. Until healed goes on step by step (200 ms apart) while the hero has hit-point damage and stops when it is gone; until morning stops at the hour 7 after the
    // number of steps the clock's hour says; the key toggles the window (a second open closes it); a refused open (the dead hero) leaves nothing. ARC_AREA_SLEEP_CAPTURE names a folder for screenshots of the window
    // (open, after the press, with the fade half way, at the end of a one-hour rest, black, and under the Esc menu) for the graphics report. The clock and the hero's damage stay where the rests leave them (the stage runs in its own process).
    private async Task RunAreaSleepSmokeAsync()
    {
        if (_areaSession is not { } session || session.QueryHero() is null || !SleepActive || session.QueryHeroLife() is null)
        { GD.Print("ARC-WORLD-1160 native-smoke sleep NONE map=" + _readyMapName + " (needs --hero and an area session)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-WORLD-1160 sleep smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_SLEEP_SMOKE_FAILED");
        }
        var capture = System.Environment.GetEnvironmentVariable("ARC_AREA_SLEEP_CAPTURE");
        async Task Frames(int count)
        {
            for (var i = 0; i < count; i++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            }
        }
        async Task Shot(string name)
        {
            if (string.IsNullOrWhiteSpace(capture)) return;
            await Frames(2);
            using var image = GetViewport().GetTexture().GetImage();
            Require(image.SavePng(System.IO.Path.Combine(capture, $"sleep-{name}.png")) == Error.Ok, "the capture " + name + " was written");
        }
        int HpDamage() => session.QueryHeroLife()!.Record.State.HitPointDamage;
        int FatigueDamage() => session.QueryHeroLife()!.Record.State.FatigueDamage;
        long Now() => session.QueryClockSnapshot().GameTimestampMs;
        int Hour() => session.QueryClockSnapshot().Hour;
        var host = 90_000_000L;
        void Tick(long at) { host = at; TickSleepForSelfTest(at); }
        void Wound(int hitPoints, int fatigue)
        {
            var wounded = session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new LifeDamage { HitPoints = hitPoints, Fatigue = fatigue });
            Require(wounded.Disposition != GameSessionDisposition.Rejected && HpDamage() >= hitPoints && session.QueryHeroLife()!.Status.IsDead == false, $"the hero is wounded: {wounded.Disposition} {wounded.Failure} damage {HpDamage()}");
        }
        // Steps the host clock 50 ms at a time until the window closes (at most `limit` ticks); the log counts the steps that ran.
        int RunUntilClosed(int limit)
        {
            var steps = _restLog.Count;
            for (var i = 0; i < limit && SleepOpenForSelfTest; i++) Tick(host + 50);
            Require(!SleepOpenForSelfTest, $"the rest ended within {limit} ticks (log {string.Join(" | ", _restLog.TakeLast(6))})");
            return _restLog.Count - steps;
        }

        Tick(host);
        Require(!SleepOpenForSelfTest, "no sleep window before the key");
        // ARC-UI-1363: the window's art reads in the background; the window is drawn in the original's look once it has.
        for (long until = 0; !SleepArtReadyForSelfTest && SmokeWaiting(ref until);) await Frames(1);
        Require(SleepArtReadyForSelfTest, "the window's art (565, 293, font 229) read from the game folder");
        // ARC-UI-5434: the bars play, as in the game, so the cover is checked over them; the diagnostic text stays out of the captures.
        var simulatedBars = _gameBarForSelfTest; _gameBarForSelfTest = true; _hud!.Visible = false;
        for (long until = 0; _gameBarPanel is not { Visible: true } && SmokeWaiting(ref until);) await Frames(1);
        Require(_gameBarPanel is { Visible: true }, "the bars show");
        await Shot("before");
        var heroBefore = session.QueryHeroLife()!.Record.State;

        // ---- the open decision: the ground window, eight labelled buttons ----
        Wound(6, 9);
        OpenSleepForSelfTest();
        if (!SleepOpenForSelfTest) { GD.Print($"ARC-WORLD-1160 native-smoke sleep NONE map={_readyMapName} (the open decision refused: {_sleepStatus ?? "no notice"})"); return; }
        // A sector with a town map that carries the wait marker (the Crash Site start) opens the wait window: seven buttons, no heal (SWB3); any other sector (the wilderness sector 1384,239) the ground window with eight.
        var wait = RestForSelfTest!.Wait; var buttons = wait ? 7 : 8;
        Require(SleepPanelForSelfTest is { } panel && panel.ButtonCountForSelfTest() == buttons, $"the {(wait ? "wait" : "ground")} window has {buttons} buttons (buttons={SleepPanelForSelfTest?.ButtonCountForSelfTest()})");
        Require(WindowPanelsMatchStack && _interfaceWindows.Stack.Current == Arcanum.World.InterfaceMode.Sleep, "the stack and the panel agree: mode 6 on top");
        Require(AreaSleepStatus().Contains("window open", StringComparison.Ordinal), "the status line says the window is open");
        var labels = Enumerable.Range(0, buttons).Select(i => SleepPanelForSelfTest!.ButtonTextForSelfTest(i)).ToArray();
        GD.Print($"ARC-WORLD-1160 sleep labels game-text={SleepTexts().FromGame} {string.Join(" | ", labels)}");
        Require(labels.All(label => label.Length > 0 && !label.StartsWith('[')), "every button has a label");
        // ARC-UI-1363 (SZ13, SWB6, SWB7): the window is the original's art 565 at (573, 42) of the 800 x 600 screen, with a button of art 293 and a line for each length.
        {
            Require(SleepPanelForSelfTest!.OriginalLook, "the window is drawn in the original's look (art 565), not as the plain panel");
            var view = SleepPanelForSelfTest._view;
            var size = GetViewport().GetVisibleRect().Size;
            var factor = AreaGameBarPanel.ScreenFactor(size);
            var rect = view.WindowRectForSelfTest();
            var windowAt = new Vector2(AreaGameBarPanel.ScreenLeft(size, factor) + AreaSleepLayout.ScreenX * factor, AreaSleepLayout.ScreenY * factor);
            Require(rect.Position.IsEqualApprox(windowAt) && rect.Size.X > 0 && rect.Size.Y > 0, $"the window stands at the original's place: {rect.Position} expected {windowAt}, size {rect.Size}");
            Require(view.RowCount == buttons, "every row has its line and a button");
            // A pointer over a button lights it (frame two steps on, GB4) and the others stay idle.
            view.HoverForSelfTest(1);
            var lit = AreaGameBarLayout.Frame(AreaBarButtonLook.Hovered, view.ButtonFramesForSelfTest());
            Require(view.FrameForSelfTest(1) == lit && view.FrameForSelfTest(2) == 0, $"the pointer lights its button (frame {view.FrameForSelfTest(1)}, expected {lit})");
            GD.Print($"ARC-UI-1363 sleep window rect={rect} factor={factor} buttons={buttons} button-frames={view.ButtonFramesForSelfTest()}");
            view.Buttons.Reset();
            // ARC-UI-1200: the opt-in window-art part (ARC_AREA_WINDOW_ART): the window art and the button art (every frame) draw as the mode under test says, at the window's own device scale.
            if (WindowArtSmokeRequested)
            {
                var found = view.TexturesForSelfTest([AreaSleepLayout.BackgroundArt, AreaSleepLayout.ButtonArt]);
                await WindowArtSmokeAsync("sleep", () => found.Select(pair => pair.Texture).ToArray(), found.Select(pair => pair.Art).ToArray(), () => view.ArtSet); // the bars' whole factor steps to 2 only from 1200 high
                await Frames(3);
                Require(SleepOpenForSelfTest, "the window stays open through the window-art part");
            }
        }
        await Shot("open");
        // A second open (the key S) closes it, a third opens it again.
        OpenSleepForSelfTest();
        Require(!SleepOpenForSelfTest && RestForSelfTest is null && WindowPanelsMatchStack, "a second open closes the window");
        OpenSleepForSelfTest();
        Require(SleepOpenForSelfTest, "and a third opens it again");

        // ---- one hour: the press, the black screen, the exact jump and the heal ----
        var timeBefore = Now(); var hpBefore = HpDamage(); var fatigueBefore = FatigueDamage();
        Tick(host + 1_000);
        var pressedAt = host;
        // ARC-UI-1363: the press is a click on the first button of the original-look window (the pointer moves on, presses and releases there: sounds 3000 then 3001).
        var sounds = SleepPanelForSelfTest!._view.SoundsForSelfTest;
        sounds.Clear();
        if (SleepPanelForSelfTest.OriginalLook)
        {
            SleepPanelForSelfTest._view.ClickForSelfTest(0);
            Require(sounds.SequenceEqual([AreaGameBarLayout.PressSound, AreaGameBarLayout.ReleaseSound]), "the click played the press and the release sounds: " + string.Join(",", sounds));
        }
        else SleepPressedForSelfTest(0);
        Require(RestForSelfTest is { Pressed: true, Code: 1 } && SleepOpenForSelfTest && SleepPanelForSelfTest!.IsOpen, "the press takes the code of one hour and the window stays (SWB8: the handler hides nothing; the second press below clicks a button again)");
        // ARC-UI-5434 (VJ8): the cover lies over the windows and the bars, and the first hour waits for the black screen.
        var cover = SleepPanelForSelfTest!;
        SyncAreaSleep();
        Require(cover._fadeLayer.Layer > cover.Layer && cover._fadeLayer.Layer > _gameBarPanel!.Layer, $"the cover (layer {cover._fadeLayer.Layer}) is over the window ({cover.Layer}) and the bars ({_gameBarPanel!.Layer})");
        Tick(pressedAt + AreaRestRun.FirstStepMs);
        await Shot("press");
        Tick(pressedAt + AreaRestFade.DurationMs / 2);
        Require(cover.FadeForSelfTest() == .5 && !_restHidesCursor, $"half black after a second ({cover.FadeForSelfTest()})");
        await Shot("half");
        Tick(pressedAt + AreaRestFade.DurationMs - 1);
        Require(Now() == timeBefore && RestLogForSelfTest.Count == 0, "no hour passes before the screen is black");
        Tick(pressedAt + AreaRestFade.DurationMs);
        Require(Now() == timeBefore + AreaRestRules.StepGameMs, $"the first step jumped the clock by exactly an hour ({Now() - timeBefore} ms)");
        Require(wait ? HpDamage() == hpBefore && FatigueDamage() <= fatigueBefore : HpDamage() < hpBefore && FatigueDamage() < fatigueBefore, $"the step {(wait ? "left the hit points alone in the wait window (the game's own fatigue recovery fires inside the jump)" : "healed the hero")}: hit-point damage {hpBefore} -> {HpDamage()}, fatigue {fatigueBefore} -> {FatigueDamage()}");
        Require(!SleepOpenForSelfTest && RestForSelfTest is null, "a one-hour rest ends at its first step and the window closes");
        Require(RestLogForSelfTest.Count == 1 && RestLogForSelfTest[0].EndsWith("end=Done", StringComparison.Ordinal), "one step, ended Done: " + string.Join(" | ", RestLogForSelfTest));
        await Shot("one-hour-end");
        Require(_sleepPanel!.FadeForSelfTest() == 1, "a one-hour rest ends in black and fades in from there");
        Tick(host + AreaRestFade.DurationMs + 100);
        Require(_sleepPanel!.FadeForSelfTest() == 0 && !_restFade.Visible(), "the screen is clear again after the fade-in");
        Report("one-hour", 1);

        // ---- until healed (the ground window only): a step every 200 ms while hit-point damage is left; the wait window has no such button ----
        var healedSteps = 0; var spellEnded = -1;
        if (wait)
        {
            OpenSleepForSelfTest();
            Tick(host + 10);
            SleepPressedForSelfTest(7);
            Require(RestForSelfTest is { Pressed: false }, "the wait window has no eighth button: a press on it does nothing");
            OpenSleepForSelfTest();
            Require(!SleepOpenForSelfTest, "the key closes it");
            Tick(host + AreaRestFade.DurationMs + 100);
        }
        else
        {
            Wound(10, 12);
            var damageBefore = HpDamage();
            OpenSleepForSelfTest();
            Require(SleepOpenForSelfTest, "the window opens again");
            Tick(host + 10);
            SleepPressedForSelfTest(7);
            Require(RestForSelfTest is { Code: AreaRestRules.UntilHealed }, "the last button is until healed");
            var timeHealed = Now(); var gaps = new List<long>(); var lastStep = -1L; var seen = 0;
            for (var i = 0; i < 4000 && SleepOpenForSelfTest; i++)
            {
                Tick(host + 10);
                if (_restLog.Count > seen) { seen = _restLog.Count; if (lastStep >= 0) gaps.Add(host - lastStep); lastStep = host; }
            }
            Require(!SleepOpenForSelfTest && HpDamage() == 0, $"until healed ended with no hit-point damage: {HpDamage()} (log {string.Join(" | ", RestLogForSelfTest.TakeLast(5))})");
            healedSteps = RestLogForSelfTest.Count;
            Require(healedSteps >= 1 && Now() == timeHealed + healedSteps * AreaRestRules.StepGameMs, $"{healedSteps} steps jumped {(Now() - timeHealed) / AreaRestRules.StepGameMs} hours");
            Require(gaps.All(gap => gap is >= AreaRestRun.StepGapMs and <= AreaRestRun.StepGapMs + 10), $"the steps came 200 ms apart: {string.Join(",", gaps)}");
            Require(RestLogForSelfTest.Take(healedSteps - 1).All(entry => entry.Contains("damage=True", StringComparison.Ordinal)), "every step but the last still had damage");
            GD.Print($"ARC-WORLD-1160 sleep until-healed damage {damageBefore} -> 0 in {healedSteps} steps");
            Report("until-healed", healedSteps);
            Tick(host + AreaRestFade.DurationMs + 100);
        }

        // ---- ARC-WORLD-5400 (0x45B370, ledger VH16): the hour's poison tick fires after the heal and the end tests, in the frame of the step ----
        if (!wait)
        {
            if (HpDamage() == 0) Wound(1, 0);
            Require(session.SetPoisonLevel(session.Version, SessionLifeTarget.Hero, 600).Disposition == GameSessionDisposition.Changed, "the hero is poisoned");
            var poisonedDamage = HpDamage();
            OpenSleepForSelfTest();
            Tick(host + 10);
            SleepPressedForSelfTest(7);
            RunUntilClosed(400);
            var restLeft = HpDamage();
            Require(RestLogForSelfTest[^1].Contains("damage=False", StringComparison.Ordinal) && restLeft > 0, $"until healed ended with no damage and the hour's tick hurt the hero after it (damage {restLeft}, {RestLogForSelfTest[^1]})");
            session.SetPoisonLevel(session.Version, SessionLifeTarget.Hero, 0);
            Tick(host + AreaRestFade.DurationMs + 100);
            GD.Print($"ARC-WORLD-5400 sleep poison-after-heal PASS damage {poisonedDamage} -> 0 -> {restLeft}");
        }

        // ---- until morning: stops at the hour 7 ----
        OpenSleepForSelfTest();
        Require(SleepOpenForSelfTest, "the window opens for the last rests");
        Tick(host + 10);
        var hourBefore = Hour(); var expected = (AreaRestRules.MorningHour - hourBefore + 24) % 24; if (expected == 0) expected = 24;
        var morningStart = Now();
        SleepPressedForSelfTest(5);
        Require(RestForSelfTest is { Code: AreaRestRules.UntilMorning }, "the sixth button is until morning");
        var morningSteps = RunUntilClosed(4000);
        Require(Hour() == AreaRestRules.MorningHour && morningSteps == expected && Now() == morningStart + expected * AreaRestRules.StepGameMs,
            $"until morning from hour {hourBefore}: {morningSteps} steps (expected {expected}), hour {Hour()}");
        Report("until-morning", morningSteps);
        Tick(host + AreaRestFade.DurationMs + 100);

        // ---- ARC-MAGIC-1161 (0x57B710 -> 0x457450, ledger UE6): the press ends the sleeper's maintained spells; opening the window does not ----
        if (SpellCasterNow() is not null && _spellRecords is { Length: > 0 } && StartMaintainedSpellForSmoke(session, SessionSpellCaster.Hero) is { } heroSpell)
        {
            Tick(host + AreaRestFade.DurationMs + 100);
            OpenSleepForSelfTest();
            Require(SleepOpenForSelfTest, "the window opens for the spell ending");
            Tick(host + 10);
            Require(session.QuerySpellRuns()[heroSpell.Run] is not null && session.QueryMaintainBar().SlotOf(heroSpell.Run) is not null, "the maintained spell still runs while the window is open (only the press ends it)");
            SleepPressedForSelfTest(0);
            // The ending is queued by the press and told by the next frame pass of the cast host (as the world-map start's); the frame's pass here is the viewer's own, run before the first step is due.
            for (long until = 0; session.QuerySpellRuns()[heroSpell.Run] is not null && SmokeWaiting(ref until);) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); TickAreaClock((long)Time.GetTicksMsec()); }
            Require(RestLogForSelfTest.Count == 0 && RestForSelfTest is { Pressed: true }, "no rest step ran yet: the ending is the press's, not the hour jump's");
            Require(session.QuerySpellRuns()[heroSpell.Run] is null && session.QueryMaintainBar().SlotOf(heroSpell.Run) is null,
                $"the press ended the sleeper's maintained spell {heroSpell.Spell.Data.Number} (run {heroSpell.Run}: {session.QuerySpellRuns()[heroSpell.Run]?.Action.ToString() ?? "gone"})");
            RunUntilClosed(100);
            Tick(host + AreaRestFade.DurationMs + 100);
            spellEnded = heroSpell.Spell.Data.Number;
            GD.Print($"ARC-MAGIC-1161 native-smoke sleep-demaintain PASS spell={spellEnded} wait={wait}");
        }
        else GD.Print("ARC-MAGIC-1161 native-smoke sleep-demaintain NONE (no cast host or no maintainable spell on this map)");

        // ---- issue #1511 (SWB8, 0x57B710 hides nothing): a second press during the rest restarts the chain with the new length; the fade does not restart ----
        OpenSleepForSelfTest();
        Tick(host + 10);
        SleepPressedForSelfTest(4);
        Require(SleepOpenForSelfTest && _restDark && RestForSelfTest is { Code: 24 } && RestPressesForSelfTest == 1, "a 24-hour rest is under way and the screen is dark");
        var firstPressAt = host;
        Tick(host + 50);
        Tick(host + 150);
        // ARC-UI-5434: a second press during the fade-out still waits for the black screen, and does not restart the fade.
        SleepPressedForSelfTest(4);
        Require(RestPressesForSelfTest == 2 && RestForSelfTest is { Code: 24 } && RestForSelfTest.DueMs == firstPressAt + AreaRestFade.DurationMs, $"a second press during the fade waits for its end (due {RestForSelfTest?.DueMs}, first press {firstPressAt})");
        Tick(host + 49);
        var fadeSteps = (int)((host - firstPressAt) * AreaRestFade.Steps / AreaRestFade.DurationMs);
        Require(fadeSteps > 0 && Math.Abs(_sleepPanel!.FadeForSelfTest() - fadeSteps / (double)AreaRestFade.Steps) < 1e-6, $"the fade goes on from the first press ({_sleepPanel!.FadeForSelfTest()}, expected step {fadeSteps} of {AreaRestFade.Steps}): the second press did not restart it");
        Tick(firstPressAt + AreaRestFade.DurationMs);
        var stepsBefore = RestLogForSelfTest.Count;
        Require(stepsBefore == 1 && RestForSelfTest is { Code: 23, Pending: true } && _sleepPanel!.FadeForSelfTest() == 1, $"one hour of the 24 ran under the black screen, the next step waits ({string.Join(" | ", RestLogForSelfTest)})");
        Tick(host + 20);
        // The press is a click on a button of the still-open window under the cover (the plain panel's button: the press itself).
        if (SleepPanelForSelfTest!.OriginalLook) SleepPanelForSelfTest._view.ClickForSelfTest(1); else SleepPressedForSelfTest(1);
        Require(RestPressesForSelfTest == 3 && RestForSelfTest is { Pressed: true, Code: 2, Pending: true } && RestForSelfTest.DueMs == host + AreaRestRun.FirstStepMs, $"a press under the black screen restarts the chain: code 2, a first step 50 ms later (code {RestForSelfTest?.Code}, due {RestForSelfTest?.DueMs}, host {host})");
        Require(SleepOpenForSelfTest && _restDark && _sleepPanel!._view.RowCount == buttons, "the window and its buttons stay");
        Tick(host + 49);
        Require(RestLogForSelfTest.Count == stepsBefore && _sleepPanel!.FadeForSelfTest() == 1, "no step before the new first step is due; the screen stays black");
        Tick(host + 1);
        Require(RestLogForSelfTest.Count == stepsBefore + 1 && RestForSelfTest is { Code: 1 }, "the first step of the new chain ran 50 ms after the second press");
        Tick(host + AreaRestRun.StepGapMs);
        Require(!SleepOpenForSelfTest && RestLogForSelfTest.Count == stepsBefore + 2, "the 2-hour chain ended after two hours and the window closed");
        GD.Print($"ARC-UI-1511 sleep second press restarted the chain presses=3 steps={RestLogForSelfTest.Count}");
        Tick(host + AreaRestFade.DurationMs + 100);

        // ---- issue #1548 (SWB11, SWB12): another window's key (and any other leave of the sleep mode) ends the running rest as the close does ----
        {
            var focused = _worldFocused; _worldFocused = true;
            try
            {
                var opened = 0;
                foreach (var (code, window) in new[] { (Godot.Key.L, "logbook"), (Godot.Key.C, "sheet"), (Godot.Key.I, "inventory"), (Godot.Key.T, "schematics") })
                {
                    OpenSleepForSelfTest();
                    Tick(host + 10);
                    SleepPressedForSelfTest(4);
                    Require(SleepOpenForSelfTest && _restDark && RestForSelfTest is { Pending: true }, $"{window}: a 24-hour rest is under way before the key");
                    Tick(host + 60);
                    var restSteps = RestLogForSelfTest.Count;
                    Tick(host + 10);
                    var handled = HandleGlobalKeyOverInterface(new InputEventKey { Keycode = code, PhysicalKeycode = code, Pressed = true });
                    Require(handled, $"{window}: the key is routed over the open window");
                    if (SleepOpenForSelfTest)
                    {
                        // The window is not available on this map (its opener did not take the key): the key left the rest alone, which is the refusal's contract.
                        GD.Print($"ARC-UI-1548 sleep other-window key {window} NONE (the window did not open)");
                        EndSleep(); Tick(host + AreaRestFade.DurationMs + 100);
                        continue;
                    }
                    opened++;
                    Require(RestForSelfTest is null && !_restDark && _restBed is null && _restPresses == 0, $"{window}: the key ended the rest (rest {RestForSelfTest?.Code}, dark {_restDark})");
                    Require(_bedOccupancy.BedOf(AreaScriptHost.PcCode) is null, $"{window}: the hero is out of his bed");
                    Tick(host + 5_000);
                    Require(RestLogForSelfTest.Count == restSteps, $"{window}: no step after the key ({restSteps} -> {RestLogForSelfTest.Count})");
                    Require(WindowPanelsMatchStack && !_sleepPanel!.IsOpen && _sleepPanel.FadeForSelfTest() == 0, $"{window}: the stack and the panels agree and the cover is clear after the fade-in");
                    CloseOtherInterfaceWindows(); Tick(host + AreaRestFade.DurationMs + 100);
                }
                // The leave of the mode by any path other than EndSleep (a direct pop of mode 6) ends the rest too.
                OpenSleepForSelfTest();
                Tick(host + 10);
                SleepPressedForSelfTest(4);
                Require(SleepOpenForSelfTest && _restDark && RestForSelfTest is not null, "a 24-hour rest is under way before the direct pop");
                CloseWindowMode(Arcanum.World.InterfaceMode.Sleep);
                Require(!SleepOpenForSelfTest && RestForSelfTest is null && !_restDark && _restBed is null && WindowPanelsMatchStack, "the stack's own close of the sleep mode ended the rest, the fade and the bed");
                var logged = RestLogForSelfTest.Count;
                Tick(host + 5_000);
                Require(RestLogForSelfTest.Count == logged, "no step after the stack's close");
                Tick(host + AreaRestFade.DurationMs + 100);
                GD.Print($"ARC-UI-1548 sleep other-window close PASS windows={opened}");
            }
            finally { _worldFocused = focused; }
        }

        // ---- a replaced session closes the window and clears the cover ----
        OpenSleepForSelfTest();
        Tick(host + 10);
        SleepPressedForSelfTest(4);
        Require(SleepOpenForSelfTest && _restDark, "a 24-hour rest is under way and the screen is dark");
        for (var i = 0; i < 44; i++) Tick(host + 50);
        Require(SleepOpenForSelfTest && _sleepPanel!.FadeForSelfTest() == 1, $"after 2.2 s the cover is black ({_sleepPanel!.FadeForSelfTest()}) and the rest goes on");
        // ARC-UI-5434: the pointer goes with the black screen; the Esc menu stands above the cover and brings it back.
        SyncAreaSleep();
        Require(_restHidesCursor, "the pointer is gone under the black cover");
        await Shot("dark");
        // The drawn frame itself: whatever layer a part of the interface is on, nothing shows through the cover (the gauges are on a layer of their own above the bars).
        Require(_heroGauges is { Visible: true }, "the gauges show under the cover");
        if (DisplayServer.GetName() != "headless")
        {
            await Frames(2);
            using var black = GetViewport().GetTexture().GetImage();
            var lit = 0; Vector2I? first = null;
            for (var y = 0; y < black.GetHeight(); y += 3)
                for (var x = 0; x < black.GetWidth(); x += 3)
                    if (black.GetPixel(x, y) is var pixel && pixel.R + pixel.G + pixel.B > .02f) { lit++; first ??= new(x, y); }
            Require(lit == 0, $"the whole screen is black: {lit} lit samples, the first at {first}");
        }
        // A save's preview (F7) is taken without the cover.
        using (HideRestCoverForCapture()) Require(!_sleepPanel!._fadeLayer.Visible, "the capture of a save's preview hides the cover");
        Require(_sleepPanel!._fadeLayer.Visible && _sleepPanel.Cover == 1, "and the cover is back after it");
        OpenMainMenu(AreaMainMenuTexts.Project("smoke"));
        SyncAreaSleep();
        Require(MainMenuOpen && _sleepPanel!._fadeLayer.Layer < _mainMenuPanel!.Layer && _sleepPanel.Layer < _sleepPanel._fadeLayer.Layer && !_restHidesCursor && SleepOpenForSelfTest,
            $"the menu (layer {_mainMenuPanel?.Layer}) is above the cover ({_sleepPanel!._fadeLayer.Layer}) and the window ({_sleepPanel.Layer}), and the pointer is back");
        await Shot("menu");
        EndMainMenu("smoke: over the rest");
        SyncAreaSleep();
        Require(_sleepPanel!._fadeLayer.Layer > _gameBarPanel!.Layer && _restHidesCursor && SleepOpenForSelfTest, "without the menu the cover is over everything again and the rest goes on");
        GD.Print("ARC-UI-5434 sleep cover PASS");
        _restSession = null;
        SyncAreaSleep();
        Require(!SleepOpenForSelfTest && !_restDark && _sleepPanel!.FadeForSelfTest() == 0, "a session that is no longer the shown one closes the window at once and clears the fade");
        Require(!_restHidesCursor, "and brings the pointer back");
        Require(WindowPanelsMatchStack, "the stack and the panels agree at the end");
        _gameBarForSelfTest = simulatedBars; _hud!.Visible = true;

        GD.Print("ARC-WORLD-1160 native-smoke sleep PASS " + System.Text.Json.JsonSerializer.Serialize(new
        {
            Map = _readyMapName, Wait = wait, Labels = labels, HeroDamageBefore = new { heroBefore.HitPointDamage, heroBefore.FatigueDamage }, UntilHealedSteps = healedSteps, UntilMorningSteps = morningSteps, SpellEnded = spellEnded, GameText = SleepTexts().FromGame,
        }));

        void Report(string what, int steps) => GD.Print($"ARC-WORLD-1160 sleep rest={what} steps={steps} hour={Hour()} hp-damage={HpDamage()} fatigue-damage={FatigueDamage()}");
    }
}
