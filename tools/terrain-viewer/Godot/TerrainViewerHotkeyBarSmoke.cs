using Arcanum.Data;
using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Scripting.Dialog;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Hotkeys;
using Arcanum.Simulation.Magic;
using Arcanum.World;
using Godot;
using Arcanum.World.Tests;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-UI-027 native observation, inside the cast stage (a hero who knows <spell>; an automated run, which draws the bars only because
    // this smoke asks): pointer events go through the window's GUI. The bar shows the game's slot art; a right press on the spell's button
    // in the pane and a right release over slot 2 put the spell there with its icon; a left click on slot 2 opens the spell's cursor; a right
    // drag from slot 2 to slot 6 moves it and one from slot 6 off the bar empties it; an item entry shows its icon (ARC-UI-032: the
    // inventory art or the type icon, no name) and its count, and every item the hero holds has an icon; the latest recent action's button
    // shows its icon and a click on it opens its cursor with the bar's button sounds.
    private async Task RunAreaHotkeyBarSmokeAsync(GameSessionOwner session, int spell)
    {
        static void Require(bool value, string why) { if (!value) { GD.Print("ARC-UI-027 hotkey-bar smoke FAIL " + why); throw new InvalidOperationException("ARC-UI-027 hotkey-bar smoke: " + why); } }
        var barForSelfTest = _gameBarForSelfTest;
        _gameBarForSelfTest = true; _gameBarSoundsForSelfTest.Clear();
        try
        {
            async Task Frames(int count)
            {
                for (var i = 0; i < count; i++)
                {
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                }
            }
            // ARC-UI-3902: the engine can take a hover, and with it a held press, away at any frame (see BarSmokePointer): no frame runs between a motion and what it
            // writes, nor between a press and its release.
            void Button(Vector2 at, MouseButton button, bool pressed)
            {
                GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at });
                GetViewport().PushInput(new InputEventMouseButton
                {
                    ButtonIndex = button, Pressed = pressed, Position = at, GlobalPosition = at,
                    ButtonMask = pressed ? (button == MouseButton.Left ? MouseButtonMask.Left : MouseButtonMask.Right) : 0,
                });
            }
            async Task Drag(Vector2 from, Vector2 to) { Button(from, MouseButton.Right, true); Button(to, MouseButton.Right, false); await Frames(1); }
            async Task Click(Vector2 at) { Button(at, MouseButton.Left, true); Button(at, MouseButton.Left, false); await Frames(1); }
            // ARC-UI-035: a pointer move onto a slot or button (its enter message: from off the bar first, as the pointer may rest on it
            // already) after the log's quiet time, and one away from the bar.
            var away = new Vector2(40, 120);
            void Hover(Vector2 at, Vector2? from = null)
            {
                var start = from ?? away;
                GetViewport().PushInput(new InputEventMouseMotion { Position = start, GlobalPosition = start });
                _messageClockShiftForSelfTest += AreaMessageLog.QuietMilliseconds + 1;
                if (at != away) GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at });
                // The rest is told here, so none comes frames later, when a pane has opened.
                _gameBarPanel?.RestForSelfTest();
            }
            var hovers = new List<string>();
            Texture2D? SpellArt(int number) => HotkeyBarRules.SpellIcon(number) is { } art ? Art(art)?[0] : null;

            CancelSpellTargeting(null);
            foreach (var slot in Enumerable.Range(0, HotkeyBarRules.Entries)) session.ClearHotkey(session.Version, slot);
            await Frames(3);
            Require(_gameBarPanel is { Visible: true } && _hotkeyBarView is { } && _hotkeyBarContent is { } content && content.ReadyCount == AreaHotkeyBarContent.ArtNumbers.Count,
                "the bar shows with its art: " + _hotkeyBarContent?.Detail);
            var view = _hotkeyBarView!;
            // The bars exist only from here in an automated run (they show because this smoke asks).
            var log = _gameBarPanel!.MessageLog;
            Require(Enumerable.Range(0, HotkeyBarRules.Entries).All(i => view.SlotArtForSelfTest(i) == Art(HotkeyBarRules.SlotArt)![0] || (view._kitStrip && view._look?.Slots[i] is null or { Icon: null, StandIn: null, Count: null } && view.SlotArtForSelfTest(i) is null)), "every slot draws HKSlt1 (over the kit's strip an empty one its well)");
            // ARC-UI-1821: the opt-in window-art part (ARC_AREA_WINDOW_ART): the slot art draws as the mode under test says (the strip's own device scale, again in a 1600 x 1200 window).
            if (WindowArtSmokeRequested)
            {
                await WindowArtSmokeAsync("hotkey-slot", () => Art(HotkeyBarRules.SlotArt)?[0] is HdInterfaceTexture slot ? [slot] : [], [HotkeyBarRules.SlotArt],
                    () => Art(HotkeyBarRules.SlotArt) is not null);
                await Frames(3);
            }

            // ARC-UI-053: the spell pane in the bottom strip (bar mode 1): its background, the colleges the hero has a rank in, the press of
            // the spell's college shows that college's known spells as icons, entering a button names it in the mode's text area, and the
            // release over the spell's icon activates it (the bar's button sounds).
            await RunSpellPaneStripSmokeAsync(session, spell, Frames, Click, Hover);
            // ARC-UI-2304: the magick weapon button and pane (bar mode 8) in the bottom strip.
            await RunWeaponPaneStripSmokeAsync(session, Frames, Click, Hover);

            // A right drag from the spell pane onto slot 2 (the spell's college selected).
            _spellCollege = spell / SpellPaneRules.Ranks;
            RestPointerOnStrip();
            ShowSpellPane();
            await Frames(3);
            var paneButton = _spellBarView!.SpellCentreForSelfTest(spell);
            Require(paneButton is not null && _spellPane!.SpellButtonCentreForSelfTest(spell) is null, $"the strip, not the diagnostic pane, shows spell {spell}");
            await CaptureHeldIconAsync("spell-pane", _spellBarView!.SpellControlForSelfTest(spell), () => _spellBarView!.SpellArtForSelfTest(spell % SpellPaneRules.Ranks), Frames);
            Button(paneButton!.Value, MouseButton.Right, true);
            Require(_hotkeyDrag is { Kind: HotkeyDragSourceKind.Spell } && view.GhostShownForSelfTest(), "a right press on the pane's spell starts a drag with its icon");
            await Frames(2);
            RequireIconOnPointer(view, "spell pane's spell", Require);
            Button(view.SlotCentreForSelfTest(2), MouseButton.Right, false);
            Require(_hotkeyDrag is null && session.QueryHotkeys().Entries[2] == HotkeyEntry.ForSpell(spell), "the release over slot 2 put the spell there: " + _hotkeyNotice);
            await Frames(1);
            Require(view.IconForSelfTest(2) is { } icon && icon == SpellArt(spell), "slot 2 shows the spell's icon");
            _spellPane!.HidePane();
            await Frames(2);

            // ARC-UI-035: entering slot 2 shows the spell's hint (college icon, name, willpower and cost lines, description); leaving takes it away.
            Hover(view.SlotCentreForSelfTest(2));
            Require(!_messageLog.PaneMode && log.ShownKindForSelfTest() == AreaMessageKind.SpellHint && log.IconForSelfTest() == Arcanum.Presentation.Hud.HotkeyBarRules.CollegeIcon(spell / 5)
                && log.DrawnTextsForSelfTest() >= 3, $"entering slot 2 shows the spell's hint: {log.ShownKindForSelfTest()} texts={log.DrawnTextsForSelfTest()}");
            // ARC-DEV-060: a system pointer move (one parsed as the system's, off the bar) never reaches an automated run's GUI.
            var dropped = AutomatedPointerGate.Dropped;
            Godot.Input.ParseInputEvent(new InputEventMouseMotion { Position = away, GlobalPosition = away });
            Godot.Input.FlushBufferedEvents();
            Require(AutomatedPointerGate.Dropped > dropped && log.ShownKindForSelfTest() == AreaMessageKind.SpellHint, "a system pointer move kept slot 2's hint");
            hovers.Add($"spell texts={log.DrawnTextsForSelfTest()}");
            Hover(away);
            Require(log.ShownKindForSelfTest() != AreaMessageKind.SpellHint, "leaving slot 2 takes the hint away");
            // A skill-bar button's entry: its skill's hint; in the spells pane's mode only its name, in the pane's text area.
            Require(session.AssignHotkey(session.Version, 4, HotkeyEntry.ForSkill(SkillBarButton.Prowling)).Disposition == GameSessionDisposition.Changed, "prowling goes on entry 4");
            await Frames(2);
            Hover(view.SlotCentreForSelfTest(4));
            Require(log.ShownKindForSelfTest() == AreaMessageKind.SkillHint && log.DrawnTextsForSelfTest() >= 1 && log.IconForSelfTest() == 444,
                $"entering slot 4 shows the skill's hint: {log.ShownKindForSelfTest()} texts={log.DrawnTextsForSelfTest()}");
            hovers.Add($"skill texts={log.DrawnTextsForSelfTest()}");
            Hover(away);
            ShowSpellPane();
            await Frames(3);
            Require(_messageLog.PaneMode, "the spell pane holds the window");
            // From the gap between slots 4 and 5: a move above the strip would give the window back to the log (ML8).
            Hover(view.SlotCentreForSelfTest(4), (view.SlotCentreForSelfTest(4) + view.SlotCentreForSelfTest(5)) / 2);
            Require(_messageLog.PaneMode, "the pane still holds the window");
            Require(log.PaneNameForSelfTest() == _gameBarContent!.Texts.SkillButtonName(0) && log.ShownKindForSelfTest() is null,
                $"in the spells mode only the name is written: '{log.PaneNameForSelfTest()}'");
            // Leaving to the gap (inside the strip) keeps the name (0x550720 acts in the message mode only); hiding the pane takes it.
            var gap = (view.SlotCentreForSelfTest(4) + view.SlotCentreForSelfTest(5)) / 2;
            GetViewport().PushInput(new InputEventMouseMotion { Position = gap, GlobalPosition = gap });
            Require(_messageLog.PaneMode && log.PaneNameForSelfTest().Length > 0, "leaving the slot in the pane mode keeps the name");
            _spellPane.HidePane();
            await Frames(3);
            Require(!_messageLog.PaneMode && log.PaneNameForSelfTest().Length == 0, "the pane's name goes with the pane");
            Hover(away);
            session.ClearHotkey(session.Version, 4);

            // While slot 2 is dragged its key skips it (HK8, HK15); a right release on the slot itself ends the drag with no change.
            var keyed = _hotkeyActivations;
            Button(view.SlotCentreForSelfTest(2), MouseButton.Right, true);
            HotkeyKey(Key.Key3);
            Require(_hotkeyDrag is not null && _hotkeyActivations == keyed && _spellTargeting is null, "the key 3 skipped the dragged entry: " + _hotkeyNotice);
            Button(view.SlotCentreForSelfTest(2), MouseButton.Right, false);
            Require(_hotkeyDrag is null && session.QueryHotkeys().Entries[2] == HotkeyEntry.ForSpell(spell), "the drop on its own slot changed nothing");

            // A left click on slot 2 activates it.
            var activations = _hotkeyActivations;
            await Click(view.SlotCentreForSelfTest(2));
            Require(_spellTargeting?.Spell == spell && _hotkeyActivations == activations + 1, "a click on slot 2 opened the spell's cursor: " + _hotkeyNotice);
            CancelSpellTargeting(null);

            // ARC-UI-2068 (DB2, 0x54FCF0): the bars stay under the dialog (Original) and the slots are not blocked: a click on an entry ends the dialog and then acts
            // (the spell's cursor opens only with no window open, so it shows the order), a click on an empty entry leaves the dialog, the A key does the same as a click.
            {
                var priorRules = session.Rules.Mode;
                Require(session.SelectRules(RuleMode.Original) != GameSessionDisposition.Rejected, "Original rules selected for the dialog step");
                try
                {
                    IDisposable OpenBarDialog()
                    {
                        var dialogSession = ConversationSessionFixture.Create();
                        var state = new AreaConversationState(dialogSession, new(1), ["oid:synthetic-0"], 50);
                        var dialog = DialogConversation.Start(DlgReader.Read(System.Text.Encoding.Latin1.GetBytes(TerrainViewerSelfTest.DigitDialog)),
                            new DialogConversationRequest(new DialogNodeId(1),
                                new DialogParticipants(new DialogId(5), AreaConversationState.PcParticipant, AreaConversationState.Npc(0)),
                                new DialogScriptLine(4), AreaConversationProfile.Diagnostic.Pc, AreaConversationProfile.Diagnostic.Names),
                            new DialogConversationPorts(state, state, dialogSession.Flags, state));
                        ShowConversationPanel("Hotkey dialog", dialog, null);
                        return dialogSession;
                    }
                    var emptySlot = Enumerable.Range(0, 10).First(i => session.QueryHotkeys().Entries[i].IsEmpty);
                    using (OpenBarDialog())
                    {
                        await Frames(2);
                        Require(ConversationOpen && _gameBarPanel is { Visible: true }, "the dialog is open and the bars stay");
                        var before = _hotkeyActivations;
                        await Click(view.SlotCentreForSelfTest(emptySlot));
                        Require(ConversationOpen && _hotkeyActivations == before, "a click on an empty entry leaves the dialog open: " + _hotkeyNotice);
                        await Click(view.SlotCentreForSelfTest(2));
                        Require(!ConversationOpen && _spellTargeting?.Spell == spell && _hotkeyActivations == before + 1, "a click on slot 2 ended the dialog, then opened the spell's cursor: " + _hotkeyNotice);
                        CancelSpellTargeting(null);
                    }
                    using (OpenBarDialog())
                    {
                        await Frames(2);
                        var before = _hotkeyActivations;
                        HotkeyKey(Key.A);
                        Require(!ConversationOpen && _spellTargeting?.Spell == session.QueryHotkeys().Recent[0].Index && _hotkeyActivations == before + 1, "the A key ended the dialog, then opened the latest action's cursor: " + _hotkeyNotice);
                        CancelSpellTargeting(null);
                    }
                    // The latest recent action's button ends the dialog too.
                    using (OpenBarDialog())
                    {
                        await Frames(2);
                        var before = _hotkeyActivations;
                        await Click(view.RecentCentreForSelfTest(0));
                        Require(!ConversationOpen && _spellTargeting is not null && _hotkeyActivations == before + 1, "the recent-action button ended the dialog, then opened its cursor: " + _hotkeyNotice);
                        CancelSpellTargeting(null);
                    }
                    // A skill entry: the prowling button toggles after the dialog ended (0x579FA0 pops it first); a second click puts it back.
                    Require(session.AssignHotkey(session.Version, emptySlot, HotkeyEntry.ForSkill(SkillBarButton.Prowling)).Disposition == GameSessionDisposition.Changed, "prowling goes on an entry");
                    await Frames(2);
                    using (OpenBarDialog())
                    {
                        await Frames(2);
                        var concealed = HeroConcealed;
                        await Click(view.SlotCentreForSelfTest(emptySlot));
                        Require(!ConversationOpen && HeroConcealed != concealed, "a click on the prowling entry ended the dialog and toggled prowling: " + _hotkeyNotice);
                    }
                    await Click(view.SlotCentreForSelfTest(emptySlot));
                    session.ClearHotkey(session.Version, emptySlot);
                    // ARC-UI-2086 (0x579FA0 row 3, 0x57BC70 with the inventory bit): the two entries that open the inventory window skip the pop of their own opener, but the inventory
                    // opener 0x572240 → 0x572510 pops the dialog just before it pushes mode 8, so the dialog ends and the window opens in its place (never stays below it).
                    Require(session.AssignHotkey(session.Version, emptySlot, HotkeyEntry.ForSkill(SkillBarButton.Repair)).Disposition == GameSessionDisposition.Changed, "repair goes on an entry");
                    await Frames(2);
                    using (OpenBarDialog())
                    {
                        await Frames(2);
                        var before = _hotkeyActivations;
                        await Click(view.SlotCentreForSelfTest(emptySlot));
                        Require(!ConversationOpen && _interfaceWindows.Stack.Current == InterfaceMode.Inventory && _hotkeyActivations == before + 1,
                            $"a click on the repair entry ended the dialog and opened the inventory window (stack {StackText()}): " + _hotkeyNotice);
                        EndInventory();
                        Require(!AnyWindowOpen, "the inventory window closed again");
                    }
                    session.ClearHotkey(session.Version, emptySlot);
                    var inventorySpell = _spellRecords?.FirstOrDefault(r => r.Data.Enabled && r.Areas.Length > 0 && SpellUiRules.TargetsInventory(r.Areas[0].Targets));
                    if (inventorySpell is null) GD.Print("ARC-UI-2086 native-smoke hotkey-dialog inventory-spell SKIP (no spell with the inventory bit in the spell data)");
                    else
                    {
                        Require(session.AssignHotkey(session.Version, emptySlot, HotkeyEntry.ForSpell(inventorySpell.Data.Number)).Disposition == GameSessionDisposition.Changed, "the inventory spell goes on an entry");
                        await Frames(2);
                        session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Fatigue = 1000 });
                        using (OpenBarDialog())
                        {
                            await Frames(2);
                            var before = _hotkeyActivations;
                            await Click(view.SlotCentreForSelfTest(emptySlot));
                            Require(!ConversationOpen && WindowOpen(InterfaceMode.Inventory) && _hotkeyActivations == before + 1,
                                $"a click on the inventory spell's entry ended the dialog and opened the inventory window (stack {StackText()}): " + _hotkeyNotice);
                            CancelSpellTargeting(null);
                            if (AnyWindowOpen) CloseOtherInterfaceWindows();
                            Require(!AnyWindowOpen, "no window is left: " + StackText());
                        }
                        session.ClearHotkey(session.Version, emptySlot);
                    }
                    GD.Print("ARC-UI-2068 native-smoke hotkey-dialog PASS");
                }
                finally { session.SelectRules(priorRules); }
            }

            // A right drag between slots moves the entry; one off the bar empties it.
            await Drag(view.SlotCentreForSelfTest(2), view.SlotCentreForSelfTest(6));
            Require(session.QueryHotkeys().Entries[6] == HotkeyEntry.ForSpell(spell) && session.QueryHotkeys().Entries[2].IsEmpty, "the drag moved slot 2 to slot 6: " + _hotkeyNotice);
            await Frames(1);
            Require(view.IconForSelfTest(6) == SpellArt(spell) && view.IconForSelfTest(2) is null, "the icon moved with it");
            await Drag(view.SlotCentreForSelfTest(6), new Vector2(40, 120));
            Require(session.QueryHotkeys().Entries[6].IsEmpty && !view.GhostShownForSelfTest(), "the drag off the bar emptied slot 6: " + _hotkeyNotice);

            // ARC-UI-5392: the picture a drag shows on the pointer.
            await CheckHotkeyDragPictureAsync(session, view, Frames, Require);

            // An item entry: its name stands in for the icon (not ready) and its count is printed.
            // A hero whose kit is all worn lends a worn piece other than the weapon for the check and wears it again after.
            var worn = session.QueryEquipment().Worn.ToDictionary(w => w.Entity, w => w.Slot, StringComparer.Ordinal);
            var held = session.QueryHeroKit().Select(kit => (kit.Entity, kit.Kind)).Concat(session.QueryPcInventory().Select(pc => (pc.Entity, pc.Kind)))
                .Where(item => item.Kind.Type is not (SessionItemType.Ammo or SessionItemType.Gold)).ToArray();
            // ARC-DEV-326 (HK22): an item whose examine script answers "skip default" has no item window (the hover describes nothing), so the check takes the first unworn item whose examine lets the description follow.
            bool ExaminePasses(string entity) => ItemMapRow(entity) is { } examined ? ExamineAllows(examined) : ExamineAllowsMade(session, entity);
            var item = held.Where(h => !worn.ContainsKey(h.Entity)).Select(h => h.Entity).FirstOrDefault(ExaminePasses);
            Arcanum.Simulation.Equipment.EquipmentSlot? lent = null;
            if (item is null && held.FirstOrDefault(h => worn.TryGetValue(h.Entity, out var at) && at != Arcanum.Simulation.Equipment.EquipmentSlot.Weapon).Entity is { } piece)
            {
                lent = worn[piece];
                Require(session.Unequip(session.Version, lent.Value, _ => SessionInsertVerdict.Accepted).Disposition == GameSessionDisposition.Changed, $"{piece} taken off for the item entry");
                item = piece;
            }
            string? itemCount = null, itemIcon = null;
            // ARC-UI-032: every item the hero holds (kit, taken, made) gets an icon: its inventory art or its type icon.
            var icons = session.QueryHeroKit().Select(h => h.Entity).Concat(session.QueryPcInventory().Select(h => h.Entity))
                .Concat(session.QueryMadeItems().Select(h => h.Entity)).Select(entity => (entity, HotkeyItemIcon(entity))).ToArray();
            var missing = icons.Where(pair => pair.Item2.Icon is not { Length: > 0 }).Select(pair => $"{pair.entity} ({pair.Item2.Detail})").ToArray();
            Require(icons.Length > 0 && missing.Length == 0, $"every held item has an icon ({icons.Length} items): {string.Join("; ", missing)}");
            var inventoryArts = icons.Count(pair => !pair.Item2.Detail.StartsWith("type icon", StringComparison.Ordinal));
            if (item is not null)
            {
                Require(session.AssignHotkey(session.Version, 3, HotkeyEntry.ForItem(item)).Disposition == GameSessionDisposition.Changed, $"item {item} goes on entry 3");
                await Frames(2);
                itemCount = view.CountForSelfTest(3);
                Require(itemCount == session.QueryHotkeyCount(3)?.ToString(System.Globalization.CultureInfo.InvariantCulture), $"slot 3 shows the count '{itemCount}'");
                // ARC-UI-032: the item's icon, not its name (HK17, HK18).
                var shown = HotkeyItemIcon(item);
                var slotIcon = view.IconForSelfTest(3);
                Require(slotIcon is not null && shown.Icon is { Length: > 0 } frames && slotIcon == frames[0] && view.StandInForSelfTest(3).Length == 0,
                    $"slot 3 shows the item's icon, not its name '{view.StandInForSelfTest(3)}': {shown.Detail}");
                Require(slotIcon!.GetWidth() <= HotkeyBarRules.IconSize && slotIcon.GetHeight() <= HotkeyBarRules.IconSize || shown.Detail.StartsWith("type icon", StringComparison.Ordinal),
                    $"an icon larger than a slot is a type icon: {slotIcon.GetWidth()}×{slotIcon.GetHeight()} {shown.Detail}");
                itemIcon = shown.Detail;
                // ARC-UI-035: entering the item's slot draws its item window (its type icon and its name).
                Hover(view.SlotCentreForSelfTest(3));
                Require(log.ShownKindForSelfTest() == AreaMessageKind.Item && log.IconForSelfTest() is not null && log.DrawnTextsForSelfTest() == ItemWindowTextsForSelfTest && ItemWindowLinesForSelfTest is { Weight.Length: > 0 },
                    $"entering slot 3 draws the item window: {log.ShownKindForSelfTest()} icon={log.IconForSelfTest() is not null} texts={log.DrawnTextsForSelfTest()}");
                hovers.Add($"item colour={log.FirstTextColourForSelfTest().ToHtml(false)}");
                Hover(away);
                Require(log.ShownKindForSelfTest() != AreaMessageKind.Item, "leaving slot 3 takes the item window away");
                // ARC-UI-087 (HK15, 0x573630): an item entry dragged off the bar leaves its item on the game cursor and the entry empty.
                await Drag(view.SlotCentreForSelfTest(3), new Vector2(40, 120));
                var heldOff = GameCursorItemForSelfTest == item;
                Require(session.QueryHotkeys().Entries[3].IsEmpty && !view.GhostShownForSelfTest() && (heldOff || (_hotkeyNotice ?? "").Contains("not thrown", StringComparison.Ordinal)),
                    $"the item entry dragged off the bar emptied it and put {item} on the cursor: {_hotkeyNotice}");
                Require(!heldOff || _gameCursorItem is { Dragged: true }, "it is held as a dragged item");
                if (heldOff) PutBackGameCursorItem("smoke");
                GD.Print($"ARC-UI-087 native-smoke hotkey-lift PASS item={item} held={heldOff} notice={_hotkeyNotice}");
                session.ClearHotkey(session.Version, 3);
                if (lent is { } slot) Require(WearFromHotkey(session, item, slot) is null, $"{item} worn again");
            }
            else GD.Print("ARC-UI-027 hotkey-bar smoke: the hero holds no item for an item entry");

            // Releases over the bar with something on the game cursor (ledger ARC-UI-6502): coins go back on a slot and beside it, another item only with the right button.
            if (session.QueryGold() < 1) session.GiveGoldToHero(session.Version, 5);
            var beside = view.SlotCentreForSelfTest(4) + new Vector2(0, 40) * _gameBarPanel!.Factor;
            foreach (var (name, at) in new[] { ("an empty slot", view.SlotCentreForSelfTest(3)), ("the bar beside the slots", beside) })
            {
                Require(HoldItemOnGameCursor(SessionHeroGrid.GoldEntity, "smoke") is null, $"the coins are on the cursor: {_heldThrowNotice}");
                _itemSounds.Clear();
                await Click(at);
                Require(_gameCursorItem is null, $"coins released over {name} go back");
                RequireHeardItemSounds($"coins released over {name}", $"drop {SessionHeroGrid.GoldEntity}");
            }
            var plain = HoldForPutBackSounds(session) ?? throw new InvalidOperationException("ARC-UI-6502: the hero holds nothing that can be lifted");
            await Click(beside);
            Require(_gameCursorItem is { Dragged: true } && _gameCursorItem.Item == plain, "another item stays on the cursor after a left click beside the slots, as a dragged one");
            RequireHeardItemSounds("another item released beside the slots");
            await Drag(beside, beside);
            Require(_gameCursorItem is null, "a right release over the bar puts it back");
            RequireHeardItemSounds("a right release over the bar", $"drop {plain}");
            GD.Print("ARC-UI-6502 releases over the bar PASS");

            // The latest recent action's button: its icon, and a click activates it with the button sounds.
            var latest = session.QueryHotkeys().Recent[0];
            Require(latest.Kind == HotkeyKind.Spell, "the latest recent action is a spell: " + latest);
            await Frames(1);
            Require(view.RecentArtForSelfTest(0) == SpellArt(latest.Index), "the recent-action button shows the spell's icon");
            // ARC-UI-035: entering the recent-action button shows its spell's hint.
            Hover(view.RecentCentreForSelfTest(0));
            Require(log.ShownKindForSelfTest() == AreaMessageKind.SpellHint, "entering the recent action shows its hint: " + log.ShownKindForSelfTest());
            hovers.Add("recent spell");
            Hover(away);
            await CaptureHeldIconAsync("recent-spell", view.RecentControlForSelfTest(0), () => view.RecentArtForSelfTest(0), Frames);
            _gameBarSoundsForSelfTest.Clear();
            activations = _hotkeyActivations;
            await Click(view.RecentCentreForSelfTest(0));
            Require(_spellTargeting?.Spell == latest.Index && _hotkeyActivations == activations + 1, "a click on the recent action opened its cursor: " + _hotkeyNotice);
            Require(_gameBarSoundsForSelfTest.Select(s => s.Id).SequenceEqual([AreaGameBarLayout.PressSound, AreaGameBarLayout.ReleaseSound]),
                "the button played 3000 then 3001: " + string.Join(",", _gameBarSoundsForSelfTest.Select(s => s.Id)));
            CancelSpellTargeting(null);
            // ARC-UI-1113: the skill pane in the bottom strip (bar mode 2) and the key K.
            await RunSkillPaneStripSmokeAsync(session, Frames, Click, Hover, Button);
            GD.Print($"ARC-UI-027 native-smoke hotkey-bar PASS spell={spell} item={item ?? "-"} count={itemCount ?? "-"} recent={latest.Index} art={_hotkeyBarContent!.ReadyCount}");
            GD.Print($"ARC-UI-035 native-smoke hotkey-hover PASS {string.Join("; ", hovers)} described={_hotkeyDescriptionsForSelfTest}");
            GD.Print($"ARC-UI-032 native-smoke hotkey-item-icons PASS items={icons.Length} inventory-art={inventoryArts} type-icon={icons.Length - inventoryArts} slot3={itemIcon ?? "-"}");
        }
        finally
        {
            HideHotkeyBar(); _spellPane?.HidePane();
            _gameBarForSelfTest = barForSelfTest; _messageClockShiftForSelfTest = 0;
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }
}
