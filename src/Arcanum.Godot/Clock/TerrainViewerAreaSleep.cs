using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-WORLD-1160 (E3-a): the sleep and wait window (interface mode 6) in crash-site-area map mode. The key S and the bar's Sleep button run the original's open decision (0x57B180, ledger SWB1-SWB4, AreaRestRules.Decide):
// nothing for a dead hero, a close for an open window (the key toggles), a message for an unconscious hero, for a town-map sector without the wait marker (townmap.mes, whose entry carries it: waiting only, no heal) and for a hero in
// combat mode that is engaged with him or his party; otherwise the hero leaves combat mode and the window opens. A press on a length (the original's table: 1, 2, 4, 8, 24 hours, until 07:00, until 20:00, until healed) runs script event
// 29 on the hero's followers, fades the screen out and switches the hourly light apply off once (SWB11), and starts the chain of steps (AreaRestRun: the first 50 ms later, each next 200 ms of real time after the one before): a step jumps the game
// clock by an hour (the jump fires the game's due events late, once), heals the hero and his followers (the wait window heals nothing) and tests the end (AreaRestRules.AfterStep); the end, a second S, another window or a changed session
// stop it (the light is applied at once and the screen fades in, 0x57BA70). Nothing in the window reads damage or hostile arrivals (SWB13). The window is not a pause: only the Esc menu pauses, and the steps go on behind it (TL27).
// ARC-WORLD-1162 (E3-d): a click on a bed (scenery of art type 4, sub-type 0x16; the use goal 38's act node, 0x428A10) calls the same decision with the bed (SWB1): no town-map test (a bed is usable in a town), never the wait window,
// the combat-mode exit as before, then the bed's use script on attachment point 1 with the hero as triggerer: the answer "run default" (and a bed with no script) refuses with message 8 (the hero has already left combat mode),
// an occupied bed refuses with message 10, otherwise the hero is the occupant and the window opens with the heal of kind 2 (twice the ground's); the close empties the bed (SWB5, SWB12, SWB15, SWB16).
// Not modelled: the sleeper's sleeping flag and hidden drawing, the bed's occupied frame and the tile shift of a sleeper on the bed's tile (SWB15, SWB16), the random encounter that closes the window (the encounter event is the world journey's E2-c), the maintained-spell ending of the sleeper (UE6, ARC-MAGIC-... #1161) and the original's window art.
public partial class TerrainViewerApp
{
    private protected AreaSleepPanel? _sleepPanel;
    private protected string? _sleepStatus;
    private Task<AreaRestTexts>? _sleepTextsTask;
    private string? _sleepTextsModule;
    private AreaRestTexts? _sleepTexts;
    // ARC-UI-1363: the original's window art (565, 293 and the font 229), read once for a module in the background.
    private protected Task<AreaSleepContent>? _sleepArtTask;
    private AreaSleepContent? _sleepArt;
    // ARC-DEV-4424: the order of work (open, press, hour steps, stop) is AreaRestFlow in Arcanum.World; this class is its live side. The chain, the session it opened in, the bed,
    // the once-per-rest dark flag, the presses, the fade and the step log are the flow's; the names below read them for the window, the status line and the native observation.
    private AreaRestFlow? _restFlow;
    private protected AreaRestFlow RestFlow => _restFlow ??= new(new RestLive(this), _bedOccupancy);
    private protected AreaRestRun? _rest => _restFlow?.Run;
    private protected object? _restSession { get => _restFlow?.Session; set => RestFlow.Session = value; }
    // ARC-WORLD-1162: who lies in which bed of the shown map (the hero only, while his window is open) and the bed of the open window.
    private protected readonly AreaBedOccupancy _bedOccupancy = new();
    private protected AreaObjectKey? _restBed => _restFlow?.Bed;
    private protected AreaRestFade _restFade => RestFlow.Fade;
    private protected bool _restDark => _restFlow?.Dark == true;
    private protected int _restPresses => _restFlow?.Presses ?? 0;
    private protected long _clockHostMs;
    private protected IReadOnlyList<string> _restLog => RestFlow.Log;
    private protected bool SleepOpen => WindowOpen(InterfaceMode.Sleep);
    private protected bool SleepActive => _areaSession is not null && _readyMode == TerrainViewerMode.Area;

