using System.Security.Cryptography;
using System.Text;
using Arcanum.Data.Hd;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-UI-006 acceptance (ARC-RENDER-013, "Gameplay never reads HD"): one scripted scenario
/// is replayed from the same quick save under Legacy, under HD and with switches before and in the
/// middle of every step (by the H key while the world owns input, by the setting while a dialog is
/// open). The Session snapshots must be byte-identical and every drawn item must keep its world
/// destination. The pack is a nearest 4× pack in a temporary directory outside the repository.</summary>
public partial class ViewerToolsApp
{
    private enum VisualScenarioPlan { Legacy, Hd, Switching }

    /// <summary>One scripted step; it calls its argument where a switching run toggles mid-step.</summary>
    private sealed record VisualScenarioStep(string Name, Func<Func<Task>, Task> Act);

    private sealed record VisualScenarioRun(string Snapshot, IReadOnlyList<string> Destinations, int HdDraws, int Switches, int Commits, int PendingSwitches);

    // Restores the saved start (F8 through the production key route), then runs the steps under the plan.
    private async Task<VisualScenarioRun> RunVisualScenarioAsync(VisualScenarioPlan plan, IReadOnlyList<VisualScenarioStep> steps)
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-UI-006 scenario: " + why); }
        var canvas = _canvas!;
        var start = plan == VisualScenarioPlan.Hd ? VisualProfile.Hd : VisualProfile.Legacy;
        RequestVisualProfile(start, "scenario-start"); // through the app, so the run's HD value follows (H toggles from it)
        await SettleVisualAsync();
        QuickKey(Key.F8);
        Require(_quickSaveStatus?.StartsWith("F8 quick loaded", StringComparison.Ordinal) == true, "F8 restored the start: " + _quickSaveStatus);
        var placed = _areaSession!.QueryActor();
        var map = AreaRuntimes()[placed.Map.RuntimeMap];
        AreaSmokePlace(map, map.Chart.ToChart(new Arcanum.Data.Traversal.AreaStepCell(placed.Cell.X, placed.Cell.Y)));
        await SettleVisualAsync();
        var commits = canvas.VisualCommits; var switches = 0; var hdDraws = 0; var pendingSwitches = 0;
        var destinations = new List<string>();
        async Task Toggle()
        {
            if (plan != VisualScenarioPlan.Switching) return;
            // A switch still pending from earlier in the step commits first, so every switch takes effect.
            if (canvas.PendingVisualProfile is not null) await SettleVisualAsync();
            // The production key while the world owns input; the setting's request while a dialog owns it.
            if (_worldFocused && !WorldModal && !WorldUiFocus) QuickKey(Key.H); else RequestVisualToggle("scenario");
            switches++;
            if (canvas.PendingVisualProfile is not null) pendingSwitches++;
            // One submission with the switch pending or just committed; the step goes on regardless.
            await NextFrameAsync();
        }
        foreach (var step in steps)
        {
            await Toggle();
            await step.Act(Toggle);
            await SettleVisualAsync();
            destinations.Add($"{step.Name}: {canvas.DrawnDestinationsForSelfTest()}");
            hdDraws += canvas.AreaHdStats.Hd;
        }
        return new(GameSessionSnapshotCodec.Encode(_areaSession!.Capture()), destinations, hdDraws, switches, (int)(canvas.VisualCommits - commits), pendingSwitches);
    }

    // Waits until no switch is pending and no visible frame is still decoding.
    private async Task SettleVisualAsync()
    {
        await NextFrameAsync();
        for (long until = 0; SmokeWaiting(ref until);)
        {
            await NextFrameAsync();
            if (_canvas!.PendingVisualProfile is null && (_canvas.HdSource?.PendingCount ?? 0) == 0 && _canvas.AreaHdStats[HdFallbackReason.Pending] == 0) return;
        }
        throw new InvalidOperationException("ARC-UI-006 scenario: the view never settled: " + _canvas!.HdStatusText());
    }

    private long _hdWalkHostMs;

    // Frames with the left stick held, then neutral frames until the actor (and any companion) settles.
    private void AreaSmokeWalk(Vec2 stick, int heldFrames)
    {
        // ARC-DEV-147: the stick is a held walk of the goal table, which the area clock steps (a second a frame here, as the frames' own time).
        _hdWalkHostMs = _hdWalkHostMs == 0 ? 38_000_000L : _hdWalkHostMs;
        for (var i = 0; i < heldFrames; i++)
        {
            _areaSmokeTime++;
            TickAreaClock(_hdWalkHostMs += 1000);
            WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(stick) }, .1, true, SimulationTime.At(_areaSmokeTime));
        }
        for (var i = 0; i < 400 && (_worldActor.Session!.State.Phase != MovementPhase.Settled
            || _areaCompanions?.Companions.Any(c => c.Grid.State.Phase != MovementPhase.Settled) == true); i++) AreaSmokeFrame();
    }

    /// <summary>Runs the scenario under Legacy twice (a control: the scenario itself is deterministic),
    /// under HD and with switches, and requires equal snapshots and drawn destinations. The quick save
    /// of the start goes to a temporary slot; the caller places the actor first.</summary>
    private async Task<string> AssertVisualInvarianceAsync(IReadOnlyList<VisualScenarioStep> steps, HdFrameSource source)
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-UI-006 invariance: " + why); }
        var canvas = _canvas!;
        var (profile, previousSource, budget) = (canvas.VisualProfile, canvas.HdSource, canvas.HdBudget);
        var previousGate = canvas.WorldSpritesFromPack;
        var directory = ViewerAutomatedStorage.TempFolder("arc-ui-006-save-");
        _saveLibraryForSelfTest = new(directory);
        try
        {
            canvas.WorldSpritesFromPack = true; // ARC-RENDER-2175: the toggle protocol is checked on the dormant sprite path (developer override)
            canvas.SetVisualProfile(VisualProfile.Legacy, source, HdDeviceBudget.Ceiling(source.Scale > 1 ? source.Scale : 4));
            QuickKey(Key.F7);
            Require(_quickSaveStatus?.StartsWith("F7 quick saved", StringComparison.Ordinal) == true, "F7 saved the start: " + _quickSaveStatus);
            var control = await RunVisualScenarioAsync(VisualScenarioPlan.Legacy, steps);
            var legacy = await RunVisualScenarioAsync(VisualScenarioPlan.Legacy, steps);
            Require(control.Snapshot == legacy.Snapshot && control.Destinations.SequenceEqual(legacy.Destinations), "the scenario is not deterministic under Legacy alone");
            var hd = await RunVisualScenarioAsync(VisualScenarioPlan.Hd, steps);
            // Switches start with no HD texture resident, so a switch to HD is still pending while its step goes on.
            using var fresh = new HdFrameSource(source.Pack);
            canvas.SetVisualProfile(VisualProfile.Legacy, fresh, canvas.HdBudget);
            var switching = await RunVisualScenarioAsync(VisualScenarioPlan.Switching, steps);
            Require(legacy.HdDraws == 0 && hd.HdDraws > 0, $"HD was drawn only under HD: legacy {legacy.HdDraws}, hd {hd.HdDraws}");
            Require(switching.Switches == 2 * steps.Count && switching.Commits > 0 && switching.PendingSwitches > 0,
                $"switches {switching.Switches}, commits {switching.Commits}, pending across a step {switching.PendingSwitches}");
            Require(hd.Snapshot == legacy.Snapshot, "the Session snapshot differs under HD");
            Require(switching.Snapshot == legacy.Snapshot, "the Session snapshot differs with switches");
            for (var i = 0; i < steps.Count; i++)
                Require(hd.Destinations[i] == legacy.Destinations[i] && switching.Destinations[i] == legacy.Destinations[i],
                    $"drawn destinations differ after {steps[i].Name}: legacy [{legacy.Destinations[i]}] hd [{hd.Destinations[i]}] switching [{switching.Destinations[i]}]");
            return $"steps={string.Join("/", steps.Select(s => s.Name))} snapshot={legacy.Snapshot.Length} chars sha256={Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(legacy.Snapshot)))[..16].ToLowerInvariant()} "
                + $"hd-draws={hd.HdDraws} switches={switching.Switches} commits={switching.Commits} pending-mid-step={switching.PendingSwitches} last-commit={canvas.LastVisualCommit}";
        }
        finally
        {
            _saveLibraryForSelfTest = null; _quickKeys.Reset();
            canvas.WorldSpritesFromPack = previousGate;
            canvas.SetVisualProfile(profile, previousSource, budget);
            SaveGameSettings(_gameSettings with { HdInterface = profile == VisualProfile.Hd }); // the run's value follows the canvas again
            System.IO.Directory.Delete(directory, recursive: true);
        }
    }

    // A nearest 4× pack of every character and object frame of the loaded maps and the actor (ARC-UI-039: with the hero bodies
    // read this run), in a temporary directory; returns its frame source (the caller disposes it and deletes the root).
    private HdFrameSource NearestPackSource(string root, IEnumerable<AreaLoadResult> areas, TerrainLoadResult result)
    {
        var frames = areas.SelectMany(area => area.Plan.Commands.Where(command => command.Identity is not null && command.ArtClass != 1).Select(command => command.Frame).Distinct()
                .Select(key => new HdNearestPack.Frame(HdFrameQueries.FromArea(key, area.Frames[key]), area.Frames[key].Rgba)))
            .GroupBy(frame => frame.Query).Select(group => group.First())
            .Concat(result.ActorTextures.Values.Concat(_heroBodies.Values.SelectMany(body => body.Textures.Values)).DistinctBy(texture => texture.Key)
                .Where(texture => texture.HdQuery is not null).Select(texture => new HdNearestPack.Frame(texture.HdQuery!, texture.Rgba)))
            .ToArray();
        var open = HdPack.Open(HdNearestPack.Write(System.IO.Path.Combine(root, "pack"), "ui006-nearest-4x", 4, frames));
        if (open.Status != HdPackOpenStatus.Opened) throw new InvalidOperationException("ARC-UI-006 pack " + open.Status);
        return new HdFrameSource(open.Pack);
    }

    /// <summary>Native smoke on the installed original (after the follow phase): talk to Virgil, walk,
    /// wait one game hour, enter the cave; under Legacy, HD and with switches.</summary>
    private async Task RunAreaVisualToggleSmokeAsync(TerrainLoadResult result)
    {
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime;
        // ARC-UI-3143: HD On is the Steamwoven layout now; this invariance check measures the whole-factor world and click geometry, so the layout is suspended for it (ARC-UI-2452).
        var (suspended, offered) = (SteamwovenHud.Suspended, _hdSwitchOffered); SteamwovenHud.Suspended = true; _hdSwitchOffered = true;
        _worldFocusSimulationForSelfTest = true;
        var root = ViewerAutomatedStorage.TempFolder("arc-ui-006-smoke-");
        HdFrameSource? source = null;
        try
        {
            _worldFocused = true; SelectSimulatedPadForSelfTest();
            if (_areaTransitions?.CurrentMap != 1 || _conversationHost is null || _areaAmbient is null || _caveLoad is null)
                throw new InvalidOperationException("ARC-UI-006 smoke: the exterior with dialog, lighting and the cave is required");
            source = NearestPackSource(root, [_exteriorArea!, _caveLoad.Area], result);
            var map = _areaTransitions.Current;
            var speaker = _conversationHost.Speakers.Single(s => AreaCompanionRoster.For(s) is not null);
            // Start next to Virgil where he stands now (an earlier phase may have moved him).
            var virgil = _areaCompanions?.Companions.SingleOrDefault()?.Grid.State.CommittedCell ?? map.Chart.ToChart(new(speaker.WorldX, speaker.WorldY));
            AreaSmokePlace(map, AreaSmokeStandable(map, virgil, 2));
            // ARC-UI-4869 (AC2): H over each window of the real game, Session snapshot and window state unchanged.
            AssertHTypesInTextField();
            var barter = SteamwovenBarter();
            var nativeCovered = await AssertHOverWindowsAsync(
            [
                ("inventory", () => OpenInventory(), () => InventoryOpen, EndInventory, () => $"{_inventoryStatus}"),
                ("character sheet", OpenSheet, () => SheetOpen, EndSheet, () => $"{SheetOpen}"),
                ("logbook", OpenLogbook, () => LogbookOpen, CloseLogbookByPlayer, () => $"{_logbookStatus}"),
                ("schematics", () => OpenSchematics(), () => SchematicsOpen, CloseSchematicsByPlayer, () => $"{_schematicsStatus}"),
                ("barter", () => { if (barter is not null) OpenBarterWindow(barter); }, () => BarterOpen, EndBarter, () => $"{BarterOpen}"),
                ("dialog", () => BeginConversation(speaker), () => ConversationOpen, EndConversation, () => _conversationPanel?.Conversation?.Phase.ToString() + "|" + _conversationPanel?.Conversation?.Options.Count),
                ("save list", () => OpenSaveList(AreaSaveListMode.Save), () => SaveListOpen, () => EndSaveList(), () => $"{_saveListStatus}"),
                ("main menu", () => OpenMainMenu(AreaMainMenuTexts.Project("smoke")), () => MainMenuOpen, () => EndMainMenu("H smoke"), () => $"{_mainMenu?.Window}|{_mainMenu?.Notice}"),
                ("options", () => { OpenMainMenu(AreaMainMenuTexts.Project("smoke")); MenuLetters("o"); }, () => MainMenuOpen && _mainMenu?.Window == AreaMenuWindow.Options, () => EndMainMenu("H smoke"), () => $"{_mainMenu?.Window}"),
                ("new character", () => { OpenMainMenu(AreaMainMenuTexts.Project("smoke")); MenuLetters("snn"); }, () => MainMenuOpen && _mainMenu?.Window == AreaMenuWindow.NewCharacter, () => EndMainMenu("H smoke"), () => $"{_mainMenu?.Window}|{_mainMenu?.Creation?.NameText()}"),
                ("character editor", () => { OpenMainMenu(AreaMainMenuTexts.Project("smoke")); MenuLetters("snn"); _mainMenuPanel!.NameClickForSelfTest(); MenuLetters("dain"); InputWorld(new InputEventKey { Keycode = Key.Enter, PhysicalKeycode = Key.Enter, Pressed = true }); InputWorld(new InputEventKey { Keycode = Key.Enter, PhysicalKeycode = Key.Enter, Pressed = false }); _mainMenuPanel.AcceptForSelfTest(); },
                    () => MainMenuOpen && _mainMenu?.Window == AreaMenuWindow.CharacterEditor && CharacterEditorShown, () => EndMainMenu("H smoke"), () => $"{_mainMenu?.Window}|{_mainMenu?.Creation?.NameText()}"),
            ], required: 11);
            // ARC-UI-4869 (AC3): while the hero's name is typed, H is the letter: no toggle, and the name takes it.
            OpenMainMenu(AreaMainMenuTexts.Project("smoke")); MenuLetters("snn"); _mainMenuPanel!.NameClickForSelfTest();
            var typingGeneration = _canvas!.VisualGeneration;
            static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-UI-4869: " + why); }
            Require(_mainMenu?.Creation is { TypingName: true }, "the name field is being typed in");
            PressH(); MenuLetters("h");
            Require(_canvas.VisualGeneration == typingGeneration, "H toggled while the hero's name was typed");
            EndMainMenu("H smoke typing");
            GD.Print("ARC-UI-4869 native windows covered: " + string.Join(", ", nativeCovered));
            var host = 1_000_000L;
            var steps = new VisualScenarioStep[]
            {
                new("dialog", async toggle =>
                {
                    BeginConversation(speaker);
                    var conversation = _conversationPanel!.Conversation ?? throw new InvalidOperationException("ARC-UI-006 smoke: no conversation");
                    await toggle();
                    for (var i = 0; i < 64 && conversation.Phase == Arcanum.Scripting.Dialog.DialogConversationPhase.AwaitingSelection; i++)
                    {
                        var option = conversation.Options.FirstOrDefault(o => o.Block is null && o.Transition == Arcanum.Scripting.Dialog.DialogOptionTransition.Direct)
                            ?? conversation.Options.First(o => o.Block is null);
                        conversation.Select(option.Token);
                    }
                    EndConversation();
                }),
                new("walk", async toggle =>
                {
                    AreaSmokeWalk(new Vec2(1, 0), 6); await toggle(); AreaSmokeWalk(new Vec2(0, 1), 6);
                }),
                new("hour", async toggle =>
                {
                    PaletteGameHour(); await toggle();
                    for (var i = 0; i < 8; i++) TickAreaClock(host += 250);
                }),
                new("cave", async toggle =>
                {
                    await UseNextToTriggerAsync(79); await toggle();
                    for (var i = 0; i < 3; i++) AreaSmokeFrame();
                }),
            };
            var report = await AssertVisualInvarianceAsync(steps, source);
            // Leave the exterior published for any later stage.
            if (_areaTransitions.CurrentMap != 1) await UseNextToTriggerAsync(1);
            GD.Print("ARC-UI-006 native-smoke Session invariance PASS " + report + " parity=NOT_VERIFIED");
        }
        finally
        {
            if (ConversationOpen) EndConversation();
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus;
            _worldFocused = focused; RestoreWorldTestTime(testTime);
            (SteamwovenHud.Suspended, _hdSwitchOffered) = (suspended, offered); _gameBarPanel?.Relayout();
            source?.Dispose();
            System.IO.Directory.Delete(root, true);
        }
    }

    /// <summary>The synthetic counterpart for the self-test: the H key route and palette action, the
    /// saved request, and Session invariance over two walks with switches. Returns a summary.</summary>
    internal async Task<string> VisualToggleForSelfTestAsync(TerrainLoadResult result)
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-UI-006 app self-test: " + why); }
        if (!SelfTestBootstrap || _readyArea is null || _areaSession is null || _canvas is null) throw new InvalidOperationException("ARC-UI-006 app self-test: a published area is required");
        var simulatedFocus = _worldFocusSimulationForSelfTest;
        _worldFocusSimulationForSelfTest = true; _worldFocused = true; SelectSimulatedPadForSelfTest();
        var root = ViewerAutomatedStorage.TempFolder("arc-ui-006-app-");
        var (previousPath, previousStore) = (OS.GetEnvironment(GameSettingsStore.TestVariable), _gameSettingsStore);
        var previousGate = _canvas.WorldSpritesFromPack;
        HdFrameSource? source = null;
        try
        {
            _canvas.WorldSpritesFromPack = true; // ARC-RENDER-2175: dormant sprite path, developer override
            AssertHdOffIsFinal();
            // From here a run that may switch, whose launcher saved HD On.
            var path = System.IO.Path.Combine(root, "game.cfg");
            System.IO.File.WriteAllText(path, "hd=1\n");
            OS.SetEnvironment(GameSettingsStore.TestVariable, path);
            _gameSettingsStore = new GameSettingsStore(automated: true); _ = _gameSettingsStore.Load();
            bool HdStaysSaved() => new GameSettingsStore(automated: true).Load().HdInterface;
            _hdSwitchOffered = true;
            source = NearestPackSource(root, [_readyArea], result);
            _canvas.SetVisualProfile(VisualProfile.Legacy, source, HdDeviceBudget.Ceiling(4));
            var map = AreaRuntimes()[_readyArea.Snapshot.RuntimeMap];
            AreaSmokePlace(map, ((AreaGridSession)_worldActor.Session!).State.CommittedCell);

            // H through the production key route requests HD; the commit follows. The file keeps the launcher's value through every switch.
            var generation = _canvas.VisualGeneration;
            QuickKey(Key.H);
            Require(_canvas.VisualGeneration == generation + 1 && (_canvas.PendingVisualProfile == VisualProfile.Hd || _canvas.VisualProfile == VisualProfile.Hd), "H requested HD");
            Require(_gameSettings.HdInterface && HdStaysSaved(), "H set the run's value");
            await SettleVisualAsync(); RefreshReadyStatus();
            Require(_canvas.VisualProfile == VisualProfile.Hd && _canvas.AreaHdStats.Hd > 0, "HD committed: " + _canvas.HdStatusText());
            Require(GetSelfTestSnapshot().Hud.Contains("H visual Legacy/HD: HD; pack ui006-nearest-4x 4x", StringComparison.Ordinal), "HUD names the profile and pack");
            // Modifiers and the palette: Ctrl+H is not the toggle; under the palette H toggles (ARC-UI-4869); the palette action toggles.
            QuickKey(Key.H, ctrl: true);
            Require(_canvas.VisualGeneration == generation + 1, "Ctrl+H toggled");
            ToggleWorldSettings();
            Require(WorldModal, "palette opened");
            // ARC-UI-4869: H toggles under the palette too (the palette is no exception), and again to come back.
            var beforePalette = _canvas.VisualGeneration;
            PressH();
            Require(_canvas.VisualGeneration == beforePalette + 1 && WorldModal, $"H under the palette toggled and left it open (generation {beforePalette} -> {_canvas.VisualGeneration}, modal {WorldModal}, field focus {TextFieldHasFocus()} {GetViewport().GuiGetFocusOwner()?.GetPath()})");
            PressH();
            Require(_canvas.VisualGeneration == beforePalette + 2 && WorldModal, "the second H under the palette toggled back");
            await SettleVisualAsync();
            Require(_canvas.VisualProfile == VisualProfile.Hd && HdStaysSaved(), "two H presses came back to HD");
            var visual = (Label)_worldPanel!.FindChild("PaletteVisual", true, false)!;
            var action = _worldPanel.Descendants<Button>().Single(b => b.Text == "HD Off/On (H)");
            Require(action.Visible, "the palette offers the action in a run that may switch");
            action.EmitSignal(BaseButton.SignalName.Pressed);
            Require(_canvas.VisualProfile == VisualProfile.Legacy && !_gameSettings.HdInterface && HdStaysSaved(), "the palette action switched to Legacy for this run, the saved value stays On");
            SaveGameSettings(_gameSettings with { AutoAttack = !_gameSettings.AutoAttack });
            Require(HdStaysSaved(), "another setting saved after H leaves the saved HD value alone");
            SaveGameSettings(_gameSettings with { AutoAttack = !_gameSettings.AutoAttack });
            Require(visual.Text.StartsWith("Visual: Legacy; pack ui006-nearest-4x 4x", StringComparison.Ordinal), "palette line: " + visual.Text);
            ToggleWorldSettings();
            // ARC-UI-2221: H toggles from the saved HD value, not from the canvas profile: HD saved On with the canvas fallen back to Legacy (a pack
            // problem) turns the saved value Off at the first press, where the canvas has nothing to change.
            SaveGameSettings(_gameSettings with { HdInterface = true });
            Require(_canvas.VisualProfile == VisualProfile.Legacy && _canvas.PendingVisualProfile is null, "the fallback case starts with a Legacy canvas");
            generation = _canvas.VisualGeneration;
            QuickKey(Key.H);
            Require(!_gameSettings.HdInterface && _canvas.VisualGeneration == generation && _canvas.VisualProfile == VisualProfile.Legacy,
                "the first H turned the saved HD value Off in the fallback case");
            QuickKey(Key.H);
            Require(_gameSettings.HdInterface && (_canvas.PendingVisualProfile == VisualProfile.Hd || _canvas.VisualProfile == VisualProfile.Hd), "the next H asks for HD");
            await SettleVisualAsync();
            QuickKey(Key.H);
            await SettleVisualAsync();
            Require(!_gameSettings.HdInterface && _canvas.VisualProfile == VisualProfile.Legacy, "the third H is back to Legacy");
            // The request during a pending switch cancels it (newer generation wins), through the same key.
            var pendingSource = NearestPackSource(System.IO.Directory.CreateDirectory(System.IO.Path.Combine(root, "fresh")).FullName, [_readyArea], result);
            try
            {
                _canvas.SetVisualProfile(VisualProfile.Legacy, pendingSource, HdDeviceBudget.Ceiling(4));
                AreaSmokePlace(map, ((AreaGridSession)_worldActor.Session!).State.CommittedCell);
                // The clock stands still, so the first H stays pending (its decodes have only just started).
                var clock = _canvas.VisualClock; var now = clock(); _canvas.VisualClock = () => now;
                try
                {
                    QuickKey(Key.H);
                    Require(_canvas.PendingVisualProfile == VisualProfile.Hd, "the first H left a pending switch");
                    QuickKey(Key.H);
                    Require(_canvas.PendingVisualProfile is null && _canvas.VisualProfile == VisualProfile.Legacy && pendingSource.PendingCount == 0,
                        "the second H cancelled the pending switch and dropped its decodes");
                }
                finally { _canvas.VisualClock = clock; }
            }
            finally { _canvas.SetVisualProfile(VisualProfile.Legacy, source, HdDeviceBudget.Ceiling(4)); pendingSource.Dispose(); }

            // ARC-UI-4869 (AC2, AC3, AC4): H over each window through the app's input entry. The synthetic session has no hero and no trader, so the
            // windows that need one are covered by the native smoke (RunAreaVisualToggleSmokeAsync); at least these three must open here.
            AssertHTypesInTextField();
            var covered = await AssertHOverWindowsAsync(
            [
                ("inventory", () => OpenInventory(), () => InventoryOpen, EndInventory, () => $"{_inventoryStatus}"),
                ("character sheet", OpenSheet, () => SheetOpen, EndSheet, () => $"{SheetOpen}"),
                ("logbook", OpenLogbook, () => LogbookOpen, CloseLogbookByPlayer, () => $"{_logbookStatus}"),
                ("schematics", () => OpenSchematics(), () => SchematicsOpen, CloseSchematicsByPlayer, () => $"{_schematicsStatus}"),
                ("main menu", () => OpenMainMenu(AreaMainMenuTexts.Project("self-test")), () => MainMenuOpen, () => EndMainMenu("H smoke"), () => $"{_mainMenu?.Window}|{_mainMenu?.Notice}"),
            ], required: 3);
            GD.Print("ARC-UI-4869 synthetic windows covered: " + string.Join(", ", covered));
            AreaSmokePlace(map, ((AreaGridSession)_worldActor.Session!).State.CommittedCell);
            var steps = new VisualScenarioStep[]
            {
                new("walk-right", async toggle => { AreaSmokeWalk(new Vec2(1, 0), 4); await toggle(); AreaSmokeWalk(new Vec2(1, 1), 4); }),
                new("walk-back", async toggle => { AreaSmokeWalk(new Vec2(-1, 0), 4); await toggle(); AreaSmokeWalk(new Vec2(0, -1), 4); }),
            };
            return "H/Ctrl+H/palette/cancel routed, request saved; " + await AssertVisualInvarianceAsync(steps, source);
        }
        finally
        {
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus;
            if (string.IsNullOrEmpty(previousPath)) OS.UnsetEnvironment(GameSettingsStore.TestVariable);
            else OS.SetEnvironment(GameSettingsStore.TestVariable, previousPath);
            (_gameSettingsStore, _hdSwitchOffered) = (previousStore, false);
            _canvas.WorldSpritesFromPack = previousGate;
            _canvas.SetVisualProfile(VisualProfile.Legacy, null, null);
            SaveGameSettings(_gameSettings with { HdInterface = false }); // the run's value follows the canvas again
            source?.Dispose();
            System.IO.Directory.Delete(root, true);
        }
    }

    /// <summary>A run started with HD Off: H is not taken by the switch and changes nothing, neither does a request, and the palette does not offer the action. (ARC-UI-6534)</summary>
    private void AssertHdOffIsFinal()
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-UI-6534 HD Off: " + why); }
        Require(!_hdSwitchOffered && !_gameSettings.HdInterface && !InterfaceHd.Enabled && InterfaceHd.Pack is null && !AreaRelight.Look && !StripGlow.On, "this start is one with HD Off: no pack, interface, light or glow of HD");
        var generation = _canvas!.VisualGeneration;
        using (var press = new InputEventKey { Keycode = Key.H, PhysicalKeycode = Key.H, Pressed = true }) Require(!RouteGlobalVisualKey(press), "H is left to the game");
        PressH(); QuickKey(Key.H);
        Require(RequestVisualToggle("self-test") == VisualRequestOutcome.NoOp, "a request to switch is refused");
        ToggleWorldSettings();
        var action = _worldPanel!.Descendants<Button>().Single(b => b.Text == "HD Off/On (H)");
        Require(!action.Visible && ((Label)_worldPanel!.FindChild("PaletteVisual", true, false)!).Text == "Visual: Original, HD is off in the launcher.", "the palette offers no switch and says why");
        ToggleWorldSettings();
        Require(_canvas.VisualGeneration == generation && _canvas.VisualProfile == VisualProfile.Legacy && !_gameSettings.HdInterface, "nothing changed the look");
        GD.Print("ARC-UI-6534 HD Off is final: H, the request and the palette do nothing");
    }

    /// <summary>ARC-UI-4869: the production input entry (<c>_Input</c>), a fresh H press and its release.</summary>
    private void PressH(bool ctrl = false)
    {
        using (var press = new InputEventKey { Keycode = Key.H, PhysicalKeycode = Key.H, Pressed = true, CtrlPressed = ctrl }) _Input(press);
        using (var release = new InputEventKey { Keycode = Key.H, PhysicalKeycode = Key.H, Pressed = false, CtrlPressed = ctrl }) _Input(release);
    }

    /// <summary>ARC-UI-4869 (AC2, AC4): with <paramref name="name"/> open, H through the app's input entry toggles (generation and the run's HD value move),
    /// the window is still open, its <paramref name="state"/> text and the Session snapshot are unchanged, and the view settles in the new look.</summary>
    internal async Task AssertHOverWindowAsync(string name, Func<bool> isOpen, Func<string> state)
    {
        var canvas = _canvas!; var offered = _hdSwitchOffered;
        _hdSwitchOffered = true; // a stage's run starts with HD Off
        if (canvas.PendingVisualProfile is not null) await SettleVisualAsync();
        var snapshot = GameSessionSnapshotCodec.Encode(_areaSession!.Capture()); var before = state();
        var generation = canvas.VisualGeneration; var saved = _gameSettings.HdInterface;
        PressH();
        if (canvas.VisualGeneration != generation + 1 || _gameSettings.HdInterface == saved) throw new InvalidOperationException($"ARC-UI-4869: H over the {name} did not toggle (generation {generation} -> {canvas.VisualGeneration}, HD {saved} -> {_gameSettings.HdInterface})");
        _hdSwitchOffered = offered;
        await SettleVisualAsync(); await NextFrameAsync();
        if (!isOpen()) throw new InvalidOperationException($"ARC-UI-4869: the {name} closed on H");
        if (state() != before) throw new InvalidOperationException($"ARC-UI-4869: the {name} state changed on H: [{before}] -> [{state()}]");
        if (GameSessionSnapshotCodec.Encode(_areaSession!.Capture()) != snapshot) throw new InvalidOperationException($"ARC-UI-4869: the Session snapshot changed on H over the {name}");
        GD.Print($"ARC-UI-4869 H over {name}: toggled, open, state and snapshot unchanged");
    }

    /// <summary>ARC-UI-4869: runs <see cref="AssertHOverWindowAsync"/> over every window of <paramref name="windows"/> that opens; fewer than
    /// <paramref name="required"/> opened is a failure. Returns the names covered.</summary>
    internal async Task<IReadOnlyList<string>> AssertHOverWindowsAsync((string Name, Action Open, Func<bool> IsOpen, Action Close, Func<string> State)[] windows, int required)
    {
        var covered = new List<string>();
        foreach (var (name, open, isOpen, close, state) in windows)
        {
            open(); await NextFrameAsync(); await NextFrameAsync();
            if (!isOpen()) { GD.Print($"ARC-UI-4869 {name}: did not open here, not covered"); continue; }
            await AssertHOverWindowAsync(name, isOpen, state);
            close(); await NextFrameAsync();
            covered.Add(name);
        }
        if (covered.Count < required) throw new InvalidOperationException($"ARC-UI-4869: only {covered.Count} of the required {required} windows opened ({string.Join(", ", covered)})");
        return covered;
    }

    /// <summary>ARC-UI-4919: H twice over a screen of a stage that runs without the HD toggle smoke (which the known Crash Site failure #4913 keeps from
    /// running): the first toggles, the second comes back, each leaving the screen open with the same state and the Session snapshot equal. A run with
    /// <c>ARC_HD_PACK</c> begins with the HD look and the run's HD value Off (<c>HdStart</c>), where the first H has no look to change: the value
    /// follows the look for the two presses, as in a start from the launcher, and is put back after. (ARC-DEV-7070)</summary>
    internal async Task AssertHBothWaysOverAsync(string name, Func<bool> isOpen, Func<string> state)
    {
        var startHd = _gameSettings.HdInterface;
        _gameSettings = _gameSettings with { HdInterface = (_canvas!.PendingVisualProfile ?? _canvas.VisualProfile) == VisualProfile.Hd }; SyncInterfaceHd();
        try
        {
            await AssertHOverWindowAsync(name, isOpen, state);
            await AssertHOverWindowAsync(name + " (back)", isOpen, state);
        }
        finally { _gameSettings = _gameSettings with { HdInterface = startHd }; SyncInterfaceHd(); }
    }

    /// <summary>ARC-UI-4869: the menu's own letters (a window is reached by them), through the world's key route.</summary>
    private void MenuLetters(string letters)
    {
        foreach (var letter in letters)
        {
            var key = (Key)char.ToUpperInvariant(letter);
            InputWorld(new InputEventKey { Keycode = key, PhysicalKeycode = key, Unicode = letter, Pressed = true });
            InputWorld(new InputEventKey { Keycode = key, PhysicalKeycode = key, Unicode = letter, Pressed = false });
        }
    }

    /// <summary>ARC-UI-4869 (AC3): a text field with focus takes H as its letter and nothing toggles.</summary>
    internal void AssertHTypesInTextField()
    {
        var generation = _canvas!.VisualGeneration; var saved = _gameSettings.HdInterface;
        // The order line (bar mode 7) types every printable key: H is its letter while it is open.
        _orderLine.Open();
        try
        {
            PressH();
            if (_canvas.VisualGeneration != generation || _gameSettings.HdInterface != saved) throw new InvalidOperationException("ARC-UI-4869: H toggled while the order line was open");
        }
        finally { _orderLine.Close(); }
        var field = new LineEdit { Editable = true }; AddChild(field); field.GrabFocus();
        try
        {
            if (!ReferenceEquals(GetViewport().GuiGetFocusOwner(), field)) throw new InvalidOperationException("ARC-UI-4869: the test field took no focus");
            PressH();
            if (_canvas.VisualGeneration != generation || _gameSettings.HdInterface != saved) throw new InvalidOperationException("ARC-UI-4869: H toggled while a text field had focus");
            if (!TextFieldHasFocus()) throw new InvalidOperationException("ARC-UI-4869: the focused text field was not seen");
        }
        finally { field.ReleaseFocus(); field.QueueFree(); }
    }
}
