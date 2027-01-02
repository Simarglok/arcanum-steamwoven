using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Travel;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// F7 over the full windows (R6918-1 to R6918-8): each closes, the save is written, and the loaded game is the one that was saved: the points spent on the sheet, the hours of a rest that was broken off and
// the place a journey was broken off at. A refused F7 leaves the window open. The windows are the last part of the stage inv-ui, the journey the last part of the stage worldmap.
public partial class ViewerToolsApp
{
    private static void RequireFullWindowSave(bool value, string why)
    {
        if (value) return;
        GD.Print("ARC-UI-6918 full window quick save FAIL: " + why);
        throw new InvalidOperationException("AREA_FULL_WINDOW_QUICK_SAVE_FAILED");
    }

    private string FullWindowSaveState() => $"stack {StackText()} status={_quickSaveStatus} handoff={_mapHandoff is not null}";

    /// <summary>What a load must give back: the hero's place, points, stats and life, the game clock and the rounds.</summary>
    private static string SavedState(GameSessionOwner session) => $"actor={session.QueryActor()} points={session.QueryHero()?.UnspentPoints} stats={string.Join(",", session.QueryHero()?.Stats ?? [])} "
        + $"life={session.QueryHeroLife()?.Record.State} gold={session.QueryGold()} clock={session.QueryClockSnapshot().GameTimestampMs} step={session.QueryRealStep(SessionRealStep.WorldMapStep)}";