    /// <summary>Starts loading the window's texts for this module once; a reload, the cave or a map transfer reuses them.</summary>
    private void BindAreaSleep(TerrainViewerArguments arguments)
    {
        if (_sleepTextsModule == arguments.ModulePath) return;
        _sleepTextsModule = arguments.ModulePath; _sleepTexts = null;
        _sleepArt = null; _sleepPanel?.ClearArt();
        var module = arguments.ModulePath;
        _sleepTextsTask = SelfTestBootstrap || module is null ? null : Task.Run(() => AreaRestTexts.Load(module));
        _sleepArtTask = SelfTestBootstrap || module is null ? Task.FromResult(AreaSleepContent.Empty("self-test: no game folder")) : Task.Run(() => AreaSleepContent.Load(module));
    }

    /// <summary>ARC-UI-1363: gives the panel the original's art once it has read (the next opening is drawn in the original's look); a window opened before that, or with art that did not read, is the plain panel.</summary>
    private void AdoptSleepArt()
    {
        if (_sleepPanel is null) return;
        if (_sleepArt is null && _sleepArtTask is { IsCompleted: true } task)
        {
            _sleepArt = task.IsCompletedSuccessfully ? task.Result : AreaSleepContent.Empty("load threw " + (task.Exception?.GetBaseException().GetType().Name ?? "cancelled"));
            GD.Print($"ARC-UI-1363 sleep window art ready={_sleepArt.Ready} {_sleepArt.Detail}");
        }
        if (_sleepArt is not { Ready: true } content || _sleepPanel.ArtSet) return;
        var frames = AreaSleepLayout.ArtNumbers.Where(number => number != AreaSleepLayout.FontArt)
            .ToDictionary(number => number, number => content.Art[number].Frames.Select(frame => (Texture2D)InterfaceHd.Texture(frame, premultipliedAlpha: true)).ToArray());
        _sleepPanel.SetArt(frames, new AreaArtFontFace(content.Art[AreaSleepLayout.FontArt].Frames));
    }

    private protected AreaRestTexts SleepTexts()
    {
        if (_sleepTexts is null && _sleepTextsTask is { IsCompleted: true } task)
        {
            _sleepTexts = task.IsCompletedSuccessfully ? task.Result : AreaRestTexts.Project("load threw " + (task.Exception?.GetBaseException().GetType().Name ?? "cancelled"));
            _sleepTextsTask = null;
            GD.Print($"ARC-WORLD-1160 sleep texts {_sleepTexts.Detail}");
        }
        return _sleepTexts ?? AreaRestTexts.Project(_sleepTextsTask is null ? "no game folder" : "still loading");
    }

    /// <summary>The town map the open decision reads (SWB3): the hero's sector's town-map number, and whether its <c>townmap.mes</c> entry carries the wait marker (the wait table).</summary>
    private AreaRestTownMap RestTownMap()
    {
        var number = PcTownMapNumber();
        if (number <= 0) return AreaRestTownMap.None;
        var entry = AdoptTownMapSource()?.Table.Find(number);
        GD.Print($"ARC-WORLD-1160 town map {number} entry={(entry is null ? "none" : entry.Name)} wait={entry?.Whole.ToString() ?? "unknown (the town-map files are not open)"}");
        return entry is { Whole: true } ? AreaRestTownMap.WaitAllowed : AreaRestTownMap.WaitRefused;
    }

    // The exit gate's facts (0x4B3D90): the attack the hero is playing and the NPCs near him that fight him or his party. Every caller of the gate passes them: the rest window, the R key, the right release and the dialog start (ARC-COMBAT-1935).
    private SessionCombatExit CombatExitFacts() => new()
    {
        AttemptingAttack = AttackPlaying,
        Threats = _aiHost is { } ai && ReferenceEquals(ai.Session, _areaSession) ? ai.CombatThreats() : [],
    };

    private AreaRestFacts RestFacts(SessionCombatExit exit, bool bed)
    {
        var (dead, unconscious) = HeroDownState();
        var inCombat = HeroInCombatMode;
        // A call with a bed skips the town-map test (SWB3).
        return new(dead, SleepOpen, unconscious, bed || dead || SleepOpen || unconscious ? AreaRestTownMap.None : RestTownMap(), inCombat,
            !inCombat || _areaSession!.QueryCanExitCombatMode(exit), bed);
    }

    /// <summary>The S key, the bar's Sleep button and (ARC-WORLD-1162) a click on a bed: <see cref="AreaRestFlow.Open"/>. <paramref name="bed"/> is the used bed or none.</summary>
    private protected void OpenSleep(AreaObjectKey? bed = null) => RestFlow.Open(bed);

