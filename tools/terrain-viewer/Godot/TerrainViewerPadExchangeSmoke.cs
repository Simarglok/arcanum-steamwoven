using Arcanum.Data.Written;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // What both sides hold, without the places: a move by the pad and by the mouse must agree on it, and on the places of the hero's bag.
    private string PadSides(string holder) => string.Join(" ", _areaSession!.QueryHolderItems(holder)!.Select(item => $"{item.Entity}:{item.Facts.Quantity}").Order(StringComparer.Ordinal)) + "|" + PadBagState() + "|" + _areaSession.QueryGold();

    // A container near the start, opened as after a press on it; one that a lock or a script keeps shut shows its window all the same.
    private async Task<string> PadOpenSearchAsync(Action<bool, string> require, Func<int, Task> frames)
    {
        var target = SteamwovenLootTarget();
        require(target is not null, "a container to search");
        OpenContainer(target!);
        if (!InventoryOpen) OpenInventory(target!.Entity);
        await frames(2);
        require(InventoryOpen && _pad.Layers.Top is PadExchangePage && _pad.Canvas is { Visible: true }, "the search has its page: " + StackText());
        return target!.Entity;
    }

    // The window over the world shows one side at a time: LT leads to theirs, RT to the hero's.
    private async Task PadSideAsync(string id, Func<int, Task> frames)
    {
        if (_pad.Layers.Top is PadExchangePage { Layer.CoversWorld: false } && _pad.Layers.Top.Elements().All(element => element.Id != id))
            await PadTriggerAsync(id.StartsWith("mine ", StringComparison.Ordinal) ? JoyAxis.TriggerRight : JoyAxis.TriggerLeft, frames);
    }

    // A window that went away under its question, and is opened again, tells nothing of it; and the lines printed before are gone, with the mouse too.
    private async Task PadForgetsAsync(string look, Action<bool, string> require, Func<int, Task> frames, Action close, Func<Task> open)
    {
        var answers = ((IViewerPadPagesHost)this).HeroItems.Answers;
        require(_pad.Layers.Top is PadAmountPage && answers.Asked, $"{look}: a question to leave open: {StackText()}");
        answers.Print([new(0, 0, 0, "pad smoke: a line of the act before")]);
        close(); await frames(2);
        require(!AnyWindowOpen && PadWorldShown(), $"{look}: the window is gone with its question: {StackText()}");
        await open(); await frames(2);
        require(!answers.Asked && answers.Printed.Count == 0 && string.IsNullOrEmpty(_pad.Layers.Notice!()), $"{look}: the next opening tells nothing of it: {answers.Asked} {answers.Printed.Count} '{_pad.Layers.Notice!()}'");
    }

    // A search by the pad beside the same moves by the mouse's own releases.
    private async Task PadSearchAsync(string look, Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<Task> mouse, Func<bool> drawn)
    {
        var (session, things) = (_areaSession!, PadBagThings(require));
        var (layers, holder) = (_pad.Layers, await PadOpenSearchAsync(require, frames));
        var panel = _inventoryPanel!;
        PadElement The(string id) => layers.Top.Elements().Single(element => element.Id == id);
        async Task Go(string id) { await PadSideAsync(id, frames); layers.SetFocus(id); await frames(2); require(layers.Focus == id, $"{look}: the focus is on {id}: {layers.Focus}"); }
        bool InBag(string item) => session.QueryHeroGrid().Items.Any(placed => placed.Entity == item);
        void Mouse(PadExchangeOrder order, string item) => panel._area.RightReleaseAt(order == PadExchangeOrder.Give ? AreaInventoryGridArea.CellCentre(panel.CurrentView!.Grid.Single(placed => placed.Entity == item).Slot) : LootAt(item));
        Vector2 LootAt(string item)
        {
            panel._area.SetBodyDoll(false);
            var at = panel.CurrentView!.LootGrid.Single(placed => placed.Entity == item).Location;
            panel._area.ScrollLoot(at / 10 - panel._area.LootScroll);
            return new(AreaLootArtLayout.GridX + (at % 10 + .5f) * AreaLootArtLayout.CellPixels, AreaLootArtLayout.GridY + (at / 10 - panel._area.LootScroll + .5f) * AreaLootArtLayout.CellPixels);
        }

        var (weapon, start) = (things["weapon"], PadSides(holder));
        var named = _inventoryHost!.ItemName(session, weapon, _hoverNames?.Catalog);
        await Go("mine " + weapon); await press(JoyButton.A);
        require(session.QueryHolderItems(holder)!.Any(item => item.Entity == weapon) && !InBag(weapon) && layers.Focus!.StartsWith("mine ", StringComparison.Ordinal) && layers.Notice!() == $"You put {named} in",
            $"{look}: A puts the thing in: '{layers.Notice!()}' {layers.Focus}");
        var given = PadSides(holder);
        await Go("theirs " + weapon);
        await press(JoyButton.A);
        require(InBag(weapon), $"{look}: A takes it: {_inventoryStatus}");
        var taken = PadSides(holder);
        Mouse(PadExchangeOrder.Give, weapon); await frames(3);
        require(PadSides(holder) == given, $"{look}: the right button puts in the same: {PadSides(holder)} / {given}");
        Mouse(PadExchangeOrder.Take, weapon); await frames(3);
        require(PadSides(holder) == taken, $"{look}: and takes the same: {PadSides(holder)} / {taken}");

        // Coins ask how many on their way in and go whole on their way out.
        if (session.QueryGold() < 25) { session.GiveGoldToHero(session.Version, 25); panel.Render(InventoryView(holder), ""); }
        var gold = session.QueryGold();
        await Go("mine " + SessionHeroGrid.GoldEntity); await press(JoyButton.A);
        require(layers.Top is PadAmountPage && session.QueryGold() == gold, $"{look}: the coins ask how many: {StackText()}");
        // What the game says while the question stands is not the answer to it.
        _messageLog.Post(AreaMessageEntry.Text(AreaMessageKind.Curse, "pad smoke: a message before the answer"), MessageLogNow); await frames(2);
        await press(JoyButton.DpadUp); await press(JoyButton.A);
        require(session.QueryGold() == gold - 10 && layers.Top is PadExchangePage && layers.Notice!() == "You put 10 gold in", $"{look}: ten go in: {session.QueryGold()} of {gold} '{layers.Notice!()}'");
        var pile = session.QueryHolderItems(holder)!.Single(item => item.Facts.Kind.Type == SessionItemType.Gold).Entity;
        await Go("theirs " + pile);
        require(The(PadExchangePage.Answer).Text == "It joins what you have", $"{look}: the coins join the pile: {The(PadExchangePage.Answer).Text}");
        await press(JoyButton.A);
        require(session.QueryGold() >= gold && layers.Top is PadExchangePage, $"{look}: they come back at once: {session.QueryGold()} of {gold}");

        // The question goes away with its window.
        await Go("mine " + SessionHeroGrid.GoldEntity); await press(JoyButton.A);
        await PadForgetsAsync(look, require, frames, EndInventory, async () => await PadOpenSearchAsync(require, frames));

        // Worn from the container at once: what was worn there lies in the bag, and the window's cursor is empty.
        var worn = session.QueryEquipment().Worn.ToArray();
        await Go("mine " + weapon); await press(JoyButton.A);
        await Go("theirs " + weapon); await press(JoyButton.X);
        layers.SetFocus("do Wear at once"); await frames(2); await press(JoyButton.A);
        require(session.QueryEquipment().Worn.Any(item => item.Entity == weapon && item.Slot == EquipmentSlot.Weapon) && panel.Held is null && layers.Notice!() == $"You now wear {named}", $"{look}: the menu wears it at once: '{layers.Notice!()}' {_inventoryStatus}");
        TakeOffItem(EquipmentSlot.Weapon); PadWearAgain(worn, require);

        // Another holder in the same state of the game answers for itself: a container has the rows a person has not.
        var (large, port) = (things["ring"], new ViewerPadExchange(this, new ViewerPadPages(this).Frame, companions: false) { Seconds = () => 0, Letters = (text, size, heavy) => text.Length * size * .5 });
        var person = AreaConversationState.EntityId(_conversationHost!.Speakers.First(speaker => !SpeakerDead(speaker)).Row);
        AreaExchangeForecast? Given(string to) { panel.Render(InventoryView(to), ""); return port.Forecast(large, take: false); }
        try
        {
            session.AttachItemArtSizes((entity, kind) => entity == large ? (320u, (InventoryGridRules.CritterRows + 1) * 32u) : InventoryItemArtSize(session, entity, kind));
            var version = session.Version;
            var (here, there) = (Given(holder), Given(person));
            require(here is { Goes: true } && there is { Goes: false } && session.Version == version, $"{look}: each holder has its own answer: {here?.Verdict} / {there?.Verdict}");
        }
        finally { session.AttachItemArtSizes((entity, kind) => InventoryItemArtSize(session, entity, kind)); panel.Render(InventoryView(holder), ""); }
        await frames(2);

        // No room for one thing: Y takes the rest and names it.
        // What lay there from the start goes first, so only the two things ask for the last place.
        await press(JoyButton.Y);
        await Go("mine " + things["boots"]); await press(JoyButton.A);
        var filling = PadFillBag(things);
        panel.Render(InventoryView(holder), ""); await frames(2);
        // The place of the weapon is the only free one now: too small for the boots.
        await Go("mine " + weapon); await press(JoyButton.A);
        try
        {
            await Go("theirs " + things["boots"]);
            require(The(PadExchangePage.Answer).Text == "No free place in your bag is large enough" && The("theirs " + things["boots"]) is { Grey: true, Detail: "no room" } && layers.Top.Elements().All(element => element.Id != PadExchangePage.Room),
                $"{look}: the reason stands in words: {The(PadExchangePage.Answer).Text}");
            await press(JoyButton.A);
            require(!InBag(things["boots"]), $"{look}: A takes nothing for which there is no room");
            await press(JoyButton.Y);
            require(InBag(weapon) && !InBag(things["boots"]) && layers.Notice!() is { } told && told.Contains("Left there: ", StringComparison.Ordinal), $"{look}: Y takes the rest and names what stays: '{layers.Notice!()}'");
            _messageLog.Post(AreaMessageEntry.Text(AreaMessageKind.Curse, "pad smoke"), MessageLogNow); await frames(2);
            require(layers.Notice!()?.Contains("Left there: ", StringComparison.Ordinal) == true, $"{look}: a message of the game does not take its place: '{layers.Notice!()}'");
        }
        finally { PadEmptyBag(filling); panel.Render(InventoryView(holder), ""); }
        await press(JoyButton.Y);
        require(InBag(things["boots"]) && session.QueryHolderItems(holder)!.Count == 0 && layers.Notice!() == "You took everything" && layers.Focus == "theirs nothing", $"{look}: Y takes all: '{layers.Notice!()}' {layers.Focus}");

        var (marks, focus) = (_pad.Canvas!.Marks, layers.Focus);
        require(!marks.Any(mark => mark.Text.EndsWith('…')), $"{look}: no text is cut: {string.Join(" / ", marks.Where(mark => mark.Text.EndsWith('…')).Select(mark => mark.Text))}");
        await mouse();
        require(!drawn() && panel.Visible, $"{look}: with the mouse the original's window stands there");
        await press(JoyButton.LeftStick);
        require(drawn() && layers.Focus == focus, $"{look}: with the pad the page is back");
        await press(JoyButton.B);
        require(PadWorldShown(), $"{look}: B leaves the search: {StackText()}");

        // A held on a paper takes it and reads it.
        for (long until = 0; (_readingData is null || _schematicData is null || AdoptReadingArt() is null) && SmokeWaiting(ref until);) { AdoptReadingData(); AdoptSchematicData(); await frames(1); }
        var paper = PadWritten(WrittenSubtype.Note, require);
        await PadOpenSearchAsync(require, frames);
        await Go("mine " + paper); await press(JoyButton.A);
        await Go("theirs " + paper); await PadHeldAsync(JoyButton.A, .5, frames);
        for (long until = 0; !ReadingOpen && SmokeWaiting(ref until);) await frames(1);
        require(ReadingOpen && InBag(paper) && !InventoryOpen, $"{look}: A held takes the paper and reads it: {StackText()} {_inventoryStatus}");
        await press(JoyButton.B);
        require(!ReadingOpen && PadWorldShown(), $"{look}: B closes the sheet: {StackText()}");
        session.DestroyItem(session.Version, paper, new ItemCondition(20, 0, 0, false));

        // The look into a container.
        session.GiveItemToContainer(session.Version, holder, weapon, AreaInventoryHost.DiagnosticInsertCheck, null, null);
        OpenContainerContents(SteamwovenLootTarget()!); await frames(2);
        require(ContentsWindow && layers.Top is PadExchangePage && layers.Prompts(Arcanum.Input.GlyphFamily.Xbox).Select(prompt => prompt.Id).SequenceEqual([PadLayer.Back]), $"{look}: See Contents only leads back: {StackText()}");
        var looked = PadSides(holder);
        foreach (var button in new[] { JoyButton.A, JoyButton.X, JoyButton.Y }) await press(button);
        require(PadSides(holder) == looked && layers.Top is PadExchangePage, $"{look}: and moves nothing");
        await press(JoyButton.B);
        require(PadWorldShown(), $"{look}: B leaves the contents: {StackText()}");
        require(AreaInventoryHost.Moved(_inventoryHost!.Loot(session, holder, weapon)), $"{look}: the weapon is the hero's again");
        foreach (var item in things.Values) if (session.QueryMadeItems().Any(made => made.Entity == item)) session.DestroyItem(session.Version, item, new ItemCondition(20, 0, 0, false));
        _padBagThings = null;
    }

    // Things of the game in every free place of the bag, large ones first; PadEmptyBag takes them away.
    private List<string> PadFillBag(Dictionary<string, string> things)
    {
        var (session, made) = (_areaSession!, new List<string>());
        foreach (var (name, most) in new[] { ("boots", 8), ("food", 6), ("weapon", 8), ("ring", SessionHeroGrid.Columns * SessionHeroGrid.Rows) })
        {
            var kind = session.QueryPrototypeItemKind(things[name])!.Value;
            for (var count = 0; count < most; count++)
            {
                if (session.CreateItemForHero(session.Version, kind, AreaInventoryHost.DiagnosticInsertCheck).Item is not { } item) break;
                if (session.QueryHeroGrid().Items.Any(placed => placed.Entity == item)) { made.Add(item); continue; }
                session.DestroyItem(session.Version, item, new ItemCondition(20, 0, 0, false));
                break;
            }
        }
        return made;
    }

    private void PadEmptyBag(IEnumerable<string> filling)
    {
        foreach (var item in filling) _areaSession!.DestroyItem(_areaSession.Version, item, new ItemCondition(20, 0, 0, false));
    }

    // Up to two speakers near the start whose belongings open, as companions of the hero, one who already follows among them; PadCompanionsLeave sends them away.
    private List<(AreaConversationHost Host, string Entity, int Index)> PadCompanions()
    {
        var joined = new List<(AreaConversationHost, string, int)>();
        if (_conversationHost is not { } host) return joined;
        for (var index = 0; index < host.Speakers.Count && joined.Count < 2; index++)
        {
            var entity = AreaConversationState.EntityId(host.Speakers[index].Row);
            var standing = _areaSession!.QueryCompanion(entity).Standing;
            if (standing == CompanionStanding.Waiting || SpeakerDead(host.Speakers[index]) || BarterModel(host, entity, index, substitute: false, "pad smoke").Barter is null) continue;
            if (standing == CompanionStanding.Following || _areaSession.ForceJoinParty(_areaSession.Version, entity).Disposition != GameSessionDisposition.Rejected) joined.Add((host, entity, index));
        }
        BindAreaCompanions();
        return joined;
    }

    private void PadCompanionsLeave(IEnumerable<(AreaConversationHost Host, string Entity, int Index)> joined)
    {
        foreach (var (_, entity, _) in joined) _areaSession!.LeaveParty(_areaSession.Version, entity, new PartyLeave(Force: true));
        BindAreaCompanions();
    }

    private async Task<List<(AreaConversationHost Host, string Entity, int Index)>> PadOpenBelongingsAsync(Action<bool, string> require, Func<int, Task> frames)
    {
        var joined = PadCompanions();
        require(joined.Count > 0, "a companion with belongings");
        QueueDialogBarter(joined[0].Host, (joined[0].Entity, joined[0].Index)); TakeDialogBarter(); await frames(2);
        require(BarterOpen && _barter!.Merchant.Follower && _pad.Layers.Top is PadExchangePage && _pad.Canvas is { Visible: true }, "the belongings have their page: " + StackText());
        return joined;
    }

    // A companion's belongings: a thing there and back, coins that ask both ways, and the names of the companions.
    private async Task PadBelongingsAsync(string look, Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press)
    {
        var (session, things, layers) = (_areaSession!, PadBagThings(require), _pad.Layers);
        var joined = await PadOpenBelongingsAsync(require, frames);
        var who = _barter!.Merchant.Entity;
        async Task Go(string id) { await PadSideAsync(id, frames); layers.SetFocus(id); await frames(2); require(layers.Focus == id, $"{look}: the focus is on {id}: {layers.Focus}"); }
        bool Has(string item) => session.QueryNpcHolder(who)!.Value.Holder.Items.Any(held => held.Entity == item);
        var ring = things["ring"];
        await Go("mine " + ring); await press(JoyButton.A);
        require(Has(ring) && layers.Notice!() is { } gave && gave.StartsWith("You gave ", StringComparison.Ordinal) && gave.EndsWith(" to " + _barter!.Merchant.Name, StringComparison.Ordinal), $"{look}: A gives the ring: '{layers.Notice!()}'");
        await Go("theirs " + ring); await press(JoyButton.A);
        require(!Has(ring) && layers.Notice!() is { } took && took.StartsWith("You took ", StringComparison.Ordinal), $"{look}: and takes it back: '{layers.Notice!()}'");
        if (session.QueryGold() < 25) session.GiveGoldToHero(session.Version, 25);
        await frames(2);
        var gold = session.QueryGold();
        await Go("mine " + SessionHeroGrid.GoldEntity); await press(JoyButton.A);
        require(layers.Top is PadAmountPage, $"{look}: the coins ask how many: {StackText()}");
        await press(JoyButton.DpadUp); await press(JoyButton.A);
        require(session.QueryGold() == gold - 10 && layers.Notice!() == "You gave 10 gold to " + _barter!.Merchant.Name, $"{look}: ten go over: {session.QueryGold()} of {gold} '{layers.Notice!()}'");
        await Go("theirs " + session.QueryNpcHolder(who)!.Value.Holder.Items.First(item => item.Facts.Kind.Type == SessionItemType.Gold).Entity); await press(JoyButton.A);
        require(layers.Top is PadAmountPage, $"{look}: a companion's coins ask too: {StackText()}");
        await press(JoyButton.B);
        require(layers.Top is PadExchangePage && session.QueryGold() == gold - 10, $"{look}: B takes none");
        // The window of trade is the same one here, and here it always asks.
        await Go("mine " + SessionHeroGrid.GoldEntity); await press(JoyButton.A);
        var (host, index) = (joined[0].Host, joined[0].Index);
        await PadForgetsAsync(look, require, frames, EndBarter, async () => { QueueDialogBarter(host, (who, index)); TakeDialogBarter(); await frames(2); });
        require(BarterOpen && _barter!.Merchant.Entity == who && layers.Top is PadExchangePage, $"{look}: the belongings are open again: {StackText()}");
        // The names stand there when there is more than one, and RB leads where the window's own button does.
        IReadOnlyList<PadExchangeCompanion> all = ((IViewerPadPagesHost)this).Companions;
        var opens = all.Count(one => one.Opens);
        require(all.Count >= joined.Count && opens > 0, $"{look}: the companions who joined have their names: {all.Count} of {joined.Count}, {opens} open");
        await press(JoyButton.RightShoulder); await frames(2);
        require(BarterOpen && layers.Top is PadExchangePage && (opens > 1) == (_barter!.Merchant.Entity != who), $"{look}: RB leads to the next of {opens} of {all.Count}: {_barter?.Merchant.Entity}");
        await press(JoyButton.B);
        require(PadWorldShown(), $"{look}: B leaves the belongings: {StackText()}");
        PadCompanionsLeave(joined);
        GD.Print($"pad belongings {look}: companions={all.Count} open={opens}");
    }

    // The search, the reason why not, the contents and the belongings for the image archive.
    private async Task PadExchangeCapturesAsync(Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<string, Task> save)
    {
        var (session, things, layers) = (_areaSession!, PadBagThings(require), _pad.Layers);
        async Task Go(string id) { await PadSideAsync(id, frames); layers.SetFocus(id); await frames(2); }
        var holder = await PadOpenSearchAsync(require, frames);
        foreach (var name in new[] { "ring", "boots", "weapon", "food" }) { await Go("mine " + things[name]); await press(JoyButton.A); }
        await Go("mine " + SessionHeroGrid.GoldEntity); await press(JoyButton.A); await press(JoyButton.DpadUp); await press(JoyButton.A);
        // frames: the pictures of the pack are decoded off the main thread
        await frames(120);
        await Go("theirs " + things["weapon"]); await save("search");
        await press(JoyButton.X); await save("search-menu"); await press(JoyButton.B);
        await PadTriggerAsync(JoyAxis.TriggerRight, frames); await save("search-bag");
        await press(JoyButton.B);
        OpenContainerContents(SteamwovenLootTarget()!); await frames(2); await save("contents"); await press(JoyButton.B);
        await PadOpenSearchAsync(require, frames);
        await press(JoyButton.Y);
        // A bag that is full but for the place of the ring.
        foreach (var name in new[] { "boots", "weapon", "food" }) { await Go("mine " + things[name]); await press(JoyButton.A); }
        var filling = PadFillBag(things);
        _inventoryPanel!.Render(InventoryView(holder), ""); await frames(2);
        await Go("mine " + things["ring"]); await press(JoyButton.A); await frames(120);
        await press(JoyButton.Y); await Go("theirs " + things["boots"]);
        require(layers.Top.Elements().Single(element => element.Id == PadExchangePage.Answer).Text == "No room in your bag", "a full bag has no room"); await save("search-no-room");
        PadEmptyBag(filling); _inventoryPanel!.Render(InventoryView(holder), ""); await frames(2);
        await press(JoyButton.Y); await press(JoyButton.B);
        var joined = await PadOpenBelongingsAsync(require, frames);
        await Go("mine " + things["ring"]); await press(JoyButton.A); await Go("theirs " + things["ring"]); await save("belongings");
        await press(JoyButton.A); await press(JoyButton.B);
        PadCompanionsLeave(joined);
        foreach (var item in things.Values) session.DestroyItem(session.Version, item, new ItemCondition(20, 0, 0, false));
        _padBagThings = null;
    }
}
