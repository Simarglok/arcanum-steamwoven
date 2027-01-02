using Arcanum.Data.Characters;
using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Arcanum.Scripting.Dialog;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Skills;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // A speaker of the map as a merchant with all his own words, who buys everything, pays without the cut of a price multiplier above 100 (it rounds a bullet's price down to 0, as the original's 0x461F80 does) and stakes as one who never played.
    private (AreaBarter Model, string Entity, int Index) PadMerchant(Action<bool, string> require)
    {
        var (host, session) = (_conversationHost!, _areaSession!);
        for (var index = 0; index < host.Speakers.Count; index++)
        {
            var (speaker, entity) = (host.Speakers[index], AreaConversationState.EntityId(host.Speakers[index].Row));
            if (SpeakerDead(speaker) || session.QueryCompanion(entity).Standing is CompanionStanding.Following or CompanionStanding.Waiting || BarterModel(host, entity, index, substitute: false, "pad smoke").Barter is not { } barter) continue;
            var merchant = barter.Merchant with { Multiplier = Math.Min(barter.Merchant.Multiplier, 100), BuyList = new InventorySourceBuyList(InventorySourceBuyStatus.Everything, []), BuyScript = false };
            return (new AreaBarter(session, _inventoryHost!, _barterData!.Value.Data!, merchant, () => 50, _ => true, (item, _) => _inventoryHost!.ItemName(session, item, _hoverNames?.Catalog), () => new(Skill.Gambling, 3, 3, 0, SkillTraining.None),
                category => host.PickLine(speaker, new(GamblingRules.LineRange(category).First, GamblingRules.LineRange(category).Last))) { Lines = barter.Lines }, entity, index);
        }
        require(false, "a merchant near the start");
        return default;
    }

    private AreaItemService PadService => ((IViewerPadPagesHost)this).Service!.Value.Model;

    private string PadMade(Action<bool, string> require, int prototype, (int, int)? ammo = null)
    {
        var (session, row) = (_areaSession!, _barterData!.Value.Data!.Prototype(prototype)!.Object);
        var made = session.CreateItemForHero(session.Version, new((SessionItemType)row.Type, prototype, row.Name, row.Description), AreaInventoryHost.DiagnosticInsertCheck, AreaEvents.ItemScriptHost, ammo).Item;
        require(made is not null, $"a thing of prototype {prototype} for the hero");
        return made!;
    }

    // Two of the same thing, one dealt by the pad and one by the mouse: the purses change alike.
    private async Task PadTradeAsync(string look, Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<Task> mouse, Func<bool> drawn)
    {
        var (session, layers) = (_areaSession!, _pad.Layers);
        var weapon = session.QueryMadeItems().Single(made => made.Entity == PadBagThings(require)["weapon"]).Kind.Prototype;
        var (one, two) = (PadMade(require, weapon), PadMade(require, weapon));
        var (model, who, index) = PadMerchant(require);
        PadElement The(string id) => layers.Top.Elements().Single(element => element.Id == id);
        async Task Go(string id) { layers.SetFocus(id); await frames(2); require(layers.Focus == id, $"{look}: the focus is on {id}: {layers.Focus}"); }
        bool Has(string item) => session.QueryNpcHolder(who)!.Value.Holder.Items.Any(held => held.Entity == item);
        (int Hero, int His) Purses() => (session.QueryGold(), session.QueryNpcGold(who) ?? 0);
        async Task<(int, int)> Paid(Func<Task> deal) { var before = Purses(); await deal(); return (Purses().Hero - before.Hero, Purses().His - before.His); }
        // The middle of a ware's first cell in the merchant's grid.
        Vector2 Ware(string item) => _barterPanel!.ArtView!.LootGrid.Single(placed => placed.Entity == item).Location is var at
            ? new(AreaBarterArtLayout.GridX + (at % 10 + .5f) * AreaBarterArtLayout.CellPixels, AreaBarterArtLayout.GridY + (at / 10 + .5f) * AreaBarterArtLayout.CellPixels) : default;
        async Task Coins(int hero, int his)
        {
            if (session.QueryGold() < hero) session.GiveGoldToHero(session.Version, hero - session.QueryGold());
            var has = session.QueryNpcGold(who) ?? 0;
            if (has < his) { session.GiveGoldToHero(session.Version, his - has); session.GiveGoldToNpc(session.Version, who, his - has, GoldPileKind(), AreaInventoryHost.DiagnosticInsertCheck, null); }
            else if (has > his) session.TakeGoldFromNpc(session.Version, who, has - his, session.QueryNpcHolder(who)!.Value.Holder.Items.First(item => item.Facts.Kind.Type == SessionItemType.Gold).Entity, null);
            await frames(2);
        }
        // The hero learns to gamble far enough for the price of the thing.
        var (gambling, scheme) = (0, session.QueryHero()!.Advancement.AutoLevelScheme);
        if (scheme != 0) session.SetAutoLevelScheme(session.Version, SessionSchemeTarget.Hero, 0); // it would spend the points
        for (var level = 0; level < 30 && GamblingRules.PriceLimit(gambling, SkillTraining.None) < 150; level++)
        {
            session.OpenHeroEditor();
            while (session.SpendHeroPoint(session.Version, AdvancementTrack.BasicSkill, (int)Skill.Gambling).Disposition == GameSessionDisposition.Changed) { }
            session.CloseHeroEditor();
            gambling = session.QueryHeroSkills()?[Skill.Gambling].Level ?? 0;
            session.AwardHeroExperience(session.Version, Math.Max(2000, (session.QueryHeroExperience()?.ToNextLevel ?? 0) * 4 / 3 + 1));
        }
        if (scheme != 0) session.SetAutoLevelScheme(session.Version, SessionSchemeTarget.Hero, scheme);
        require(gambling > 0, $"{look}: the hero learns to gamble");
        await Coins(20000, 5000);
        OpenBarterWindow(model); await frames(2);
        require(BarterOpen && layers.Top is PadTradePage && drawn(), $"{look}: the trade has its page: {StackText()} {_barterStatus}");
        var panel = _barterPanel!;

        // Prices ahead and his own words.
        await Go("mine " + one);
        var line = model.View().Hero.Single(own => own.Entity == one);
        require(line.Quote.Price > 0 && The(PadTradePage.Price).Text == $"You get {line.Quote.Price}" && The(PadTradePage.Said).Text == _barterText.Quote && _barterText.Quote.Length > 0, $"{look}: the price and his words: '{The(PadTradePage.Price).Text}' '{_barterText.Quote}'");
        var rests = panel.Rests; await frames(5);
        require(panel.Rests == rests, $"{look}: he is asked once for a rest: {rests} -> {panel.Rests}");

        // Sold and bought, by both hands.
        var byPad = await Paid(() => press(JoyButton.A));
        require(Has(one) && byPad == (line.Quote.Price, -line.Quote.Price) && layers.Notice!()?.StartsWith("You sold ", StringComparison.Ordinal) == true, $"{look}: A sells: {byPad} '{layers.Notice!()}'");
        var byMouse = await Paid(async () => { panel._area.RightReleaseAt(AreaInventoryGridArea.CellCentre(panel.ArtView!.Grid.Single(placed => placed.Entity == two).Slot)); await frames(3); });
        require(Has(two) && byMouse == byPad, $"{look}: the right button sells the same for the same: {byMouse} / {byPad}");
        await Go("theirs " + one);
        var ware = model.View().Wares.Single(his => his.Entity == one);
        require(The("theirs " + one).Detail == $"{ware.Quote.Price}" && The(PadTradePage.Price).Text.StartsWith($"Price {ware.Quote.Price}", StringComparison.Ordinal)
            && The(PadTradePage.Price).Text.Contains('%') == (TradeLineRules.Markup(ware.Quote.Price, ware.Worth, model.View().Training) is not null), $"{look}: the row has the price: '{The("theirs " + one).Detail}' '{The(PadTradePage.Price).Text}'");
        byPad = await Paid(() => press(JoyButton.A));
        require(!Has(one) && byPad == (-ware.Quote.Price, ware.Quote.Price), $"{look}: A buys: {byPad} '{layers.Notice!()}'");
        byMouse = await Paid(async () => { panel._area.RightReleaseAt(Ware(two)); await frames(3); });
        require(!Has(two) && byMouse == byPad, $"{look}: the right button buys the same for the same: {byMouse} / {byPad}");

        // He has less than the price: a question, whose harmless answer has the focus.
        await Coins(20000, 1);
        await Go("mine " + one); await press(JoyButton.A);
        require(layers.Top is PadQuestionPage && layers.Focus == PadQuestionPage.Second && !Has(one), $"{look}: a poor sale asks: {StackText()} {layers.Focus}");
        await press(JoyButton.A);
        require(layers.Top is PadTradePage && !Has(one), $"{look}: a second press by habit keeps it");
        await press(JoyButton.A); await press(JoyButton.DpadLeft);
        byPad = await Paid(() => press(JoyButton.A));
        require(Has(one) && byPad == (1, -1), $"{look}: sold for all he has: {byPad}");

        // The stake: his line, the chance only where the rules tell it, and one bet for one answer.
        await Coins(20000, 5000);
        await Go("theirs " + one); await press(JoyButton.X); layers.SetFocus("do stake"); await frames(2); await press(JoyButton.A);
        var gate = model.CheckGamble(one).Gate;
        require(gate.Allowed && layers.Top is PadQuestionPage, $"{look}: the bet is asked: {gate.Refusal} {StackText()} '{layers.Notice!()}'");
        require(The("text").Text.Contains("The chance to win", StringComparison.Ordinal) != session.Rules.Interface.ActionChancesHidden, $"{look}: the chance stands there as the rules say: {The("text").Text}");
        await press(JoyButton.DpadLeft);
        var price = model.View().Wares.Single(his => his.Entity == one).Quote.Price;
        byPad = await Paid(() => press(JoyButton.A));
        require(byPad == (Has(one) ? (-price, price) : (0, 0)) && layers.Notice!() is { Length: > 0 }, $"{look}: one bet, won or lost: {byPad} '{layers.Notice!()}'");
        // The same by the mouse, over the bet box.
        await Coins(20000, 5000);
        panel._area.RightReleaseAt(AreaInventoryGridArea.CellCentre(panel.ArtView!.Grid.Single(placed => placed.Entity == two).Slot)); await frames(3);
        price = model.View().Wares.Single(his => his.Entity == two).Quote.Price;
        var box = new Vector2(AreaBarterArtLayout.GambleBox.X + 4, AreaBarterArtLayout.GambleBox.Y + 4);
        var bet = _barterText.Bet;
        byMouse = await Paid(async () => { panel._area.PressAt(Ware(two)); panel._area.TrackGambleAt(box); panel._area.ReleaseAt(box); await frames(3); });
        require(!ReferenceEquals(bet, _barterText.Bet) && byMouse == (Has(two) ? (-price, price) : (0, 0)), $"{look}: the bet box deals alike: {byMouse} for {price}");

        // Ammunition asks how many and names the price.
        const int ammo = 7059;
        var stack = PadMade(require, ammo, (1, 25)); await frames(2);
        stack = session.QueryHeroGrid().Items.Select(placed => placed.Entity).First(item => session.QueryAmmo(item) is not null && InventoryItemKind(session, item)?.Prototype == ammo);
        var each = model.View().Hero.Single(own => own.Entity == stack).Quote.Price;
        require(session.QueryAmmo(stack)!.Value.Units > 1 && each > 0, $"{look}: a stack of ammunition with a price: {session.QueryAmmo(stack)} for {each}");
        await Go("mine " + stack); await press(JoyButton.A);
        var modes = _interfaceWindows.Stack;
        require(layers.Top is PadAmountPage && modes.Contains(InterfaceMode.Barter) && modes.Current == InterfaceMode.QuantityPicker, $"{look}: ammunition asks how many over the trade: {StackText()} {string.Join(",", modes.Modes)}");
        await press(JoyButton.DpadRight);
        require(The("of").Text.Contains($"{each} each: {each} coins", StringComparison.Ordinal), $"{look}: with the price: {The("of").Text}");
        byPad = await Paid(() => press(JoyButton.A));
        require(byPad == (each, -each) && layers.Top is PadTradePage, $"{look}: one is sold: {byPad}");

        // The device changes and the way out.
        var focus = layers.Focus;
        require(!_pad.Canvas!.Marks.Any(mark => mark.Text.EndsWith('…')), $"{look}: no text is cut: {string.Join(" / ", _pad.Canvas.Marks.Where(mark => mark.Text.EndsWith('…')).Select(mark => mark.Text))}");
        await mouse();
        require(!drawn() && panel.Visible, $"{look}: with the mouse the original's window stands there");
        await press(JoyButton.LeftStick);
        require(drawn() && layers.Focus == focus, $"{look}: with the pad the page is back");
        await press(JoyButton.B);
        require(PadWorldShown(), $"{look}: B leaves the trade into the world: {StackText()}");
        await PadServiceAsync(look, require, frames, press, who, index, weapon);
        foreach (var item in new[] { one, two }) if (session.QueryMadeItems().Any(made => made.Entity == item)) session.DestroyItem(session.Version, item, new ItemCondition(20, 0, 0, false));
    }

    // A thing for each service: a magickal one nobody has named yet, and a damaged one.
    private Dictionary<ItemServiceKind, string> PadServiceNeeds(Action<bool, string> require, int weapon)
    {
        var data = _barterData!.Value.Data!;
        var unknown = PadMade(require, Enumerable.Range(1, 20000).First(number => data.Prototype(number) is { Object.Type: (int)SessionItemType.Weapon, Item: { MagickTechComplexity: > 0 } facts } && (facts.Flags & 1) == 0));
        var (session, damaged) = (_areaSession!, PadMade(require, weapon));
        session.DamageItem(session.Version, damaged, _inventoryHost!.RepairBaseline(session, damaged, _areaKitDurability)!.Value, 20);
        return new() { [ItemServiceKind.Identify] = unknown, [ItemServiceKind.Repair] = damaged };
    }

    // What needs the service has its price, one press pays it; the rest cannot be paid.
    private async Task PadServiceAsync(string look, Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, string who, int index, int weapon)
    {
        var (session, layers, needs, byHand, plain) = (_areaSession!, _pad.Layers, PadServiceNeeds(require, weapon), PadServiceNeeds(require, weapon), PadMade(require, weapon));
        foreach (var (kind, needing) in needs)
        {
            OpenItemService(_conversationHost!, kind, who, index); await frames(2);
            require(ItemServiceOpen && layers.Top is PadServicePage && _pad.Canvas is { Visible: true }, $"{look}: {kind} has its page: {StackText()} {_serviceStatus}");
            var view = PadService.View();
            var rows = layers.Top.Elements().Where(element => element.Id.StartsWith("item ", StringComparison.Ordinal)).ToDictionary(element => element.Id[5..]);
            require(view.Items.All(line => rows[line.Entity].Detail == $"{line.Quote.Price}" == line.Quote.Quoted), $"{look}: {kind}: each row has the price: {string.Join(" ", rows.Values.Select(row => row.Detail))}");
            foreach (var line in new[] { view.Items.First(line => line.Entity == plain), view.Items.First(line => line.Entity == needing) })
            {
                require(line.Quote.Quoted == (line.Entity == needing), $"{look}: {kind}: only what needs it has a price: {line.Quote.Status} {line.Quote.Price}");
                layers.SetFocus("item " + line.Entity); await frames(2);
                require(PadService.View() is { Message.Length: > 0 } now && now.Selected == line.Entity, $"{look}: {kind}: the townsperson names the price");
                var gold = session.QueryGold();
                await press(JoyButton.A);
                require(session.QueryGold() == gold - (line.Quote.Quoted ? line.Quote.Price : 0), $"{look}: {kind}: A pays {line.Quote.Price} ({line.Quote.Status}): {gold} -> {session.QueryGold()} '{layers.Notice!()}'");
            }
            var done = PadService.View().Items.First(line => line.Entity == needing).Quote;
            // A townsperson who knows little of repair mends a part.
            require(kind == ItemServiceKind.Identify ? !done.Quoted : PadService.Last is { Condition: { Damage: < 20 } condition } && done.Quoted == condition.Damage > 0 && layers.Notice!()!.StartsWith(done.Quoted ? "Repaired in part: " : "Repaired: ", StringComparison.Ordinal), $"{look}: {kind}: it is done: {done.Status} '{layers.Notice!()}'");
            // The same thing by a click of the mouse costs the same.
            var (purse, same, area) = (session.QueryGold(), view.Items.First(line => line.Entity == byHand[kind]), _servicePanel!._area);
            var cell = AreaInventoryGridArea.CellCentre(_servicePanel.ArtView!.Grid.Single(placed => placed.Entity == same.Entity).Slot);
            area.PressAt(cell); area.ReleaseAt(cell); await frames(2);
            require(purse - session.QueryGold() == view.Items.First(line => line.Entity == needing).Quote.Price, $"{look}: {kind}: the click pays the same: {purse} -> {session.QueryGold()} for {same.Quote.Price}");
            await press(JoyButton.B);
            require(PadWorldShown(), $"{look}: B leaves the service: {StackText()}");
        }
        foreach (var made in needs.Values.Concat(byHand.Values).Append(plain)) session.DestroyItem(session.Version, made, new ItemCondition(20, 0, 0, false));
    }

    // The shop before a new game on the pad: a deal, the two questions, and the way back to the character.
    private async Task PadShopAsync(Action<bool, string> require, Func<Task<AreaShopSession>> open)
    {
        const int pad = SimulatedPadId;
        var (settings, focused, simulated, clock) = (_gameSettings, _worldFocused, _worldFocusSimulationForSelfTest, 9000.0);
        async Task Frames(int count) { for (var i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        async Task Press(JoyButton button)
        {
            foreach (var down in new[] { true, false }) { GetViewport().PushInput(new InputEventJoypadButton { ButtonIndex = button, Pressed = down, Device = pad }); clock += .3; await Frames(2); }
        }
        ResetControllersForSelfTest();
        try
        {
            (_controllerClockForSelfTest, _worldFocusSimulationForSelfTest, _worldFocused) = (() => clock, true, true);
            SelectSimulatedPadForSelfTest();
            _gameSettings = settings with { Control = ControlChoice.Gamepad, PadPreferences = PadPreferences.Default }; ConfigureControllers();
            var shop = await open();
            await Press(JoyButton.LeftStick);
            var layers = _pad.Layers;
            require(layers.Top is PadTradePage { Layer.Id: PadPages.Shop } && _pad.Canvas is { Visible: true }, "the opening shop is the trade screen: " + layers.Top.Layer.Id);
            var ware = _barter!.View() is var view ? view.Wares.Where(line => line.Quote.Price > 0 && line.Quote.Price <= view.HeroGold && !line.Stack).OrderBy(line => line.Quote.Price).First() : null!;
            layers.SetFocus("theirs " + ware.Entity); await Frames(2);
            require(_barterText.Quote.Length > 0 && layers.Top.Elements().Single(element => element.Id == "name").Text.Length > 0 && _pad.Canvas!.Picture(ware.Entity) is not null, "the ware has its name, its picture and his words");
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_SHOP_CAPTURE") is { Length: > 0 } capture)
            {
                await Frames(120); // frames: the pictures are decoded off the main thread
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var image = GetViewport().GetTexture().GetImage();
                require(image.SavePng(System.IO.Path.ChangeExtension(capture, null) + "-pad.png") == Error.Ok, "the pad's shop saved");
            }
            await Press(JoyButton.A);
            require(shop.Owner!.QueryGold() == view.HeroGold - ware.Quote.Price && _barter.View().Hero.Any(line => line.Entity == ware.Entity), $"A buys there: {layers.Notice!()}");
            await Press(JoyButton.Y);
            require(layers.Top is PadQuestionPage, "the start asks");
            await Press(JoyButton.B);
            await Press(JoyButton.B);
            require(layers.Top is PadQuestionPage && layers.Focus == PadQuestionPage.Second && BarterOpen, "the way back asks when something was bought");
            await Press(JoyButton.DpadLeft); await Press(JoyButton.A); await Frames(2);
            require(!BarterOpen && _mainMenu!.Window == AreaMenuWindow.CharacterEditor, $"and leads to the character: {_mainMenu!.Window}");
            GD.Print("native-smoke pad shop PASS");
        }
        finally
        {
            (_gameSettings, _worldFocused, _worldFocusSimulationForSelfTest) = (settings, focused, simulated);
            ReleaseSimulatedPadForSelfTest(); ResetControllersForSelfTest(); ConfigureControllers();
            await Frames(1);
        }
    }

    // The trade, his short purse, the stake and the two services for the image archive.
    private async Task PadTradeCapturesAsync(Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<string, Task> save)
    {
        var (session, layers, things) = (_areaSession!, _pad.Layers, PadBagThings(require));
        async Task Go(string id) { layers.SetFocus(id); await frames(2); }
        var weapon = session.QueryMadeItems().Single(made => made.Entity == things["weapon"]).Kind.Prototype;
        var (model, who, index) = PadMerchant(require);
        session.GiveGoldToHero(session.Version, 3000);
        OpenBarterWindow(model); await frames(2);
        foreach (var name in new[] { "weapon", "ring", "boots" }) { await Go("mine " + things[name]); await press(JoyButton.A); if (layers.Top is PadQuestionPage) { await press(JoyButton.DpadLeft); await press(JoyButton.A); } }
        await frames(120); // frames: the pictures of the pack are decoded off the main thread
        await Go("theirs " + things["weapon"]); await save("trade");
        await press(JoyButton.X); layers.SetFocus("do stake"); await frames(2); await save("trade-menu"); await press(JoyButton.A); await save("trade-stake"); await press(JoyButton.B);
        if (layers.Top is not PadTradePage) await press(JoyButton.B);
        var other = PadMade(require, weapon); await frames(2);
        session.TakeGoldFromNpc(session.Version, who, session.QueryNpcGold(who)!.Value - 1, session.QueryNpcHolder(who)!.Value.Holder.Items.First(item => item.Facts.Kind.Type == SessionItemType.Gold).Entity, null); await frames(2);
        await Go("mine " + other); await save("trade-sell"); await press(JoyButton.A); await save("trade-short"); await press(JoyButton.B);
        await Go("mine " + SessionHeroGrid.GoldEntity); await save("trade-refused");
        session.DestroyItem(session.Version, other, new ItemCondition(20, 0, 0, false));
        foreach (var name in new[] { "weapon", "ring", "boots" }) { await Go("theirs " + things[name]); await press(JoyButton.A); }
        await press(JoyButton.B);
        foreach (var (kind, needing) in PadServiceNeeds(require, weapon))
        {
            OpenItemService(_conversationHost!, kind, who, index); await frames(120); // frames: as above
            await Go("item " + needing);
            await save(kind == ItemServiceKind.Identify ? "identify" : "repair");
            await press(JoyButton.B);
        }
    }
}