    // ARC_AREA_QUICK_SAVE_CAPTURE=<prefix> also saves each case's screen and the save's own preview, as the inventory family's steps do.
    private async Task CaptureQuickSaveAsync(string name, string step)
    {
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_QUICK_SAVE_CAPTURE") is not { Length: > 0 } prefix) return;
        for (var i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = GetViewport().GetTexture().GetImage();
        var file = $"{prefix}-{name.Replace(' ', '-')}-{step}";
        RequireFullWindowSave(image.SavePng(file + ".png") == Error.Ok, "the picture was written");
        if (SaveLibrary.ReadThumbnail(GameSaveLibrary.AutoName) is { } preview) System.IO.File.WriteAllBytes(file + "-preview.png", preview);
    }

    /// <summary>F8 gives back the game F7 saved, in a new session, with no window open.</summary>
    private async Task RequireQuickLoadGivesBackAsync(string name, string? saved)
    {
        var running = _areaSession;
        QuickKey(Key.F8);
        // The state is read before a frame moves the clock, when the load needs no map.
        if (_mapHandoff is null) RequireFullWindowSave(!ReferenceEquals(running, _areaSession) && (saved is null || SavedState(_areaSession!) == saved), $"{name}: the loaded game is the saved one: {saved} -> {SavedState(_areaSession!)}");
        else await (_lastLoad ?? Task.CompletedTask);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        RequireFullWindowSave(!ReferenceEquals(running, _areaSession) && StackText() == "Game" && !AnyWindowOpen && _quickSaveStatus?.StartsWith("F8 quick loaded", StringComparison.Ordinal) == true,
            $"{name}: F8 loaded: {FullWindowSaveState()}");
    }

    private async Task RunQuickSaveFullWindowStepsAsync(List<string> steps)
    {
        async Task Frames(int count = 2) { for (var i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        async Task Saves(string name, InterfaceMode mode, Func<Task> open)
        {
            if (AnyWindowOpen) CloseOtherInterfaceWindows();
            await Frames();
            await open();
            var stack = "Game>" + mode;
            RequireFullWindowSave(StackText() == stack, $"{name}: the window is open: {FullWindowSaveState()}");
            var slot = SaveLibrary.AutoSlot;
            if (slot.Exists) System.IO.File.Delete(slot.Path);
            _worldReloadPending = true;
            try { QuickKey(Key.F7); } finally { _worldReloadPending = false; }
            RequireFullWindowSave(StackText() == stack && !slot.Exists && _quickSaveStatus?.StartsWith("F7 save refused", StringComparison.Ordinal) == true, $"{name}: a refused F7 closes nothing: {FullWindowSaveState()}");
            await CaptureQuickSaveAsync(name, "1-before-key");
            QuickKey(Key.F7);
            var saved = SavedState(_areaSession!);
            RequireFullWindowSave(StackText() == "Game" && !AnyWindowOpen && WindowPanelsMatchStack && !_landingSave.Waits && slot.Exists
                && _quickSaveStatus?.StartsWith("F7 quick saved", StringComparison.Ordinal) == true, $"{name}: F7 closed it and saved: {FullWindowSaveState()}");
            await CaptureQuickSaveAsync(name, "2-after-key");
            await RequireQuickLoadGivesBackAsync(name, saved);
            // The screen of a rest that was dark fades in by the clock, which a smoke moves itself.
            for (long until = 0; SleepPanelForSelfTest is { Cover: > 0 } && SmokeWaiting(ref until);) { await Frames(1); TickAreaClock(_clockHostMs + 50); }
            RequireFullWindowSave(SleepPanelForSelfTest is not { Cover: > 0 }, $"{name}: the screen is not dark");
        }
        Func<Task> Opens(Action open) => () => { open(); return Frames(); };

        for (long until = 0; _readingData is null && SmokeWaiting(ref until);) { AdoptReadingData(); await Frames(1); }
        await Saves("logbook", InterfaceMode.Logbook, Opens(OpenLogbook));
        await Saves("schematics", InterfaceMode.Schematic, Opens(() => OpenSchematics()));
        await Saves("reading", InterfaceMode.Book, Opens(() => { if (SteamwovenReading() is { } document) OpenReading(document, "quick save", replaceWindows: true); }));

        // Points spent on the open sheet are the hero's at once; the close keeps them and shuts the editor, whose floor is not saved.
        var points = 0;
        var scheme = _areaSession!.QueryHero()!.Advancement.AutoLevelScheme;
        if (_areaSession.QueryHero()!.UnspentPoints < 5)
        {
            if (scheme != 0) _areaSession.SetAutoLevelScheme(_areaSession.Version, SessionSchemeTarget.Hero, 0); // it would spend the points
            // frames: counts levels, not time
            for (var i = 0; i < 6 && _areaSession.QueryHero()!.UnspentPoints < 5; i++) _areaSession.AwardHeroExperience(_areaSession.Version, (int)(_areaSession.QueryHeroExperience()!.ToNextLevel ?? 0));
        }
        await Saves("sheet", InterfaceMode.Character, Opens(() =>
        {
            OpenSheet();
            points = _areaSession!.QueryHero()!.UnspentPoints;
            RequireFullWindowSave(_areaSession.HeroEditorOpen && points > 0, $"the sheet of a hero with points is open: {points}");
            RequireFullWindowSave(_areaSession.SpendHeroPoint(_areaSession.Version, AdvancementTrack.Stat, (int)CharacterStat.Strength).Disposition == GameSessionDisposition.Changed, "a point was spent on strength");
        }));
        RequireFullWindowSave(_areaSession!.QueryHero()!.UnspentPoints < points && !_areaSession.HeroEditorOpen, "the loaded hero has spent the point");
        if (scheme != 0) _areaSession.SetAutoLevelScheme(_areaSession.Version, SessionSchemeTarget.Hero, scheme);

        await Saves("sleep", InterfaceMode.Sleep, Opens(() => OpenSleep()));
        // A rest under way: at least one hour has passed and more are to come.
        var restBegan = 0L;
        await Saves("sleep under way", InterfaceMode.Sleep, async () =>
        {
            OpenSleep();
            await Frames();
            restBegan = _areaSession!.QueryClockSnapshot().GameTimestampMs;
            SleepPressedForSelfTest(4); // 24 hours
            for (long until = 0; RestLogForSelfTest.Count < 1 && SmokeWaiting(ref until);) { await Frames(1); TickAreaClock(_clockHostMs + 50); } // a smoke's frames move no clock by themselves, and an earlier stage may have left it ahead of the machine's
            RequireFullWindowSave(SleepOpen && RestFlow.Run is not null && RestLogForSelfTest.Count > 0, "the rest goes on after its first hour: " + string.Join("; ", RestLogForSelfTest));
        });
        var rested = _areaSession!.QueryClockSnapshot().GameTimestampMs - restBegan;
        RequireFullWindowSave(rested >= AreaRestRules.StepGameMs && rested < 23 * AreaRestRules.StepGameMs && RestFlow.Run is null && !RestFlow.Dark, $"the hours passed stay and the rest is over: {rested} ms");

        RequireFullWindowSave(WorldMapActive, "the stage runs on a map with the world map");
        await Saves("world map", InterfaceMode.WorldMap, Opens(OpenWorldMap));
        steps.Add("F7 closes the logbook, schematics, reading, sheet, sleep and world map windows and saves");
    }

    /// <summary>F7 on a journey: the party lands where it is, then the save is written there; on another participant's turn nothing is saved, and only Original ends the journey (R6918-3 to R6918-5).</summary>
    private async Task RunQuickSaveJourneySmokeAsync()
    {
        async Task Frame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        async Task Landed() { for (long until = 0; (_mapHandoff is not null || _landingSave.Waits) && SmokeWaiting(ref until, 300_000);) await Frame(); }
        // Where F7 lands the party now: a Steamwoven landing within an area's radius is the area's own place, so a journey from an area has to leave its radius before it lands elsewhere.
        bool LandsAway(AreaWorldMap map, CellCoord began)
        {
            if (map.PartyOnTheWay is not { } at) return false;
            var (areas, rules) = (_worldMapData!.Data!.TravelAreas, _areaSession!.Rules.Travel);
            var area = rules.CancelSkipsAreaSnap ? 0 : WorldTravelGeometry.AreaInRadius(areas, at, arrival: true, rules);
            var landing = area > 0 ? areas[area].Location : at;
            return Math.Max(Math.Abs(landing.X - began.X), Math.Abs(landing.Y - began.Y)) > 64;
        }
        async Task<AreaWorldMap> Travels(CellCoord? leaves = null)
        {
            InventoryKey(Key.W);
            RequireFullWindowSave(WorldMapOpen && _worldMap is not null, "W opened the world map: " + _worldMapStatus);
            var map = _worldMap!;
            RequireFullWindowSave(Enumerable.Range(1, _worldMapData!.Data!.TravelAreas.Count - 1).Any(area => map.AddArea(area) == AreaWorldMapRefusal.None && map.Estimate().Steps > 12), "an area more than 12 steps away");
            RenderWorldMap(null);
            InventoryKey(Key.Enter);
            for (long until = 0; map.Travelling && (map.Steps < 4 || leaves is { } from && !LandsAway(map, from)) && SmokeWaiting(ref until);) { await Frame(); TickAreaClock(_clockHostMs + 50); }
            RequireFullWindowSave(WorldMapOpen && map is { Travelling: true, Steps: >= 4 }, $"the journey is under way: {map.Steps}");
            RequireFullWindowSave(leaves is not { } start || LandsAway(map, start), $"the way from {leaves} leaves the place it set out from: {map.Steps} steps, now at {map.PartyOnTheWay}");
            return map;
        }
        var rules = _areaSession!.Rules;
        var slot = SaveLibrary.AutoSlot;
        try
        {
            foreach (var mode in new[] { RuleMode.Steamwoven, RuleMode.Original })
            {
                _keptWorldRoute.Clear();
                _areaSession!.SelectRules(mode);
                var session = _areaSession;
                var began = session.QueryActor();
                var clock = session.QueryClockSnapshot().GameTimestampMs;
                var map = await Travels(began.Cell);
                if (slot.Exists) System.IO.File.Delete(slot.Path);
                var name = $"journey {mode}";
                await CaptureQuickSaveAsync(name, "1-before-key");
                QuickKey(Key.F7);
                RequireFullWindowSave(!WorldMapOpen && _landingSave.Waits && !slot.Exists && map.Landing is not null, $"{name}: F7 ended the journey and the save waits for the landing: {FullWindowSaveState()}");
                QuickKey(Key.F7);
                RequireFullWindowSave(_landingSave.Waits && !slot.Exists, $"{name}: a second F7 leaves the save to the landing: {FullWindowSaveState()}");
                await Landed();
                RequireFullWindowSave(slot.Exists && _quickSaveStatus?.StartsWith("F7 quick saved", StringComparison.Ordinal) == true && StackText() == "Game" && ReferenceEquals(session, _areaSession), $"{name}: saved after the landing: {FullWindowSaveState()}");
                var landing = map.Landing!.Value;
                var actor = session.QueryActor();
                var off = Math.Max(Math.Abs(actor.Cell.X - landing.X), Math.Abs(actor.Cell.Y - landing.Y));
                RequireFullWindowSave(actor.Map.RuntimeMap == _worldMapData!.Data!.StartRuntime && off <= 64 && actor.Cell != began.Cell, $"{name}: the party stands at the landing {landing}, not where it set out {began}: {actor}");
                RequireFullWindowSave(session.QueryClockSnapshot().GameTimestampMs - clock >= map.GameMs && session.QueryRealStep(SessionRealStep.WorldMapStep) is null, $"{name}: the hours of the journey passed and no step is left");
                await CaptureQuickSaveAsync(name, "2-after-key");
                await RequireQuickLoadGivesBackAsync(name, null); // frames ran since the save
                RequireFullWindowSave(_areaSession!.QueryActor().Cell == actor.Cell, $"{name}: the loaded party stands at the landing: {_areaSession.QueryActor()}");
                if (mode == RuleMode.Steamwoven) await RefusedInRound();
            }
            GD.Print("ARC-UI-6918 native-smoke worldmap-quick-save PASS");
        }
        finally { _keptWorldRoute.Clear(); _areaSession?.SelectRules(rules); }

        // One round for both settings, with a creature made beside the party to take a turn: a place in the wilderness has nobody.
        async Task RefusedInRound()
        {
            var session = _areaSession!;
            var map = await Travels();
            if (slot.Exists) System.IO.File.Delete(slot.Path);
            // No frame runs between here and the key, so nobody acts and the round is this check's own.
            using var other = MakeCritterForSmoke(session, RequireFullWindowSave);
            var world = AreaCombatWorldNow();
            session.SetCombatMode(session.Version, SessionCombatant.Hero, true, new());
            RequireFullWindowSave(session.StartCombatRound(session.Version, world).Disposition == GameSessionDisposition.Changed, "a round starts under the map");
            for (var i = 0; i < 64 && session.QueryCombatRound() is { Actor.IsHero: true } round; i++) session.EndCombatTurn(session.Version, round.Actor, world);
            RequireFullWindowSave(AnotherHasTheTurnForSmoke, $"another participant has the turn: {session.QueryCombatRound()?.Actor}");
            foreach (var mode in new[] { RuleMode.Steamwoven, RuleMode.Original })
            {
                session.SelectRules(mode);
                _quickSaveStatus = null;
                QuickKey(Key.F7);
                var stays = mode == RuleMode.Steamwoven;
                RequireFullWindowSave(WorldMapOpen == stays && map.Travelling == stays && !_landingSave.Waits && _quickSaveStatus?.StartsWith("F7 save refused", StringComparison.Ordinal) == true,
                    $"{mode}: F7 on another's turn saves nothing and {(stays ? "leaves" : "ends")} the journey: {FullWindowSaveState()} travelling={map.Travelling}");
            }
            session.SetCombatMode(session.Version, SessionCombatant.Hero, false, new());
            other.Dispose(); // before the landing loads the map again
            await Landed();
            RequireFullWindowSave(!slot.Exists && StackText() == "Game" && ReferenceEquals(session, _areaSession), "no save came after the landing either: " + FullWindowSaveState());
        }
    }
}
