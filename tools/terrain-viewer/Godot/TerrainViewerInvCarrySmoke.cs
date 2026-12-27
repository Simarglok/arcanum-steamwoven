using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-DEV-305 (B01, B36, smoke plan SM02) native observation (stage "inv-carry", only when named, with --hero and --debug-mode, at the Crash Site): a stub of one window move. The hero takes what a dead
    // body of the map holds (at most six items, as the Take all button does) and the report's note, an item the session makes (a made item, which has no object row in any map) is worn through the window's own
    // wear step, the window moves to a far area of the main map (the debug travel's Teleport), and the window's own list and text of every held item, the worn slots and the note's reading (the use icon opens the
    // reading window) are checked after it. ARC-DEV-4456 (viewer rules S1c): the game-state observation, with the quick save and load, the Shrouded Hills town, the Panarii temple map and the load into another
    // window, runs headless in QuestScenarioInventoryRealDataTests over the same host decisions (the viewer carries the host's rows through AreaInventoryCarry); only what shows in the window stays here.
    private const string ReportNoteEntity = "oid:385e7e885ab0ea9f85b35e3fb2b0fef166e70562766f5d163d7aa1ddcd72cc7a";

    private async Task RunAreaInvCarrySmokeAsync()
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-DEV-305 inv-carry smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_INV_CARRY_FAILED");
        }
        if (!DebugMode) { GD.Print("ARC-DEV-305 native-smoke inv-carry NONE (the stage needs --debug-mode)"); return; }
        if (_areaSession is not { } first || first.QueryHero() is null || _inventoryHost is null)
        { GD.Print("ARC-DEV-305 native-smoke inv-carry NONE (needs --hero, an area session and its inventory host)"); return; }
        if (InventoryOpen) EndInventory();
        for (long until = 0; _worldMapData is null && SmokeWaiting(ref until);) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); AdoptWorldMapData(); }
        Require(_worldMapData is { Status: AreaWorldMapDataStatus.Ready, Data: not null }, "world map data " + _worldMapData?.Status + " " + _worldMapData?.Detail);
        // ARC-MAGIC-031: the item names load on a worker; the stage reads the window's own text, so it waits for them as the other stages do (a race that a slow load turned into "name unavailable").
        for (long until = 0; _hoverNames is null && SmokeWaiting(ref until);) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); AdoptHoverNames(); }
        Require(_hoverNames?.Status == AreaNamesStatus.Ready, "names " + _hoverNames?.Status);
        var data = _worldMapData!.Data!;
        var mapId = new SessionMapId(CurrentAreaMap);

        // Step 1a: what a dead body holds, taken one item at a time through the host.
        static bool Admitted(SessionInventoryItem item) => item.Facts.Kind.Type is not (SessionItemType.Gold or SessionItemType.Key or SessionItemType.KeyRing or SessionItemType.Ammo);
        var body = first.QueryMapInventory(mapId)?.Holders.Where(h => h.Kind == SessionHolderKind.Npc && h.Dead && h.Items.Any(Admitted)).OrderBy(h => h.Entity, StringComparer.Ordinal).FirstOrDefault();
        if (body is null) { GD.Print($"ARC-DEV-305 native-smoke inv-carry NONE map={CurrentAreaMap} (no dead body holds an item to take)"); return; }
        var taken = new List<string>();
        foreach (var item in body.Items.Where(Admitted).Take(6).ToArray())
            if (AreaInventoryHost.Moved(_inventoryHost.Loot(first, body.Entity, item.Entity))) taken.Add(item.Entity);
        Require(taken.Count > 0, $"an item of {body.Entity} was taken");
        // ARC-DEV-336 (B51, B32): the report's note too (the written item of the report's save, a note of prototype 14083 taken from the holder of the Crash Site that lists it). Its use facts and its
        // reading are checked after every step: a note taken in one window of the main map has to read in the next. The stage fails when the map has no such note, so the check cannot pass vacuously.
        // The use runs the note's own use script at each check (a read has no other effect here).
        var noteSource = first.QueryMapInventory(mapId)?.Holders.SelectMany(h => h.Items.Where(i => i.Entity == ReportNoteEntity && i.Facts.Kind.Type == SessionItemType.Written).Select(i => (Holder: h, Item: i)))
            .OrderBy(p => p.Item.Entity, StringComparer.Ordinal).FirstOrDefault();
        Require(noteSource is { Item.Entity: not null }, $"the map lists the report's note (object {ReportNoteEntity})");
        var note = noteSource!.Value.Item.Entity!;
        Require(AreaInventoryHost.Moved(_inventoryHost.Loot(first, noteSource.Value.Holder.Entity, note)), "the report's note was taken");
        // Step 1b: a made item with wear facts: a copy of the kit's first wearable kind, laid down next to the hero and picked up again.
        var kit = first.QueryHeroKit().FirstOrDefault(item => _inventoryHost.Wearable(first, item.Entity, _areaKitWear) is not null);
        if (kit.Entity is null) { GD.Print("ARC-DEV-305 native-smoke inv-carry NONE (the hero's kit holds no wearable to copy)"); return; }
        var drop = AreaDropMapNow();
        Require(drop is not null, "the drop map of the shown map");
        var created = first.CreateGroundItem(first.Version, kit.Kind, mapId, first.QueryActor().Cell, drop!, DropOwner.PcSide);
        Require(created.Disposition == GameSessionDisposition.Changed && created.Item is { } made && made.StartsWith("made:", StringComparison.Ordinal), $"the made item was created: {created.Disposition} {created.Failure}");
        var madeEntity = created.Item!;
        var pick = _inventoryHost.PickUp(first, madeEntity);
        Require(AreaInventoryHost.Moved(pick), $"the made item was picked up: {pick.Failure}");
        Require(first.QueryMadeItems().Any(item => item.Entity == madeEntity), "the picked-up item is in the hero's made list");
        // Step 1c: worn through the window's own step.
        OpenInventory();
        Require(InventoryOpen, "the inventory window opens");
        var wearable = _inventoryHost.Wearable(first, madeEntity, _areaKitWear);
        Require(wearable is not null, "the made item has wear facts (B36)");
        var slot = AreaInventoryHost.WearSlots(wearable)[0];
        WearItem(madeEntity, slot);
        Require(first.QueryEquipment().Worn.Any(item => item.Entity == madeEntity && item.Slot == slot), $"the made item is worn as {slot}: {_inventoryStatus}");
        EndInventory();

        // The multiset of (prototype, units, place) of everything the hero holds.
        string[] Held(GameSessionOwner session)
        {
            var worn = session.QueryEquipment().Worn.ToDictionary(item => item.Entity, item => item.Slot);
            return session.QueryHeroKit().Select(item => (item.Entity, item.Kind)).Concat(session.QueryPcInventory().Select(item => (item.Entity, item.Kind)))
                .Concat(session.QueryMadeItems().Select(item => (item.Entity, item.Kind)))
                .Select(item => $"{item.Kind.Prototype}|{session.QueryAmmo(item.Entity)?.Units ?? 1}|{(worn.TryGetValue(item.Entity, out var at) ? "worn:" + at : "bag")}")
                .OrderBy(line => line, StringComparer.Ordinal).ToArray();
        }
        var baseline = Held(first);
        var wornBaseline = first.QueryEquipment().Worn.Count;
        Require(baseline.Length >= 2 && baseline.Any(line => line.EndsWith("|bag", StringComparison.Ordinal)) && baseline.Any(line => line.Contains("|worn:", StringComparison.Ordinal)), $"the hero holds worn and bag items: {baseline.Length}");

        // After every step: the same multiset, the window opens and lists every held item, and the made item is wearable still.
        string[]? baselineTexts = null;
        string Check(string when)
        {
            var session = _areaSession!;
            var now = Held(session);
            Require(now.SequenceEqual(baseline), $"the held items changed {when}: {string.Join(", ", baseline.Except(now))} lost, {string.Join(", ", now.Except(baseline))} new");
            Require(session.QueryEquipment().Worn.Count == wornBaseline, $"the worn slots changed {when}");
            Require(_inventoryHost is not null && InventoryActive && !_inventoryStatus.Contains("unavailable", StringComparison.Ordinal), $"the inventory is available {when}: {_inventoryStatus}");
            OpenInventory();
            Require(InventoryOpen, $"the inventory window opens {when}");
            var view = InventoryView(null);
            var listed = view.Pc.Select(line => line.Entity).ToHashSet(StringComparer.Ordinal);
            var held = session.QueryHeroKit().Select(item => item.Entity).Concat(session.QueryPcInventory().Select(item => item.Entity)).Concat(session.QueryMadeItems().Select(item => item.Entity)).ToArray();
            var texts = view.Pc.Where(line => held.Contains(line.Entity, StringComparer.Ordinal)).Select(line => line.Text).OrderBy(t => t, StringComparer.Ordinal).ToArray();
            EndInventory();
            Require(held.All(listed.Contains), $"every held item is listed {when}: {string.Join(", ", held.Where(entity => !listed.Contains(entity)))}");
            baselineTexts ??= texts;
            Require(texts.SequenceEqual(baselineTexts), $"the window's text of the held items changed {when}: {string.Join(" / ", baselineTexts.Except(texts))} lost, {string.Join(" / ", texts.Except(baselineTexts))} new");
            Require(session.QueryMadeItems().Any(item => item.Entity == madeEntity), $"the made item is still held {when}");
            Require(_inventoryHost!.Wearable(session, madeEntity, _areaKitWear) is not null, $"the made item has wear facts {when}");
            return $"{when}:{now.Length}{ReadNote(when)}";
        }
        // ARC-DEV-336: the note's use facts read, and the use icon on it opens the reading window.
        string ReadNote(string when)
        {
            var session = _areaSession!;
            Require(session.QueryPcInventory().Any(item => item.Entity == note), $"the note is still held {when}");
            var facts = _inventoryHost!.UseFacts(session, note, _areaKitUse);
            Require(facts is { CanUseBox: true, Type: AreaItemUseFacts.WrittenType }, $"the note's use facts read {when}: {(facts is null ? "none" : $"type {facts.Type} flags 0x{facts.ItemFlags:X}")}");
            OpenInventory();
            Require(InventoryOpen, $"the inventory window opens for the note {when}");
            UseHeroItem(note, AreaItemUseSource.UseIcon, shift: false);
            Require(ReadingOpen, $"the use icon on the note opened the reading window {when}: {LastItemUseForSelfTest?.Gate} {LastItemUseForSelfTest?.Message} {_readingStatus}");
            CloseReadingByPlayer();
            if (InventoryOpen) EndInventory();
            return "+note";
        }
        // The Read button in a turn-based round charges the item use's 4 action points once (ledger ARC-COMBAT-5764); no round here: NONE.
        string ReadInRound()
        {
            var session = _areaSession!;
            var world = AreaCombatWorldNow();
            if (session.QueryCombatRound() is not null || session.StartCombatRound(session.Version, world).Disposition != GameSessionDisposition.Changed) return "NONE (no round could start)";
            try
            {
                for (var i = 0; i < 64 && session.QueryCombatRound() is { Actor.IsHero: false } other; i++) session.EndCombatTurn(session.Version, other.Actor, world);
                if (session.QueryCombatRound() is not { Actor.IsHero: true } mine) return "NONE (the hero's subturn did not come)";
                OpenInventory();
                Require(InventoryOpen, "the inventory window opens in a round");
                ReadFromWindow(note);
                var left = session.QueryCombatRound() is { Actor.IsHero: true } now ? now.ActionPoints : -1;
                Require(ReadingOpen && left == mine.ActionPoints - 4, $"the Read button opened the reading window and charged 4 action points: open={ReadingOpen} {mine.ActionPoints} -> {left}");
                return $"{mine.ActionPoints}->{left}";
            }
            finally
            {
                if (ReadingOpen) CloseReadingByPlayer();
                if (InventoryOpen) EndInventory();
                if (session.QueryCombatRound() is not null) session.EndCombatRound(session.Version);
            }
        }
        var checks = new List<string> { Check("before the move") };
        checks.Add("read in a round " + ReadInRound());

        // The new grid starts its clock at 0: the hero is placed on its own cell again (the smoke clock restarts) before the frames, as the follower-far stage does.
        void Settle()
        {
            var grid = (AreaGridSession)_worldActor.Session!;
            AreaSmokePlace(new AreaMapRuntime(_readyArea!.Snapshot, grid.Snapshot, grid.Chart), grid.State.CommittedCell);
            for (var i = 0; i < 10; i++) AreaSmokeFrame();
        }
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused;
        _worldFocusSimulationForSelfTest = true; _worldFocused = true;
        try
        {
            // Step 3: the window moves to the farthest placed area of the main map (as the follower-far stage's does).
            InventoryKey(Key.W);
            Require(WorldMapOpen && _worldMap is not null, "W opened the world map: " + _worldMapStatus);
            var map = _worldMap!;
            var here = map.OnStartMap ? Arcanum.Simulation.Travel.WorldTravelGeometry.Location(map.Position, data.Width) : data.TravelAreas[1].Location;
            var target = Enumerable.Range(1, data.TravelAreas.Count - 1).Where(a => data.TravelAreas[a].Location != default)
                .OrderBy(a => Arcanum.Simulation.Travel.WorldTravelGeometry.Distance(data.TravelAreas[a].Location, here)).Last();
            var session = _areaSession!;
            _worldMapPanel!.TeleportForSelfTest(target);
            Require(!WorldMapOpen && _mapHandoff is not null, "Teleport started the load: " + _worldMapPanel!.MessageForSelfTest());
            for (long until = 0; (_mapHandoff is not null || !ReferenceEquals(_areaSession, session)) && SmokeWaiting(ref until, 180_000);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(_mapHandoff is null && ReferenceEquals(_areaSession, session), "the far area loaded with the session carried");
            Settle();
            checks.Add(Check("after the window moved"));
        }
        finally
        {
            if (InventoryOpen) EndInventory();
            if (WorldMapOpen) EndWorldMap();
            _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused;
        }
        GD.Print("ARC-DEV-305 native-smoke inv-carry PASS " + System.Text.Json.JsonSerializer.Serialize(new { Body = body.Entity, Taken = taken.Count, Made = madeEntity, Slot = slot.ToString(), Note = note, Held = baseline.Length, Worn = wornBaseline, Checks = checks }));
    }
}
