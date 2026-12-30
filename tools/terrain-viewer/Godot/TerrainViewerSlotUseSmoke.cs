using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Hotkeys;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    internal const string SlotUseCode = "ARC-UI-6588";

    // Native observation (stage "slot-use", only when named, with --hero): installed healing potions used from a quick slot by its key and by a click on it, through the window's input.
    //  1. Three potions, one on slot 4: Shift and the key heal the hero with the bag closed, another potion of the kind goes first and the slot's count falls from 3 to 2.
    //  2. With the bag open a click on the slot closes the bag and uses the next one: the count is 1.
    //  3. The last potion, drunk from its own slot, empties the slot; a potion that left the slot's hero leaves a slot that does nothing.
    //  4. An item that needs a target opens its cursor; a written item opens the reading window.
    //  5. In a round the use costs 4 action points once; on another's turn the key is refused, and the click too under Steamwoven, not under Original (HK16).
    //  6. What the item's use script prints stands in the message window, whether the script lets the use go on (1946, the journal of a dead elf: the reading opens) or stops it (2978, the gears of the music box) (IS2, PW1).
    private async Task RunAreaSlotUseSmokeAsync()
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print($"{SlotUseCode} slot-use smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_SLOT_USE_SMOKE_FAILED");
        }
        if (_areaSession is not { } session || session.QueryHero() is null || _inventoryHost is null || _readyArea is not { } area || _worldActor.Session is not AreaGridSession grid)
        { GD.Print($"{SlotUseCode} native-smoke slot-use NONE map={_readyMapName} (needs --hero and an area session with its inventory)"); return; }
        const int Slot = 4;
        var data = await TechSmokeDataAsync();
        for (long until = 0; (SpellRecordsNow() is null || CombatPrototype(10094) is null) && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        for (long until = 0; _readingData is null && SmokeWaiting(ref until);) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); AdoptReadingData(); }
        var map = new AreaMapRuntime(area.Snapshot, grid.Snapshot, grid.Chart);
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime; var barForSelfTest = _gameBarForSelfTest;
        var rules = session.Rules; var entries = session.QueryHotkeys().Entries.ToArray();
        _worldFocusSimulationForSelfTest = true; _gameBarForSelfTest = true;
        var scaled = false;
        try
        {
            _worldFocused = true; SelectSimulatedPadForSelfTest();
            if (InventoryOpen) EndInventory();
            AreaSmokePlace(map, grid.State.CommittedCell);
            scaled = true; _areaSmokeTime *= 20; _worldTestTime = SimulationTime.At(_areaSmokeTime, 20);
            PublishWorldSelection();
            async Task Frames(int count) { for (var i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
            await Frames(3);
            Require(_gameBarPanel is { Visible: true } && _hotkeyBarView is not null, "the bar shows");

            var light = SpellCasterNow()!.AiLists[AiActionList.HealingLight];
            var number = Enumerable.Range(6049, 15213 - 6029).FirstOrDefault(n => CombatPrototype(n) is { Object.Type: SessionItemSpells.FoodType, Item: { SpellManaStore: not 0 } item }
                && (item.Flags & AreaItemUseFacts.CanUseBoxFlag) != 0 && light.Contains(item.Spells[0]));
            Require(number != 0, "an installed healing potion");
            var kind = new SessionItemKind(SessionItemType.Food, number, CombatPrototype(number)!.Object.Name, CombatPrototype(number)!.Object.Description);
            string Give() => TechSmokeGive(data, number, kind);
            void Put(string item) => Require(session.AssignHotkey(session.Version, Slot, HotkeyEntry.ForItem(item)).Disposition != GameSessionDisposition.Rejected, "the item goes on the slot");
            void PressKey(bool shift)
            {
                if (shift) StripShift(true);
                InputWorld(new InputEventKey { Keycode = Key.Key5, PhysicalKeycode = Key.Key5, Unicode = '5', ShiftPressed = shift, Pressed = true });
                InputWorld(new InputEventKey { Keycode = Key.Key5, PhysicalKeycode = Key.Key5, Unicode = '5', ShiftPressed = shift, Pressed = false });
                if (shift) StripShift(false);
            }
            void Click(bool shift)
            {
                var at = _hotkeyBarView!.SlotCentreForSelfTest(Slot);
                if (shift) StripShift(true);
                GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at });
                foreach (var pressed in new[] { true, false })
                    GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = pressed, Position = at, GlobalPosition = at, ButtonMask = pressed ? MouseButtonMask.Left : 0 });
                if (shift) StripShift(false);
            }
            int HitPoints() => session.QueryHeroLife()!.Status.HitPoints;
            void Hurt()
            {
                session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true });
                session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new LifeDamage { HitPoints = session.QueryHeroLife()!.Status.MaxHitPoints / 2 });
            }
            bool Held(string item) => TechSmokeHeld(session).Contains(item);
            void Used(string item, string how)
            {
                var used = LastItemUseForSelfTest;
                Require(used is { Gate: AreaItemUseGate.Use, Step: AiItemUseStep.Magic } && used.Value.Item == item, $"{how} used {item}: {used?.Item} {used?.Gate} {used?.Step} {used?.Message}; {_hotkeyNotice}");
            }

            void Scripted(string item, int script) => Require(session.StoreItemScriptSlot(session.Version, new(item, Arcanum.Scripting.Scr.ScrPoint.Use, script, 0, 0)).Disposition == GameSessionDisposition.Changed, $"{item} carries the use script {script}");
            // The one line the last use's script printed, which the message window was given after what stood there before.
            string Line(AreaMessageEntry? before, string how)
            {
                var printed = ((IViewerPadPagesHost)this).HeroItems.Answers.Printed;
                Require(printed.Count == 1, $"{how} printed one line: {printed.Count}; {LastItemUseForSelfTest?.Message} {_readingStatus}");
                Require(_messageLog.LastPosted is { } last && !ReferenceEquals(last, before) && last.Title.Trim() == printed[0], $"{how}: the message window has the line '{printed[0]}': '{_messageLog.LastPosted?.Title}'");
                return printed[0];
            }
            // ARC_SLOT_USE_CAPTURE=FOLDER keeps a picture of the view after each script.
            async Task Shot(string name)
            {
                if (System.Environment.GetEnvironmentVariable("ARC_SLOT_USE_CAPTURE") is not { Length: > 0 } folder) return;
                await Frames(3);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                System.IO.Directory.CreateDirectory(folder);
                using var image = GetViewport().GetTexture().GetImage();
                image.SavePng(System.IO.Path.Combine(folder, name + ".png"));
            }
            void Flag(int flag, bool on) => session.Flags.Write(new(new(Guid.NewGuid()), session.Flags.Version, new(flag), on));

            // 1. The key.
            var own = Give(); string[] others = [Give(), Give()];
            Put(own);
            Require(session.QueryHotkeyCount(Slot) == 3, $"the slot counts 3 potions: {session.QueryHotkeyCount(Slot)}");
            var first = session.QueryHotkeySameKind(own)!;
            Hurt(); var before = HitPoints();
            _lastItemUse = null; PressKey(shift: true);
            Used(first, "the key");
            for (var i = 0; i < 400 && HitPoints() <= before; i++) TechSmokeFrame();
            Require(HitPoints() > before && !InventoryOpen && !Held(first) && Held(own), $"the potion healed with the bag closed and another of its kind went first: {before} -> {HitPoints()}");
            Require(session.QueryHotkeys().Entries[Slot].Item == own && session.QueryHotkeyCount(Slot) == 2, $"the slot keeps its item and counts 2: {session.QueryHotkeyCount(Slot)}");
            GD.Print($"{SlotUseCode} slot-use key prototype={number} hit-points={before}->{HitPoints()} count=2");

            // 2. The click, over the open bag.
            var second = others.Single(item => item != first);
            OpenInventory();
            Require(InventoryOpen, "the bag opens");
            await Frames(2);
            _lastItemUse = null; Click(shift: true);
            Used(second, "the click");
            Require(!InventoryOpen && session.QueryHotkeyCount(Slot) == 1, $"the use took the bag away (0x551A80) and the slot counts 1: open={InventoryOpen} {session.QueryHotkeyCount(Slot)}");

            // 3. The last one, and a slot whose item is gone.
            _lastItemUse = null; PressKey(shift: true);
            Used(own, "the last potion's key");
            Require(!Held(own) && session.QueryHotkeys().Entries[Slot].IsEmpty && session.QueryHotkeyCount(Slot) is null, "the last potion empties the slot");
            _lastItemUse = null; PressKey(shift: true); Click(shift: true);
            Require(LastItemUseForSelfTest is null, "an emptied slot does nothing");
            GD.Print($"{SlotUseCode} slot-use last potion emptied the slot");

            // 4. A target choice and a reading.
            var trap = TechSmokeGive(data, 15100);
            Put(trap);
            PressKey(shift: false);
            Require(_itemAiming is { } aim && aim.Item == trap && TargetModeOpen(InterfaceMode.ItemTarget) && TargetsMatchStack && !InventoryOpen, $"the slot opened the item cursor: {_itemAimLast} {StackText()}");
            PressKey(shift: false);
            Require(_itemAiming is not null && TargetsMatchStack, $"the key again takes the cursor off and opens it anew: {StackText()}");
            CancelArmedLockpicks("the smoke's right press");
            Require(!ItemTargetOpen && Held(trap), "the cancelled use keeps the device");
            var read = _readingData?.Data?.Prototypes.Where(p => p.Value.Subtype != (int)Arcanum.Data.Written.WrittenSubtype.Schematic && CombatPrototype(p.Key) is { Item: { } item } && (item.Flags & AreaItemUseFacts.CanUseBoxFlag) != 0)
                .Select(p => p.Key).Order().FirstOrDefault() ?? 0;
            Require(read != 0, "an installed written item");
            Put(TechSmokeGive(data, read, new SessionItemKind(SessionItemType.Written, read, 0, 0)));
            PressKey(shift: false);
            Require(ReadingOpen && !InventoryOpen, $"the slot's written item {read} opened the reading window: {_readingStatus} {_hotkeyNotice}");
            CloseReadingByPlayer();
            GD.Print($"{SlotUseCode} slot-use target cursor and reading prototype={read}");

            // 6. The printed lines, before the round: it needs none.
            var journal = TechSmokeGive(data, read, new SessionItemKind(SessionItemType.Written, read, 0, 0));
            Scripted(journal, 1946);
            ((IViewerPadPagesHost)this).HeroItems.Answers.Begin(); var posted = _messageLog.LastPosted;
            // The facts of a made item are its prototype's, which carries no script: the item's own slot has one here, as the map's journal does.
            ItemAimHost.Use(journal, _inventoryHost.UseFacts(session, journal, _areaKitUse)! with { UseScript = true }, null, null);
            await Shot("goes-on");
            var goesOn = Line(posted, "the script that lets the reading go on");
            Require(ReadingOpen, $"the reading goes on after the script: {_readingStatus}");
            CloseReadingByPlayer();
            const int GearsScript = 2978, GearsFlag = 2493, MusicBox = 1219, NameSlot = 21;
            var gears = TechSmokeGive(data, 15085, new SessionItemKind(SessionItemType.Generic, 15085, 0, 0));
            Scripted(gears, GearsScript);
            // The gears are used on the music box, which stands on a map of its own: a container of this map takes its name for the run.
            var box = area.Snapshot.Objects.First(row => row.Type == 2);
            box = box with { EffectiveFields = [.. box.EffectiveFields.Where(field => field.Slot != NameSlot), new Arcanum.Data.Area.AreaFieldValue(NameSlot, Arcanum.Data.Area.AreaPresence.Value, Arcanum.Data.Area.AreaValueOrigin.Instance, MusicBox, [], null)] };
            var content = _conversationContent?.Load.Content;
            Require(content is not null, "the script content is loaded");
            Flag(GearsFlag, true);
            _useScriptHost = (area.Snapshot, session, content, _inventoryHost, new AreaUseScriptHost(session, CurrentAreaMap, [box], [], content!));
            string stopped;
            try
            {
                ((IViewerPadPagesHost)this).HeroItems.Answers.Begin(); posted = _messageLog.LastPosted;
                stopped = ItemAimHost.Use(gears, _inventoryHost.UseFacts(session, gears, _areaKitUse)! with { UseScript = true }, AreaUseScriptHost.EntityId(box), null);
            }
            finally { _useScriptHost = null; Flag(GearsFlag, false); }
            await Shot("stops");
            Require(LastItemUseForSelfTest is { Step: AiItemUseStep.ScriptStopped }, $"the script stopped the use: {LastItemUseForSelfTest?.Step} {stopped}");
            var stops = Line(posted, "the script that stops the use");
            Require(stopped.Contains(stops, StringComparison.Ordinal) && stops != goesOn, $"the stopped use has its own line: '{stopped}'");
            GD.Print($"{SlotUseCode} slot-use script lines goes-on={goesOn.Length} stops={stops.Length} characters");

            // 5. A round.
            string[] drinks = [Give(), Give()];
            Put(drinks[0]);
            var world = AreaCombatWorldNow();
            Require(session.QueryCombatRound() is null && session.StartCombatRound(session.Version, world).Disposition == GameSessionDisposition.Changed, "a round starts");
            for (var i = 0; i < 64 && session.QueryCombatRound() is { Actor.IsHero: false } other; i++) session.EndCombatTurn(session.Version, other.Actor, world);
            Require(session.QueryCombatRound() is { Actor.IsHero: true }, "the hero's subturn came");
            var points = session.QueryCombatRound()!.ActionPoints;
            _lastItemUse = null; PressKey(shift: true);
            Used(drinks[1], "the key in a round");
            var left = session.QueryCombatRound() is { Actor.IsHero: true } now ? now.ActionPoints : -1;
            Require(left == points - TurnBasedRules.UseItemCost, $"the use cost 4 once: {points} -> {left}");
            session.EndCombatTurn(session.Version, session.QueryCombatRound()!.Actor, world);
            var turn = "NONE (no other participant)";
            if (session.QueryCombatRound() is { Actor.IsHero: false })
            {
                _lastItemUse = null; PressKey(shift: true);
                Require(LastItemUseForSelfTest is null && Held(drinks[0]), "the key is refused on another's turn");
                OpenInventory();
                Require(InventoryOpen, "the bag opens on another's turn");
                Click(shift: true);
                Require(LastItemUseForSelfTest is { Gate: AreaItemUseGate.NotHeroTurn } && Held(drinks[0]) && InventoryOpen, $"the click is refused on another's turn and the bag stays: open={InventoryOpen} {LastItemUseForSelfTest?.Message}");
                session.SelectRules(RuleMode.Original);
                Click(shift: true);
                Used(drinks[0], "the original's click");
                Require(!InventoryOpen, "the original's click takes the bag away");
                turn = "key and click refused, Original's click used";
            }
            GD.Print("ARC-UI-6588 native-smoke slot-use PASS " + System.Text.Json.JsonSerializer.Serialize(new { Map = _readyMapName, Potion = number, Written = read, Points = points, Left = left, OthersTurn = turn }));
        }
        finally
        {
            StripShift(false);
            if (session.QueryCombatRound() is not null) session.EndCombatRound(session.Version);
            session.SelectRules(rules);
            if (ReadingOpen) CloseReadingByPlayer();
            if (InventoryOpen) EndInventory();
            CancelTargetModes("the smoke ended");
            for (var i = 0; i < entries.Length; i++) { if (entries[i].IsEmpty) session.ClearHotkey(session.Version, i); else session.AssignHotkey(session.Version, i, entries[i]); }
            session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
            if (scaled) _areaSmokeTime = (_areaSmokeTime + 19) / 20;
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus; _gameBarForSelfTest = barForSelfTest;
            _worldFocused = focused; RestoreWorldTestTime(testTime);
            PublishWorldSelection();
        }
    }
}