    /// <summary>
    /// ARC-WORLD-1162 (SWB5, 0x441980): the bed's use script with the hero as triggerer. Null when the hero goes on to the seat; otherwise the refusal: the message 8 of the answer 1 (the run-default end and a bed with no script), or the detail
    /// of a run the host does not model (no message of the original's says that, the status line does).
    /// </summary>
    private AreaBedRefusal? BedScriptAnswer(GameSessionOwner session, AreaObjectKey bed)
    {
        if (_readyArea is not { } area || UseScriptHost(area.Snapshot) is not { } host || UseObjectRow(bed) is not { } row) return new(null, "no script host for the shown map");
        var run = host.RunBed(row, session.Rules.Scripts);
        Trapped(Awarded(host, run.Use));
        foreach (var entry in ScriptLineEntries(run.Use.Printed)) PostMessage(entry, "bed script line");
        GD.Print($"ARC-WORLD-1162 bed script bed={AreaUseScriptHost.EntityId(row)} answer={run.Answer} outcome={run.Use.Outcome} script={run.Use.Run?.Script} detail={run.Use.Detail}");
        return run.Answer switch
        {
            AreaBedAnswer.RunDefault => new(AreaRestRules.BedScriptRefusal(true), null),
            AreaBedAnswer.SkipDefault => null,
            _ => new(null, "the bed's script is not modelled: " + run.Use.Detail),
        };
    }

    private void BedStatus(string detail)
    {
        _sleepStatus = detail;
        RefreshAreaStatus();
    }

    /// <summary>ARC-WORLD-1162: the use of a bed (the use goal's act, 0x428A10): the use rule's range and access test, then the rest hook with the bed (<see cref="OpenSleep"/>).</summary>
    private protected void ApplyBedUse(AreaObjectKey bed, AreaStepCell actor)
    {
        var transfers = _mapTransfers!;
        var row = transfers.Object(bed);
        var check = AreaUseRule.Check(transfers.Map, bed, new(row.WorldX!.Value, row.WorldY!.Value), actor);
        GD.Print($"ARC-WORLD-1162 bed use outcome={check.Outcome} distance={check.Distance}");
        if (check.Outcome != AreaUseOutcome.Accepted) { _areaUseStatus = check.Outcome == AreaUseOutcome.TooFar ? $"too far: {check.Distance} cells (use range {AreaUseRule.UseRange})" : $"bed use refused: {check.Outcome} {check.Reason}"; RefreshAreaStatus(); return; }
        StopWorldRoute("ROUTE_REPLACED_BY_USE");
        OpenSleep(bed);
    }

    private void SleepNotice(int message)
    {
        var text = SleepTexts().Text(message);
        _sleepStatus = text;
        PostMessage(AreaMessageEntry.Text(AreaMessageKind.Message, text), "sleep refusal");
        RefreshAreaStatus();
    }

    /// <summary>A left click on a length (SWB8): <see cref="AreaRestFlow.Press"/>.</summary>
    private protected void SleepPressed(int button) => RestFlow.Press(button);

    // SWB8 (0x57BAC0): script event 29, leader sleeping, on every direct follower of the sleeper, the hero as the triggerer; its answer decides nothing.
    private void RunLeaderSleeping(GameSessionOwner session)
    {
        if (_readyArea is not { } area || UseScriptHost(area.Snapshot) is not { } host) return;
        foreach (var follower in session.QueryParty().Followers)
        {
            var ran = EventRun(host, host.RunLeaderSleeping(follower.Entity, session.Rules.Scripts));
            if (ran.Run is not null) GD.Print($"ARC-WORLD-1160 leader-sleeping follower={follower.Entity} outcome={ran.Outcome} run={ran.Run.Outcome} detail={ran.Detail}");
        }
    }

    /// <summary>The game's jump of an hour (SWB9, step a): the clock moves, <paramref name="step"/> heals and tests the end, then the due events fire once and late (ARC-WORLD-5400). The ambient light is not applied
    /// while the rest is dark (SWB11: it is switched off until the stop).</summary>
    private void RestJump(long gameMs, Action step)
    {
        if (_areaAmbient is { } driver)
        {
            // The stop applied the light before the events; one of them that moved the hour on (a script's time action) applies it again.
            if (driver.AdvanceMilliseconds(gameMs, AmbientSector(), step) && !_restDark && ReferenceEquals(_areaAmbient, driver)) ApplyRestLight();
            LogAreaEvents(driver);
            return;
        }
        // A map drawn unlit has the frame driver of its session instead (a new driver's first frame admits nothing).
        if (_unlitFrame is null) TickUnlitFrame(_clockHostMs);
        if (_unlitFrame is not null && _unlitDriver.Of(_areaSession) is { } unlit) { unlit.Frame.Jump(gameMs, step); LogAreaEvents(unlit.Frame); }
    }

    private void ApplyRestLight()
    {
        if (_areaAmbient is null) return;
        PushAreaAmbient(); BindAreaAmbientPalette();
    }

    /// <summary>Per frame on the host clock (<see cref="TickAreaClock(long)"/>): <see cref="AreaRestFlow.Tick"/>.</summary>
    private protected void TickSleep(long hostMs) { _clockHostMs = hostMs; RestFlow.Tick(); }

    private void RetireRest() { _restFlow?.ResetCover(); EndSleep(); _sleepStatus = null; _sleepPanel?.SetFade(0); SyncRestCover(); }
    private protected void EndSleep() => RestFlow.End();

    /// <summary>Issue #1548 (SWB11, SWB12): the leave step of the sleep mode on the interface stack. Whoever leaves the mode hides the window and stops the rest.</summary>
    private void CloseSleepByStack()
    {
        _sleepPanel!.CloseView();
        RestFlow.Stop();
    }

    /// <summary>Per frame: the panel is placed; a replaced session closes the window (<see cref="AreaRestFlow.Sync"/>).</summary>
    private protected void SyncAreaSleep()
    {
        _sleepPanel?.PlaceView();
        _restFlow?.Sync();
        SyncRestCover();
    }

    // ARC-UI-5434: the cover hid the pointer (nothing else in the viewer changes the mouse mode).
    private protected bool _restHidesCursor;

    /// <summary>How far the rest's cover hides the picture under it (0 clear, 1 black); 0 under an open menu, which stands above the cover.</summary>
    private float RestCover => _sleepPanel is null || MenuOverRest ? 0 : _sleepPanel.Cover;

    private bool MenuOverRest => MainMenuOpen || SaveListOpen || PaletteOpen;

    /// <summary>ARC-UI-5434 (ledger VJ8, VJ9): the original's fade ramps the display's gamma, so it takes the bars, the rest window and the pointer with the game view; presses and keys go on. The pointer is the system's
    /// and cannot be dimmed: it goes when the cover is black and is back with the first step of the fade-in. PROJECT: the Esc menu, the save list and the palette stand above the cover.</summary>
    private void SyncRestCover()
    {
        _sleepPanel?.SetUnderMenu(MenuOverRest);
        var hide = RestCover >= 1 && !PanelOutsideStackOpen;
        if (hide == _restHidesCursor) return;
        _restHidesCursor = hide;
        Godot.Input.MouseMode = hide ? Godot.Input.MouseModeEnum.Hidden : Godot.Input.MouseModeEnum.Visible;
    }

    private sealed class RestLive(TerrainViewerApp app) : IAreaRestLive
    {
        public bool Active => app.SleepActive;
        public object? Session => app._areaSession;
        public bool WindowOpen => app.SleepOpen;
        public bool TownMapUnread => app.PcTownMapNumber() > 0 && app.AdoptTownMapSource() is null;
        public long NowMs => app._clockHostMs;
        public bool FrozenFrame => app.WorldFrozenFrame;

        public SessionCombatExit CombatExit() => app.CombatExitFacts();
        public AreaRestFacts Facts(SessionCombatExit exit, bool bed) => app.RestFacts(exit, bed);

        public bool TryLeaveCombatMode(SessionCombatExit exit)
        {
            var left = app._areaSession!.LeaveHeroCombatMode(app._areaSession.Version, app.CombatModeContext(), exit);
            if (!app.HeroInCombatMode) app.CancelAreaAttack("left combat mode");
            return left.Refusal != SessionCombatModeRefusal.UnderAttack;
        }

        public void Decided(AreaRestOpening opening, bool bed) =>
            GD.Print($"ARC-WORLD-1160 sleep open decision={opening.Outcome} wait={opening.Wait} message={opening.Message?.ToString() ?? "-"} leaves-combat={opening.LeavesCombatMode} bed={bed}");

        public AreaBedRefusal? BedScript(AreaObjectKey bed) => app.BedScriptAnswer(app._areaSession!, bed);
        public void Notice(int message) => app.SleepNotice(message);
        public void Status(string detail) => app.BedStatus(detail);

        public void TownMapNotReadYet()
        {
            app._sleepStatus = "sleep: the town-map files are not read yet";
            app.PostMessage(AreaMessageEntry.Text(AreaMessageKind.Message, app._sleepStatus), "sleep town map unknown");
            app.RefreshAreaStatus();
        }

        public void PrepareWindow()
        {
            if (app._sleepPanel is null)
            {
                app._sleepPanel = new AreaSleepPanel(); app.AddChild(app._sleepPanel);
                app._sleepPanel.ButtonPressed += app.SleepPressed;
                app._sleepPanel.SoundRequested += id => app.PlayBarSound(id, "sleep button");
            }
            app.AdoptSleepArt();
            app.CloseOtherInterfaceWindows();
            // A quick key held across the window must not act on its release afterwards (its press predates the window).
            app.QuarantineWorld(); app._quickKeys.Reset();
        }

        public bool OpenWindow(AreaRestRun run)
        {
            var texts = app.SleepTexts();
            var labels = Enumerable.Range(0, AreaRestRules.ButtonCount(run.Wait)).Select(i => texts.Label(i, run.Wait)).ToArray();
            return app.OpenWindowMode(InterfaceMode.Sleep, () => app._sleepPanel!.Open(labels, run.Wait), app.CloseSleepByStack);
        }

        public void Opened(AreaRestRun run, AreaObjectKey? bed)
        {
            app._sleepStatus = null;
            GD.Print($"ARC-WORLD-1160 sleep open wait={run.Wait} buttons={AreaRestRules.ButtonCount(run.Wait)} texts={(app.SleepTexts().FromGame ? "game" : "project")} bed={bed is not null}");
            app.RefreshReadyStatus();
        }

        public void CloseWindow() => app.CloseWindowMode(InterfaceMode.Sleep);
        public void LeaderSleeping() => app.RunLeaderSleeping(app._areaSession!);

        public bool EndMaintainedSpells()
        {
            var caster = app.SpellCasterNow();
            caster?.EndMaintainedSpells(SessionSpellCaster.Hero);
            return caster is not null;
        }

        public void PressedButton(int button, AreaRestRun run, bool spellsEnded)
        {
            GD.Print($"ARC-WORLD-1160 sleep press button={button} code={run.Code} wait={run.Wait} due={run.DueMs} maintained-spells-ended={spellsEnded} (ARC-MAGIC-1161)");
            app.RefreshReadyStatus();
        }

        public void Jump(long gameMs, Action beforeEvents) => app.RestJump(gameMs, beforeEvents);
        public AreaRestHealed Heal(object session, int kind, bool heal) =>
            AreaRestParty.Step((GameSessionOwner)session, app._aiHost is { } ai && ReferenceEquals(ai.Session, session) ? ai : null, kind, heal);

        public int Hour(object session) => ((GameSessionOwner)session).QueryClockSnapshot().Hour;

        public void Stepped(int code, int hour, AreaRestHealed healed, AreaRestEnd end) =>
            GD.Print($"ARC-WORLD-1160 sleep step code={code} hour={hour:00} healed={healed.Healed} hp-damage={healed.SleeperHasHitPointDamage} dead={healed.SleeperDead} end={end}");

        public void ApplyLight() => app.ApplyRestLight();

        public void SetFade(double alpha) => app._sleepPanel?.SetFade(alpha);
        public void RestStopped() => GD.Print("ARC-WORLD-1160 sleep closed");
        public void RestEnded() { app.QuarantineWorld(); app.RefreshReadyStatus(); }
    }

    /// <summary>The window's own keys: it takes none (the original's window has no key handler); a controller cancel closes it, as a project key.</summary>
    private void HandleSleepKey(InputEventKey key)
    {
        var routed = key.Keycode != Key.None ? key.Keycode : key.PhysicalKeycode;
        if (!key.Pressed || key.Echo) return;
        if (routed == Key.S && !CharacterKeySilenced(key, routed)) OpenSleep();
    }

    private void HandleSleepPulse(IntentFrame intent)
    {
        if (intent.Cancel) EndSleep();
        else if (intent.MenuPressedDirection != 0) _sleepPanel!.Navigate(intent.MenuPressedDirection);
        else if (intent.Confirm) _sleepPanel!.Confirm();
    }

    /// <summary>The original key S (both cases) of the in-game key filter opens the window (SWB1) while an area session exists. True when the key belongs to it.</summary>
    private bool RouteSleepKey(WorldKeyDecision decision)
    {
        if (!SleepActive || decision.Key != WorldKey.S) return false;
        if (!decision.Pressed || decision.Echo) return true;
        if (!_worldFocused || WorldModal || WorldUiFocus) { _sleepStatus = "S ignored: palette, dialog, window or UI focus owns input"; RefreshAreaStatus(); return true; }
        OpenSleep();
        return true;
    }

    private protected string AreaSleepStatus() => !SleepActive ? "" : SleepOpen ? $" | {(_rest?.Wait == true ? "wait" : "sleep")} window open: S closes" + (_rest is { Pressed: true } ? $", {_rest.Code} left" : "")
        : _sleepStatus is null ? "" : " | sleep: " + _sleepStatus;
}
