using Arcanum.Presentation;
using Arcanum.Scripting.Dialog;
using System.Reflection;
using Arcanum.Data.Area;
using Arcanum.Data.Characters;
using Arcanum.Data.Combat;
using Arcanum.Data.Messages;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.World;
using Godot;
using Arcanum.World.Tests;

namespace Arcanum.TerrainViewer;

public static partial class TerrainViewerSelfTest
{
    /// <summary>ARC-UI-050 over the strict synthetic AREA owner in the production app: with a synthetic hero and a merchant of a
    /// synthetic seed, the barter window opens modal with both sides' quotes, owns the keys, a sale and a buy move items and coins
    /// through the session (trade sound 8158), Escape closes, and a replaced session without a hero closes it.</summary>
    private static async Task AssertAreaBarterAsync(Node host)
    {
        using var source = new AreaOwnerFixture(motionBodies: true);
        var read = typeof(TerrainLoadCoordinator).Assembly.GetType("Arcanum.World.AreaLoadOperation")!
            .GetMethod("ReadArea", BindingFlags.NonPublic | BindingFlags.Static)!;
        var area = (AreaLoadResult)read.Invoke(null, [7L, source.Owner, CancellationToken.None, null])!;
        var steps = AreaOwnerFixture.Steps(area.Snapshot, source.Streams[new(AreaSourceRole.Module)].Bytes, 7);
        source.Owner.Dispose();
        var result = SyntheticActorFixture.Create(area: true).Result with { Generation = 7, Area = area, AreaStepSnapshot = steps };
        var arguments = TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", "synthetic-module",
            "--resource", "synthetic-terrain", "--actor-resource", "synthetic-actor", "--prototypes", "synthetic-prototypes",
            "--area-mobile", "synthetic-mobile", "--area-effects", "synthetic-effects", "--area-patch", "synthetic-patch", "--source-id", "synthetic"]);
        var viewport = new SubViewport { Size = new(800, 600), TransparentBg = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        var app = new ViewerToolsApp { SelfTestBootstrap = true };
        viewport.AddChild(app); host.AddChild(viewport);
        await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        app.SetProcess(false); app.SetProcessInput(false);
        string summary;
        try
        {
            app.PublishSyntheticForSelfTest(arguments, result);
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
            summary = await app.AreaBarterForSelfTestAsync();
        }
        finally
        {
            app.ClearSyntheticForSelfTest();
            viewport.Free();
        }
        GD.Print($"ARC-UI-050 self-test PASS synthetic barter ({summary}); original data covered by the native smoke");
    }
}

public partial class ViewerToolsApp
{
    internal async Task<string> AreaBarterForSelfTestAsync()
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("AREA barter: " + why); }
        if (!SelfTestBootstrap || _readyArea is null || _areaSession is null) throw new InvalidOperationException("AREA_BARTER_READY_REQUIRED");
        var simulatedFocus = _worldFocusSimulationForSelfTest;
        _worldFocusSimulationForSelfTest = true; _worldFocused = true;
        try
        {
            // A synthetic hero (1000 gold, one kit sword of worth 100) through the production replacement path, as a quick load does,
            // and a merchant (an axe of worth 400, a worn vest, 100 coins) whose set buys the sword's basic number.
            const int Sword = 4030, Axe = 4040;
            var session = _areaSession;
            var hero = new SessionHeroDefinition(16089, CharacterRace.HalfElf, CharacterGender.Male, [8, 8, 8, 8, 8, 8, 8, 8, 0, 0], 1, 5, 0,
                null, null, 1000, [new SessionHeroKitItem(new(SessionItemType.Weapon, Sword, 4100, 34100))]);
            var actor = session.QueryActor();
            var created = AreaTransitionCoordinator.CreateSession(session.QueryClockSnapshot().ProfileBinding, Guid.NewGuid(), Guid.NewGuid(),
                new(actor.Cell.X, actor.Cell.Y), actor.Map.RuntimeMap,
                new AreaHeroLoad(AreaHeroStatus.Ready, AreaStartingHero.Find("half-elf-male")!, hero, 2352, 0, null, "synthetic"));
            var owner = created.Owner ?? throw new InvalidOperationException("AREA barter: session " + created.Failure);
            ReplaceAreaSession(owner, AreaRuntimes(), actor.Map.RuntimeMap, _conversationHost?.Rebind(owner));
            SessionItemFacts Facts(SessionItemType type, int prototype, int location = 0, int? quantity = null) => new(new(type, prototype, 4200, 34200), 10, 0, location, quantity, []);
            var seed = new SessionMapInventorySeed([new("merchant", SessionHolderKind.Npc, false, false, [], ["axe", "vest", "coins"])],
                [new("axe", Facts(SessionItemType.Weapon, Axe), null), new("vest", Facts(SessionItemType.Weapon, Axe, location: 1006), null),
                 new("coins", Facts(SessionItemType.Gold, AreaBarterData.GoldPrototype, quantity: 100), null)]);
            Require(owner.AttachMapInventory(actor.Map, seed).Failure == GameSessionFailure.None, "the merchant's seed attached");
            static CombatFields Weapon(int prototype, int worth) =>
                new(CombatFieldOrigin.Prototype, new CombatObjectFields((int)SessionItemType.Weapon, prototype, 0, 0, 0, 0, 0, 40, 0, 0, 4, [0, 0, 0, 0, 0], 0),
                    new CombatItemFields(0, 10, worth, 0, 0, 0, 0, [], 0, 0, 0, 0), null, null, null, null, null, null);
            static MesFile Mes(string text) => MesFile.Parse(System.Text.Encoding.ASCII.GetBytes(text)).File!;
            var data = AreaBarterData.Create(Mes("{1}{Smith: 1,1}{2}{End: 1,1}"), Mes("{1}{4010 4020}"),
                new Dictionary<int, CombatFields> { [Sword] = Weapon(Sword, 100), [Axe] = Weapon(Axe, 400) });
            var merchant = new AreaBarterMerchant("merchant", "Smith", 100, false, false, data.BuyList(1), false);
            var changes = new List<int>();
            AreaBarter Model(GameSessionOwner on) => new(on, _inventoryHost ?? new AreaInventoryHost([]), data, merchant, () => 50,
                delta => { changes.Add(delta); return true; }, (entity, _) => entity);
            _barterSounds.Clear();

            OpenBarterWindow(Model(owner));
            var view = _barterPanel!.View!;
            Require(BarterOpen && WorldModal && WindowPanelsMatchStack && !_worldGate.IsOpen, "the window is modal");
            RequireViewRests("the barter window");
            Require(view is { HeroGold: 1000, MerchantGold: 100, Haggle: 10, Training: SkillTraining.None } && view.Hero.Single().Quote.Price == 55
                && view.Wares.Single() is { Entity: "axe", Quote.Price: 760 }, "quotes: sell 55, buy 760");
            Require(GetSelfTestSnapshot().Hud.Contains(" | barter open", StringComparison.Ordinal), "HUD open status");
            // ARC-DEV-111: the sheet key is a global key (it replaces the open window); the logbook test covers the move.

            _barterPanel.SellButtonsForSelfTest()[0].EmitSignal(BaseButton.SignalName.Pressed);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(owner.QueryGold() == 1055 && owner.QueryNpcGold("merchant") == 45 && _barterSounds.Last() == BarterTradeSound
                && _barterPanel.MessageForSelfTest() == "sold kit:1 for 55", "the sale moved the sword and 55 coins: " + _barterPanel.MessageForSelfTest());
            Require(_barterPanel.View!.Hero.Count == 0 && _barterPanel.View.Wares.Count == 2, "the sword is now a ware");
            _barterPanel.BuyButtonsForSelfTest().Single(button => button.Text.StartsWith("Buy: axe", StringComparison.Ordinal)).EmitSignal(BaseButton.SignalName.Pressed);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(owner.QueryGold() == 295 && owner.QueryNpcGold("merchant") == 805 && changes.Count == 0, "the buy moved the axe and 760 coins");
            var sounds = _barterSounds.Count;
            Require(_barterPanel.View!.Hero.Single(line => line.Entity == "axe").Quote.Price > 0, "the axe sells back");
            Require(_barterPanel.BuyButtonsForSelfTest().Single().Text.Contains("kit:1", StringComparison.Ordinal), "the sword can be bought back");
            Require(_barterSounds.Count == sounds, "no sound without a move");
            var art = await AreaBarterArtForSelfTestAsync(owner, Model);
            // The original look's part closed the window through the round view; the diagnostic window opens again for the keys.
            OpenBarterWindow(Model(owner));

            // ARC-DEV-111: the window has no Escape of its own: the menu Escape opens (kind 3, the barter's dialog is still active in the
            // original) closes the barter (the inventory family); Escape again continues play.
            InventoryKey(Key.Escape);
            Require(!BarterOpen && MainMenuOpen && _mainMenu!.Window == AreaMenuWindow.InPlayLimited && WindowPanelsMatchStack, "Escape opened the limited menu, which closed the barter");
            InventoryKey(Key.Escape);
            Require(!BarterOpen && !MainMenuOpen && !WorldModal, "Escape continued play");
            // ARC-UI-2066 (OP9): the release of O opens the options window over the barter, which closes under it as under Escape (the inventory family).
            OpenBarterWindow(Model(owner));
            InventoryKey(Key.O);
            Require(!BarterOpen && MainMenuOpen && _mainMenu!.Window == AreaMenuWindow.Options && !WorldMenuPause && WindowPanelsMatchStack, "O opened the options window, which closed the barter");
            InventoryKey(Key.O);
            Require(!BarterOpen && !MainMenuOpen && !WorldModal, "O closed the options window");
            // ARC-SCRIPT-3631 (ledger IV60, IV62): a script's teleport of another NPC to another map leaves the window; the merchant's own closes it.
            CloseWindowsOfDeparted(["someone-else"]);
            OpenBarterWindow(Model(owner));
            Require(BarterOpen, "the departure of another NPC leaves the barter window open");
            CloseWindowsOfDeparted(["someone-else", "merchant"]);
            Require(!BarterOpen && WindowPanelsMatchStack, "the departure of the merchant closes the barter window");
            OpenBarterWindow(Model(owner));
            var replacement = AreaTransitionCoordinator.CreateSession(owner.QueryClockSnapshot().ProfileBinding, Guid.NewGuid(), Guid.NewGuid(),
                new(actor.Cell.X, actor.Cell.Y), actor.Map.RuntimeMap).Owner!;
            ReplaceAreaSession(replacement, AreaRuntimes(), actor.Map.RuntimeMap, _conversationHost?.Rebind(replacement));
            SyncAreaBarter();
            Require(!BarterOpen, "a replaced session closes the window");
            Require(!AreaBarter.HeroCanTrade(replacement), "a session without a hero cannot trade");
            // ARC-UI-1740: a gambler hero in a session of its own (the merchant's seed attached again), the bet through real pointer calls.
            var profileBinding = replacement.QueryClockSnapshot().ProfileBinding;
            GameSessionOwner GamblerSession(int storedGambling)
            {
            int[] basic = new int[12];
            basic[(int)Arcanum.Simulation.Skills.Skill.Gambling] = storedGambling;
            var gambler = new SessionHeroDefinition(16089, CharacterRace.HalfElf, CharacterGender.Male, [20, 20, 20, 20, 20, 20, 20, 20, 0, 0], 1, 5, 0,
                null, null, 1000, [new SessionHeroKitItem(new(SessionItemType.Weapon, Sword, 4100, 34100))],
                Advancement: SessionHeroAdvancement.None with { BasicSkills = [.. basic] });
            var session = AreaTransitionCoordinator.CreateSession(profileBinding, Guid.NewGuid(), Guid.NewGuid(),
                new(actor.Cell.X, actor.Cell.Y), actor.Map.RuntimeMap,
                new AreaHeroLoad(AreaHeroStatus.Ready, AreaStartingHero.Find("half-elf-male")!, gambler, 2352, 0, null, "synthetic")).Owner
                ?? throw new InvalidOperationException("AREA barter: gambler session");
            return session;
            }
            var second = GamblerSession(5);
            ReplaceAreaSession(second, AreaRuntimes(), actor.Map.RuntimeMap, _conversationHost?.Rebind(second));
            Require(second.AttachMapInventory(actor.Map, seed).Failure == GameSessionFailure.None, "the merchant's seed attached to the gambler's session");
            var gamble = await AreaBarterGambleForSelfTestAsync(second, on => new AreaBarter(on, _inventoryHost ?? new AreaInventoryHost([]), data, merchant, () => 50,
                delta => { changes.Add(delta); return true; }, (entity, _) => entity,
                merchantGambling: () => new(Arcanum.Simulation.Skills.Skill.Gambling, 3, 3, 0, SkillTraining.None),
                npcLine: category => category is 4 or 8 or 1 ? $"line{category} %d" : $"line{category}"));
            // ARC-UI-2211: the same merchant against a hero with Expert Gambling, who may stake the worn vest (the refused path above has none).
            var expert = GamblerSession(Arcanum.Simulation.Skills.SkillRules.MinimumLevel(SkillTraining.Expert) | ((int)SkillTraining.Expert << 6));
            ReplaceAreaSession(expert, AreaRuntimes(), actor.Map.RuntimeMap, _conversationHost?.Rebind(expert));
            Require(expert.AttachMapInventory(actor.Map, seed).Failure == GameSessionFailure.None, "the merchant's seed attached to the Expert gambler's session");
            var wornBet = await AreaBarterWornGambleForSelfTestAsync(expert, on => new AreaBarter(on, _inventoryHost ?? new AreaInventoryHost([]), data, merchant, () => 50,
                delta => { changes.Add(delta); return true; }, (entity, _) => entity,
                merchantGambling: () => new(Arcanum.Simulation.Skills.Skill.Gambling, 3, 3, 0, SkillTraining.None),
                npcLine: category => category is 4 or 8 or 1 ? $"line{category} %d" : $"line{category}"));
            // ARC-UI-2163: the hero's item sold onto a slot of the merchant's doll, with wear facts for the hero's kit, a wearer for the merchant and a worn torch whose row the host reads (a merchant with the unreadable vest cannot be tested).
            var dataTorch = AreaBarterData.Create(Mes("{1}{Smith: 1,1}{2}{End: 1,1}"), Mes("{1}{4010 4020 15179}"),
                new Dictionary<int, CombatFields> { [Sword] = Weapon(Sword, 100), [Axe] = Weapon(Axe, 400), [15199] = Weapon(15199, 60) });
            var merchantTorch = new AreaBarterMerchant("merchant", "Smith", 100, false, false, dataTorch.BuyList(1), false);
            AreaBarter ModelTorch(GameSessionOwner on) => new(on, _inventoryHost ?? new AreaInventoryHost([]), dataTorch, merchantTorch, () => 50,
                delta => { changes.Add(delta); return true; }, (entity, _) => entity);
            var slotSale = await AreaBarterSlotSaleForSelfTestAsync(expert, actor, Sword, ModelTorch, seed.Items.Single(item => item.Entity == "axe"), seed.Items.Single(item => item.Entity == "coins"));
            return "sell 55, buy 760, keys, close, " + art + ", replaced session, " + gamble + ", " + wornBet + ", " + slotSale;
        }
        finally
        {
            if (BarterOpen) EndBarter();
            _worldFocusSimulationForSelfTest = simulatedFocus;
        }
    }

    /// <summary>ARC-UI-064 over a synthetic art set (blank arts of the original sizes): the window opens in the original look (mode 1, background
    /// 235, the merchant's name), a resting pointer puts a ware's quote on the quote line, the hero's item dragged onto the merchant's grid is
    /// sold and the merchant's dragged onto the hero's grid bought (coins and the trade sound as the buttons'), a right release on the hero's
    /// item sells it (IW36), a ware released back on its grid changes nothing, the switch shows the diagnostic window and back, and a release on the round view closes the window.</summary>
    // Blank arts of the original sizes: the original look of the barter window without the player's game.
    private static AreaInventoryArtLook SyntheticBarterLook()
    {
        static Texture2D Blank(int width, int height) => ImageTexture.CreateFromImage(Image.CreateEmpty(width, height, false, Image.Format.Rgba8));
        var art = AreaInventoryArtContent.Numbers.ToDictionary(number => number, number => number switch
        {
            AreaBarterArtLayout.BarterArt or AreaBarterArtLayout.FollowerArt or AreaInventoryArtLayout.DollArt or AreaLootArtLayout.LootArt => Blank(358, 400),
            AreaInventoryArtLayout.PackArt => Blank(442, 400),
            // ARC-UI-1917: the merchant's doll view (358 × 243) and its two toggle buttons (small, so the two do not overlap).
            AreaBarterArtLayout.DollViewArt => Blank(358, 243),
            AreaLootArtLayout.DollViewArt => Blank(358, 266),
            AreaLootArtLayout.DollButtonArt or AreaLootArtLayout.BagButtonArt => Blank(30, 20),
            _ => Blank(80, 43),
        });
        // ARC-UI-3370: the buttons' frames as the original counts them (two for the arrange, doll and bag buttons, three for the others).
        var buttons = Arcanum.World.AreaArtButtonFrames.ButtonArts.ToDictionary(number => number, number => (IReadOnlyList<Texture2D>)Enumerable
            .Range(0, number is AreaInventoryArtLayout.ArrangeArt or AreaLootArtLayout.DollButtonArt or AreaLootArtLayout.BagButtonArt ? 2 : 3)
            .Select(frame => frame == 0 ? art[number] : Blank(art[number].GetWidth(), art[number].GetHeight())).ToArray());
        return new(art, _ => null, AreaInventoryTexts.Project("self-test")) { LootReady = true, BarterReady = true, ButtonFrames = buttons };
    }

    /// <summary>
    /// ARC-UI-1740 over the synthetic art set: a gambler hero (intelligence 20, 5 Gambling points) against a merchant of level 0 that gambles. A ware carried
    /// over the bet box asks the gate once (art 344, the confirm line with the price), moving out sets 345, and a ware released on the box is bet: the item
    /// moves to the hero's grid on a win (for nothing) and stays with the merchant on a loss (the price is paid) (the capped effectiveness is 95, so either can come), with the trade sound and the
    /// won or lost line; the hero's own item carried over the box shows the refused art and goes back.
    /// </summary>
    private async Task<string> AreaBarterGambleForSelfTestAsync(GameSessionOwner owner, Func<GameSessionOwner, AreaBarter> model)
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-UI-1740 barter gamble: " + why); }
        static Vector2 Ware(int location) => new(AreaBarterArtLayout.GridX + (location % 10 + .5f) * AreaBarterArtLayout.CellPixels,
            AreaBarterArtLayout.GridY + (location / 10 + .5f) * AreaBarterArtLayout.CellPixels);
        var box = new Vector2(AreaBarterArtLayout.GambleBox.X + 4, AreaBarterArtLayout.GambleBox.Y + 4);
        var host = _inventoryHost;
        _inventoryHost ??= new AreaInventoryHost([]);
        _inventoryArtLookForSelfTest = SyntheticBarterLook();
        try
        {
            OpenBarterWindow(model(owner));
            var panel = _barterPanel!;
            var area = panel._area;
            Require(panel.ArtMode && area.BarterLook && owner.QueryGamblingRoll() is >= 1 and <= 100, "the original look opened and the open threw the first roll");
            _itemSounds.Clear();
            var ware = panel.ArtView!.LootGrid.Single(item => item.Entity == "axe");
            var price = panel.View!.Wares.Single(line => line.Entity == "axe").Quote.Price;
            Require(price > 0 && price <= owner.QueryGold(), $"the axe is affordable ({price} of {owner.QueryGold()})");
            Require(area.GambleArtNow == AreaBarterArtLayout.GambleArt, "the box rests on 345");

            // ARC-UI-2139 (0x579840, BW3): the merchant's worn vest lifted from its doll is still the merchant's item and worn: over the box the gate asks the worn tier (Expert gambling; the hero
            // has none, category 5) after the price tests (the quote is 0 below Master haggle), so the box shows 346, and a release there puts the vest back on its slot with no bet.
            var (dollButton, bagButton) = (new Vector2(AreaBarterArtLayout.DollButton.X + 5, AreaBarterArtLayout.DollButton.Y + 5), new Vector2(AreaBarterArtLayout.BagButton.X + 5, AreaBarterArtLayout.BagButton.Y + 5));
            area.PressAt(dollButton); area.ReleaseAt(dollButton);
            Require(area.BodyDoll, "the doll view is shown");
            area.PressAt(SlotCentre(Arcanum.Simulation.Equipment.EquipmentSlot.Armor));
            Require(area.Held is { Entity: "vest", Partner: true }, "a press on the merchant's armour slot lifts the worn vest");
            var (wornRoll, wornRevision, wornGold) = (owner.QueryGamblingRoll(), owner.Version.Revision, owner.QueryGold());
            area.TrackGambleAt(box);
            Require(area.GambleArtNow == AreaBarterArtLayout.GambleRefusedArt && area.BarterFrame!.Quote == "line5", "the worn vest asks the worn tier (346, category 5): " + area.BarterFrame!.Quote);
            area.ReleaseAt(box);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(area.Held is null && owner.QueryGamblingRoll() == wornRoll && owner.Version.Revision == wornRevision && owner.QueryGold() == wornGold && panel.ArtView!.BodyDoll.Any(slot => slot.Entity == "vest"),
                "released on the box the vest stayed worn, no bet");
            area.PressAt(bagButton); area.ReleaseAt(bagButton);
            Require(!area.BodyDoll, "the bag button shows the grid again");

            RequireItemSounds("a ware the bet box refuses", "lift vest", "drop vest");
            // The hero's own item over the box: the gate refuses it (art 346) and a release only puts it back.
            area.PressAt(AreaInventoryGridArea.CellCentre(panel.ArtView!.Grid.Single(item => item.Entity == "kit:1").Slot));
            area.TrackGambleAt(box);
            Require(area.GambleArtNow == AreaBarterArtLayout.GambleRefusedArt && area.BarterFrame!.Quote == "line2", "the hero's own item is refused: " + area.BarterFrame!.Quote);
            var roll = owner.QueryGamblingRoll();
            area.ReleaseAt(box);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(area.Held is null && owner.QueryGamblingRoll() == roll && panel.ArtView!.Grid.Any(item => item.Entity == "kit:1"), "released on the box it went back, no bet");
            RequireItemSounds("the hero's item on the bet box", "lift kit:1", "drop kit:1");

            // The merchant's ware: 344 on entering with the confirm line, 345 on leaving.
            area.PressAt(Ware(ware.Location));
            area.TrackGambleAt(box);
            Require(area.GambleArtNow == AreaBarterArtLayout.GambleOnArt && area.BarterFrame!.Quote == $"line8 {price}", $"entering shows 344 and the confirm line: {area.GambleArtNow} '{area.BarterFrame!.Quote}'");
            area.TrackGambleAt(Ware(69));
            Require(area.GambleArtNow == AreaBarterArtLayout.GambleArt, "moving out sets 345");
            area.TrackGambleAt(box);
            var (gold, sounds) = (owner.QueryGold(), _barterSounds.Count);
            area.ReleaseAt(box);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var won = owner.QueryGold() == gold;
            // ARC-UI-2215: a win moves the axe to the hero's grid; a loss pays and leaves it with the merchant (0x578EA0 skips the move block under flag 0x10).
            Require(area.Held is null && won == panel.ArtView!.Grid.Any(item => item.Entity == "axe") && won != panel.ArtView.LootGrid.Any(item => item.Entity == "axe"),
                won ? "the won bet moved the axe to the hero's grid" : "the lost bet left the axe in the merchant's grid");
            Require(won || owner.QueryGold() == gold - price, $"a win costs nothing and a loss {price}: {gold} to {owner.QueryGold()}");
            Require(_barterSounds.Count == sounds + 1 && owner.QueryGamblingRoll() is >= 1 and <= 100, "the trade sound was asked and the next roll is thrown");
            RequireItemSounds(won ? "a bet won: the put back, then the item's move" : "a bet lost: the put back alone", won ? ["lift axe", "drop axe", "drop axe"] : ["lift axe", "drop axe"]);
            Require(area.BarterFrame!.Quote == (won ? "line0" : $"line1 {price}"), "the won or lost line is on the quote line: " + area.BarterFrame.Quote);
            return $"{(won ? "won" : "lost")} the axe (344 and 346 arts, confirm line, one trade sound)";
        }
        finally
        {
            if (BarterOpen) EndBarter();
            _inventoryArtLookForSelfTest = null;
            _inventoryHost = host;
        }
    }

    /// <summary>
    /// A trade whose item script printed a line, shown by the production path: the line is a stored entry of the message window, the quote line keeps <paramref name="quote"/>.
    /// The outcome is made here, because no ware of the shown map prints at a trade.
    /// </summary>
    private void RequireBarterScriptLine(string quote)
    {
        var moved = new InventoryMutationResult(GameSessionDisposition.Changed, GameSessionFailure.None, null, null, _barterSession!.Version) { Messages = [new SessionScriptMessage(1, 1, (int)AreaMessageKind.Message, "The ring hums.")] };
        ShowTrade(new AreaBarterTrade(moved, 1, 5, 0, "bought ring for 5 — The ring hums."));
        if (_messageLog.Shown is not { Kind: AreaMessageKind.Message, Title: "The ring hums." } || _barterPanel!._area.BarterFrame!.Quote != quote)
            throw new InvalidOperationException($"ARC-SCRIPT-6258 barter: a script's line goes to the message window and the quote stays: '{_messageLog.Shown?.Title}' '{_barterPanel!._area.BarterFrame!.Quote}'");
    }

    private static Vector2 SlotCentre(Arcanum.Simulation.Equipment.EquipmentSlot slot)
    {
        var rect = AreaBarterArtLayout.BodySlotRects[slot];
        return new(rect.X + rect.Width / 2f, rect.Y + rect.Height / 2f);
    }

    /// <summary>
    /// ARC-UI-2211 (ARC-UI-2139, 0x579840 worn tier): a hero with Expert Gambling presses the merchant's worn vest on the doll (the point from the layout's slot rectangle) and releases it on the bet box:
    /// the box shows 344, the vest is staked and, on a win, leaves the slot for the hero's pack with no coin moving (the price is 0 below Master haggle); a loss pays that price (0) and leaves the vest worn, so the bet
    /// is repeated until a win (each bet throws the next roll). The trade sound is asked once per bet.
    /// </summary>
    private async Task<string> AreaBarterWornGambleForSelfTestAsync(GameSessionOwner owner, Func<GameSessionOwner, AreaBarter> model)
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-UI-2211 barter worn bet: " + why); }
        var box = new Vector2(AreaBarterArtLayout.GambleBox.X + 4, AreaBarterArtLayout.GambleBox.Y + 4);
        var host = _inventoryHost;
        _inventoryHost ??= new AreaInventoryHost([]);
        _inventoryArtLookForSelfTest = SyntheticBarterLook();
        try
        {
            OpenBarterWindow(model(owner));
            var panel = _barterPanel!;
            var area = panel._area;
            Require(panel.ArtMode && area.BarterLook, "the original look opened");
            var dollButton = new Vector2(AreaBarterArtLayout.DollButton.X + 5, AreaBarterArtLayout.DollButton.Y + 5);
            area.PressAt(dollButton); area.ReleaseAt(dollButton);
            Require(area.BodyDoll, "the doll view is shown");
            var vestPoint = SlotCentre(Arcanum.Simulation.Equipment.EquipmentSlot.Armor);
            var gold = owner.QueryGold();
            var bets = 0;
            // frames: each bet is a counted attempt (a lost bet leaves the vest worn), not a wait on real time
            for (; bets < 30 && panel.ArtView!.BodyDoll.Any(slot => slot.Entity == "vest"); bets++)
            {
                var sounds = _barterSounds.Count;
                area.PressAt(vestPoint);
                Require(area.Held is { Entity: "vest", Partner: true }, "a press on the merchant's armour slot lifts the worn vest");
                area.TrackGambleAt(box);
                Require(area.GambleArtNow == AreaBarterArtLayout.GambleOnArt, $"Expert Gambling may stake the worn vest (344): {area.GambleArtNow} '{area.BarterFrame!.Quote}'");
                area.ReleaseAt(box);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                Require(area.Held is null && _barterSounds.Count == sounds + 1 && owner.QueryGold() == gold, "the bet asked the trade sound and moved no coin");
            }
            Require(!panel.ArtView!.BodyDoll.Any(slot => slot.Entity == "vest") && panel.ArtView.Grid.Any(item => item.Entity == "vest"),
                $"the won vest left the merchant's slot for the hero's pack (after {bets} bets)");
            return $"worn vest bet won after {bets}";
        }
        finally
        {
            if (BarterOpen) EndBarter();
            _inventoryArtLookForSelfTest = null;
            _inventoryHost = host;
        }
    }

    // ARC-UI-2163: a generic item (type 14) that uses the torch/shield location (generic flag 0x1) with every slot the combat-field reader needs (the unit tests' torch row, which this project does not compile).
    private static readonly SessionItemKind TorchKind = new(SessionItemType.Generic, 15199, 6000, 6001);
    private static AreaObjectKey TorchKey(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100);
    private static AreaObjectRecord TorchRow(int index)
    {
        static AreaFieldValue Field(int slot, long value) => new(slot, AreaPresence.Value, AreaValueOrigin.Instance, value, [], null);
        return new(TorchKey(index), 0, 14, 15199, "p", "p", "r", "s", AreaScope.Core, null, 10, 20, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [],
        [
            Field(0, 0x60000000), Field(18, 0), Field(19, 0), Field(21, 1), Field(22, 2), Field(25, 0), Field(26, 10), Field(27, 0), Field(28, 0), Field(29, 4),
            new AreaFieldValue(30, AreaPresence.Array, AreaValueOrigin.Instance, null, [], null),
            new AreaFieldValue(31, AreaPresence.Empty, AreaValueOrigin.Instance, null, [], null),
            Field(36, 0x1), Field(38, 1), Field(39, 0), Field(40, 1), Field(41, 0), Field(42, 0x60000000), Field(43, 0), Field(44, 0x60000000), Field(45, 0),
            Field(46, 0), Field(49, 10000), Field(50, 10000), Field(51, 10000), Field(52, 10000), Field(53, 10000), Field(54, 0), Field(55, 0),
            Field(59, 0x1), Field(60, 0), Field(61, 0),
        ], true, true, true);
    }

    /// <summary>
    /// ARC-UI-2163 (IW35, BW5; the sale of ARC-UI-2138 through real pointer calls over the synthetic art set): a hero with a kit sword and a kit torch that carry wear facts, and a merchant the host gives a wearer and whose one worn item,
    /// a torch on its shield slot, the host reads (a row; the merchant's other worn items would have no facts, and the wear test needs them all). In the doll view the torch released on the filled shield slot goes back and changes nothing
    /// (the occupied slot is never swapped); the sword released on the merchant's helmet slot (not its slot) goes back and changes nothing; released on the empty weapon slot it is paid for (the quote, capped at the merchant's coins),
    /// put on the merchant (its worn record) and drawn on its doll, with the trade sound.
    /// </summary>
    private async Task<string> AreaBarterSlotSaleForSelfTestAsync(GameSessionOwner previous, ActorPlacement actor, int swordPrototype, Func<GameSessionOwner, AreaBarter> model, SessionSeedItem axe, SessionSeedItem coins)
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-UI-2163 barter slot sale: " + why); }
        static Vector2 Centre(Arcanum.Simulation.Equipment.EquipmentSlot slot) { var r = AreaBarterArtLayout.BodySlotRects[slot]; return new(r.X + r.Width / 2f, r.Y + r.Height / 2f); }
        var (weaponSlot, shieldSlot) = (Arcanum.Simulation.Equipment.EquipmentSlot.Weapon, Arcanum.Simulation.Equipment.EquipmentSlot.Shield);
        var torchEntity = "oid:" + TorchKey(1).ObjectIdSha256;
        var swordItem = new SessionHeroKitItem(new(SessionItemType.Weapon, swordPrototype, 4100, 34100));
        var torchItem = new SessionHeroKitItem(new(SessionItemType.Generic, 15199, 4100, 34100));
        var hero = new SessionHeroDefinition(16089, CharacterRace.HalfElf, CharacterGender.Male, [8, 8, 8, 8, 8, 8, 8, 8, 0, 0], 1, 5, 0, null, null, 1000, [swordItem, torchItem]);
        var created = AreaTransitionCoordinator.CreateSession(previous.QueryClockSnapshot().ProfileBinding, Guid.NewGuid(), Guid.NewGuid(), new(actor.Cell.X, actor.Cell.Y), actor.Map.RuntimeMap,
            new AreaHeroLoad(AreaHeroStatus.Ready, AreaStartingHero.Find("half-elf-male")!, hero, 2352, 0, null, "synthetic"));
        var owner = created.Owner ?? throw new InvalidOperationException("ARC-UI-2163 barter slot sale: session " + created.Failure);
        ReplaceAreaSession(owner, AreaRuntimes(), actor.Map.RuntimeMap, _conversationHost?.Rebind(owner));
        var seed = new SessionMapInventorySeed([new("merchant", SessionHolderKind.Npc, false, false, [], ["axe", "coins", torchEntity])],
            [axe, coins, new(torchEntity, new(TorchKind, 10, 0, (int)shieldSlot, null, []), null)]);
        Require(owner.AttachMapInventory(actor.Map, seed).Failure == GameSessionFailure.None, "the merchant's seed attached");
        var sword = new SessionWearableItem(swordItem.Kind, [], false, new Arcanum.Simulation.Equipment.EquipmentItem
        {
            Kind = Arcanum.Simulation.Equipment.EquipmentItemKind.Weapon, HitPoints = 20, MaxHitPoints = 20,
            Weapon = new Arcanum.Simulation.Equipment.EquipmentWeapon { Skill = CombatSkill.Melee, SpeedFactor = 15 },
        });
        var torch = SessionEquipmentFacts.Wearable(torchItem.Kind, CombatFieldReader.Read(TorchRow(2)).Fields!) ?? throw new InvalidOperationException("ARC-UI-2163 barter slot sale: the torch's wear facts");
        var (host, kitWear) = (_inventoryHost, _areaKitWear);
        _inventoryHost = new AreaInventoryHost([new AreaInventoryMap(actor.Map.RuntimeMap, new([], [seed.Items.Single(item => item.Entity == torchEntity)]), new Dictionary<string, AreaObjectRecord> { [torchEntity] = TorchRow(1) })])
            { NpcWearerFacts = (_, _) => new Arcanum.Simulation.Equipment.EquipmentWearer() };
        _areaKitWear = [sword, torch];
        _inventoryArtLookForSelfTest = SyntheticBarterLook();
        try
        {
            OpenBarterWindow(model(owner));
            var panel = _barterPanel!;
            var area = panel._area;
            Require(panel.ArtMode && area.BarterLook, "the original look opened");
            var dollPoint = new Vector2(AreaBarterArtLayout.DollButton.X + 5, AreaBarterArtLayout.DollButton.Y + 5);
            area.PressAt(dollPoint); area.ReleaseAt(dollPoint);
            Require(area.BodyDoll && panel.ArtView!.BodyDoll.Count(entry => entry.Entity is not null) == 1 && panel.ArtView.BodyDoll.Any(entry => entry.Slot == shieldSlot && entry.Entity == torchEntity),
                "the merchant's doll view shows only its torch on the shield slot");
            Require(area.BarterHit(Centre(weaponSlot)).Location == (int)weaponSlot, "the weapon slot's rectangle is hit");
            Require(panel.ArtView!.Grid.Any(item => item.Entity == "kit:1") && panel.ArtView.Grid.Any(item => item.Entity == "kit:2"), "the hero holds both items");
            Require(panel.View!.Hero.Single(line => line.Entity == "kit:2").Quote.Price > 0 && panel.View.Hero.Single(line => line.Entity == "kit:1").Quote.Price > 0, "the merchant buys both");

            // The filled shield slot (the wear test passes, the occupied slot is never swapped, IW35): the hero's torch goes back and nothing changes.
            var (gold, merchantGold, revision) = (owner.QueryGold(), owner.QueryNpcGold("merchant") ?? 0, owner.Version.Revision);
            var sounds = _barterSounds.Count;
            area.PressAt(AreaInventoryGridArea.CellCentre(panel.ArtView!.Grid.Single(item => item.Entity == "kit:2").Slot));
            Require(area.Held is { Partner: false }, "the hero's torch is on the cursor");
            area.ReleaseAt(Centre(shieldSlot));
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(area.Held is null && owner.QueryGold() == gold && owner.QueryNpcGold("merchant") == merchantGold && owner.Version.Revision == revision && _barterSounds.Count == sounds
                && panel.ArtView!.Grid.Any(item => item.Entity == "kit:2") && panel.ArtView.BodyDoll.Any(entry => entry.Slot == shieldSlot && entry.Entity == torchEntity),
                "the torch released on the merchant's filled shield slot went back and changed nothing");

            _itemSounds.Clear();
            // A slot the sword cannot be worn on (the wear test 0x464D20): it goes back silently, nothing changes.
            area.PressAt(AreaInventoryGridArea.CellCentre(panel.ArtView!.Grid.Single(item => item.Entity == "kit:1").Slot));
            area.ReleaseAt(Centre(Arcanum.Simulation.Equipment.EquipmentSlot.Helmet));
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(area.Held is null && owner.QueryGold() == gold && owner.QueryNpcGold("merchant") == merchantGold && owner.Version.Revision == revision && _barterSounds.Count == sounds
                && panel.ArtView!.Grid.Any(item => item.Entity == "kit:1"), "the sword released on the merchant's helmet slot went back and changed nothing");
            RequireItemSounds("a slot that refuses the item", "lift kit:1", "drop kit:1");

            // The empty weapon slot: paid for, worn by the merchant, drawn on its doll.
            var price = Math.Min(panel.View!.Hero.Single(line => line.Entity == "kit:1").Quote.Price, merchantGold);
            area.PressAt(AreaInventoryGridArea.CellCentre(panel.ArtView!.Grid.Single(item => item.Entity == "kit:1").Slot)); area.ReleaseAt(Centre(weaponSlot));
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(area.Held is null && owner.QueryGold() == gold + price && owner.QueryNpcGold("merchant") == merchantGold - price, $"the sale onto the empty weapon slot is paid ({price} of {merchantGold}): {area.BarterFrame?.Quote}");
            Require(owner.QueryNpcWorn("merchant")?.Worn.Any(entry => entry.Slot == weaponSlot && entry.Item == "kit:1") == true, "the merchant wears the sword on its weapon slot");
            Require(panel.ArtView!.BodyDoll.Any(entry => entry.Slot == weaponSlot && entry.Entity == "kit:1") && !panel.ArtView.Grid.Any(item => item.Entity == "kit:1") && panel.ArtView.Grid.Any(item => item.Entity == "kit:2"),
                "the sword is on the merchant's doll and off the hero's grid");
            RequireItemSounds("a sale onto a slot", "lift kit:1", "drop kit:1");
            Require(_barterSounds.Count == sounds + 1 && _barterSounds.Last() == BarterTradeSound, "the trade sound was asked");
            area.PressAt(AreaInventoryGridArea.CellCentre(panel.ArtView!.Grid.Single(item => item.Entity == "kit:2").Slot));
            EndBarter();
            RequireItemSounds("the window closed over a held item", "lift kit:2", "drop kit:2");
            return $"slot sale: filled shield slot refused, helmet refused, weapon slot paid {price} and worn";
        }
        finally
        {
            if (BarterOpen) EndBarter();
            _inventoryArtLookForSelfTest = null;
            _inventoryHost = host;
            _areaKitWear = kitWear;
        }
    }

    private async Task<string> AreaBarterArtForSelfTestAsync(GameSessionOwner owner, Func<GameSessionOwner, AreaBarter> model)
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-UI-064 barter art: " + why); }
        static Vector2 Ware(int location) => new(AreaBarterArtLayout.GridX + (location % 10 + .5f) * AreaBarterArtLayout.CellPixels,
            AreaBarterArtLayout.GridY + (location / 10 + .5f) * AreaBarterArtLayout.CellPixels);
        if (BarterOpen) CloseBarterByPlayer();
        var host = _inventoryHost;
        _inventoryHost ??= new AreaInventoryHost([]);
        _inventoryArtLookForSelfTest = SyntheticBarterLook();
        try
        {
            OpenBarterWindow(model(owner));
            var panel = _barterPanel!;
            var area = panel._area;
            Require(panel.ArtMode && area.BarterLook && area.LookMode == AreaInventoryMode.Barter && area.BarterFrame is { Background: 235, Name: "Smith" },
                "the original look opened in mode 1 with background 235");
            Require(panel._lookToggle is { Visible: false } && !panel.SellButtonsForSelfTest()[0].IsVisibleInTree(), "ARC-UI-2764: no Diagnostic view switch in play, the list hidden");
            // ARC-UI-3033: without a kit background the frame draws its own background art and the hero's inventory art; over a complete kit background it draws neither, and the kit's doll view and doll cover (when it has
            // them) are drawn in place of the window's; the opening shop's docked frame and the diagnostic look never take the kit.
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(area.KitBackdrop is null && area._kitDraw is { Background: true, Pack: true, KitDoll: false, KitCover: false }, "without a kit background the frame draws its own art: " + area._kitDraw);
            var kitTexture = ImageTexture.CreateFromImage(Image.CreateEmpty(4, 4, false, Image.Format.Rgba8));
            panel.SetKitBackdrop(new AreaKitBackdrop(new AreaKitOverlay(kitTexture, 1290 / 3.6, 876 / 3.6), null));
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(area.KitBackdrop is not null && area._kitDraw is { Background: false, Pack: false, KitDoll: false, KitCover: false }, "over a kit background the frame draws neither its background nor the hero's inventory art: " + area._kitDraw);
            Require(panel.KitState is { Background: 235, InZone: true }, "the window is the plain barter window in the zone: " + panel.KitState);
            var kitDollButton = new Vector2(AreaBarterArtLayout.DollButton.X + 5, AreaBarterArtLayout.DollButton.Y + 5);
            area.PressAt(kitDollButton); area.ReleaseAt(kitDollButton);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(area.BodyDoll && area._kitDraw is { Background: false, KitDoll: true, KitCover: false }, "the merchant's doll view is the kit's: " + area._kitDraw);
            var kitBagButton = new Vector2(AreaBarterArtLayout.BagButton.X + 5, AreaBarterArtLayout.BagButton.Y + 5);
            area.PressAt(kitBagButton); area.ReleaseAt(kitBagButton);
            Require(!area.BodyDoll, "the bag button shows the grid again");
            panel.SetKitBackdrop(null);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(area.KitBackdrop is null && area._kitDraw is { Background: true, Pack: true, KitDoll: false }, "without the kit background the frame is as before: " + area._kitDraw);
            panel.Docked = true;
            Require(!panel.KitState.InZone, "the docked frame is not in the window zone");
            panel.SetKitBackdrop(new AreaKitBackdrop(null, null));
            Require(area.KitBackdrop is null, "a docked frame takes no kit background");
            panel.Docked = false;
            panel.SetKitBackdrop(new AreaKitBackdrop(null, null));
            panel.Docked = true;
            Require(area.KitBackdrop is null, "docking drops a kit background at once");
            panel.Docked = false;
            Require(panel.KitState is { Background: 235, InZone: true }, "undocked again the frame is in the zone: " + panel.KitState);
            panel.DiagnosticSwitch = true;
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(!panel._lookToggle.Visible && !panel._debugBlock.Visible, "ARC-UI-2615: nothing of the debug mode in or around the original look");
            panel.DiagnosticSwitch = false;
            var view = panel.ArtView!;
            var sword = view.LootGrid.Single(item => item.Entity == "kit:1");
            var axe = view.Grid.Single(item => item.Entity == "axe");
            Require(!view.LootGrid.Any(item => item.Entity == "vest"), "the worn vest is not in the grid");
            // ARC-UI-1120 (HK25): the still pointer describes the ware first (0x57CCF0: the examine script, then the item window), then quotes it (0x578330).
            var described = _hotkeyDescriptionsForSelfTest;
            area.StillAt(Ware(sword.Location));
            Require(_hotkeyDescriptionsForSelfTest == described, "with the interface off (the synthetic run) the resting pointer describes nothing (0x5578C0)");
            area.ResetStill();
            var bars = _gameBarForSelfTest;
            _gameBarForSelfTest = true;
            try
            {
                area.StillAt(Ware(sword.Location));
                Require(_hotkeyDescriptionsForSelfTest == described + 1, "the resting pointer described the ware for the hero");
                area.StillAt(Ware(sword.Location));
                Require(_hotkeyDescriptionsForSelfTest == described + 1, "resting on the same ware again describes nothing new");
            }
            finally { _gameBarForSelfTest = bars; _messageLog.ClearHover(); }
            Require(area.BarterFrame!.Quote.StartsWith("Buy kit:1: ", StringComparison.Ordinal), "the resting pointer quotes the ware: " + area.BarterFrame.Quote);

            // ARC-UI-1120 (BW6): the cycle buttons are made on the follower background only, and a release over one asks for the previous or next follower.
            Require(!area.CycleShown && area.CycleAt(new(AreaBarterArtLayout.CycleLeft.X + 5, AreaBarterArtLayout.CycleLeft.Y + 5)) is null, "a merchant's window has no cycle buttons");
            var cycles = new List<int>();
            area.CycleRequested += cycles.Add;
            var plain = area.BarterFrame!;
            area.SetBarter(plain with { Background = AreaBarterArtLayout.FollowerArt });
            var (left, right) = (new Vector2(AreaBarterArtLayout.CycleLeft.X + 5, AreaBarterArtLayout.CycleLeft.Y + 5), new Vector2(AreaBarterArtLayout.CycleRight.X + 5, AreaBarterArtLayout.CycleRight.Y + 5));
            Require(area.CycleShown && area.CycleAt(left) == 0 && area.CycleAt(right) == 1, "the follower background shows both cycle buttons");
            var buttonSounds = new List<int>();
            area.SoundRequested += buttonSounds.Add;
            area.PressAt(right); area.ReleaseAt(right);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            area.PressAt(left); area.ReleaseAt(new(right.X, right.Y));
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            area.PressAt(left); area.ReleaseAt(left);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(cycles.SequenceEqual([1, 0]), "a release over the pressed button cycles (next, then previous); a release elsewhere does not: " + string.Join(",", cycles));
            Require(buttonSounds.Count(id => id == AreaGameBarLayout.PressSound) == 3 && buttonSounds.Count(id => id == AreaGameBarLayout.ReleaseSound) == 2, "press and release sounds: " + string.Join(",", buttonSounds));
            // An item in hand goes back with its drop sound before the arrow acts (0x574FD0 calls 0x575770 first).
            _itemSounds.Clear();
            area.Hold(new("axe", null, 0));
            area.PressAt(right); area.ReleaseAt(right);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(area.Held is null, "the arrow put the held axe back");
            RequireItemSounds("an item in hand over a cycle arrow", "drop axe");
            // ARC-UI-3370 (IW48): the cycle and arrange buttons' frames by state.
            var frameStates = await ButtonFrameStatesAsync(area, AreaWindowButton.CycleLeft, AreaWindowButton.CycleRight, AreaWindowButton.Arrange);
            Require(frameStates == "PASS arts=757:3,758:3,340:2", frameStates);
            GD.Print($"ARC-UI-3370 self-test button-frames barter {frameStates}");
            area.PressAt(right); area.ReleaseAt(right);
            Require(area.ButtonFrame(AreaWindowButton.CycleRight) == 2, "released on itself the button shows the hover frame");
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            area.Blocked = true;
            Require(area.ButtonFrame(AreaWindowButton.CycleRight) == 0, "a blocked window shows no hover");
            area.Blocked = false;
            area._Notification((int)Control.NotificationMouseExit);
            Require(area.ButtonFrame(AreaWindowButton.CycleRight) == 0, "the pointer leaving the frame ends the hover");
            area.SetBarter(plain);
            Require(!area.CycleShown, "the merchant background takes the buttons away");

            // ARC-UI-1917 (IW29, IW30): the merchant's doll view and its two toggle buttons at (8, 123) and (46, 123).
            var (dollPoint, bagPoint) = (new Vector2(AreaBarterArtLayout.DollButton.X + 5, AreaBarterArtLayout.DollButton.Y + 5), new Vector2(AreaBarterArtLayout.BagButton.X + 5, AreaBarterArtLayout.BagButton.Y + 5));
            Require(area.TogglesShown && !area.BodyDoll, "the doll and bag buttons are shown and the grid view is on first");
            Require(area.ToggleAt(dollPoint) == true && area.ToggleAt(bagPoint) == false && area.ToggleAt(new(AreaLootArtLayout.DollButton.X + 5, AreaLootArtLayout.DollButton.Y + 5)) is null,
                "the buttons are at the barter window's places, not the loot window's");
            // ARC-UI-3370 (IW48): a radio pair: the bag button is down at the open, the press itself switches, and the pointer changes neither frame.
            Require((area.ButtonFrame(AreaWindowButton.PartnerDoll), area.ButtonFrame(AreaWindowButton.PartnerBag)) == (0, 1), "the bag button is down at the open");
            area.MoveAt(dollPoint);
            Require(area.ButtonFrame(AreaWindowButton.PartnerDoll) == 0, "a button of the pair has no hover look");
            // ARC-UI-4289 (IW48): the switch plays the press sound once; the press on the chosen button and every release are silent.
            buttonSounds.Clear();
            area.PressAt(dollPoint);
            Require(area.Held is null, "a press on a toggle picks nothing up");
            Require(area.BodyDoll && (area.ButtonFrame(AreaWindowButton.PartnerDoll), area.ButtonFrame(AreaWindowButton.PartnerBag)) == (1, 0), "the press switches the pair and the view");
            area.ReleaseAt(new(dollPoint.X + 100, dollPoint.Y));
            Require(area.BodyDoll, "the release does nothing, wherever it is");
            area.PressAt(dollPoint); area.ReleaseAt(dollPoint);
            Require(area.BodyDoll && area.Held is null, "the doll button shows the doll view");
            Require(buttonSounds.SequenceEqual([AreaGameBarLayout.PressSound]), "the merchant's pair plays 3000 on the switch and nothing else: " + string.Join(",", buttonSounds));
            var worn = panel.ArtView!.BodyDoll.Where(slot => slot.Entity is not null).ToArray();
            Require(panel.ArtView.BodyDoll.Count == 9 && worn.Length == 1 && worn[0] is { Slot: Arcanum.Simulation.Equipment.EquipmentSlot.Armor, Entity: "vest" },
                "the view carries the merchant's nine slots and its worn vest in the armour slot: " + string.Join(",", worn.Select(slot => slot.Entity)));
            // ARC-UI-1926 (0x575CB0, 0x575200): the doll view hides the grid; a slot's rectangle is the location 1000 + slot and lifts the merchant's worn item, which is refused at no price
            // below Master haggle (0x462230): the hover quotes it, a release on the hero's grid and a right release buy nothing and it stays worn; an empty slot and a point off the slots lift nothing.
            var (vestPoint, emptyPoint) = (SlotCentre(Arcanum.Simulation.Equipment.EquipmentSlot.Armor), new Vector2(160, 190));
            Require(area.BarterHit(Ware(sword.Location)) == AreaBarterHit.None && area.BarterHit(new(8, 380)) == AreaBarterHit.None, "the doll view hides the grid");
            Require(area.BarterHit(vestPoint).Location == (int)Arcanum.Simulation.Equipment.EquipmentSlot.Armor && area.BarterHit(emptyPoint).Location == (int)Arcanum.Simulation.Equipment.EquipmentSlot.Helmet,
                "a slot's rectangle is the location 1000 + slot");
            area.PressAt(Ware(sword.Location));
            Require(area.Held is null, "a press where the grid was picks nothing in the doll view");
            area.PressAt(emptyPoint);
            Require(area.Held is null, "an empty slot lifts nothing");
            area.StillAt(vestPoint);
            Require(area.BarterFrame!.Quote.Contains("vest", StringComparison.OrdinalIgnoreCase) && area.BarterFrame.Quote.Contains("no price", StringComparison.Ordinal), "the resting pointer quotes the worn vest: " + area.BarterFrame.Quote);
            _itemSounds.Clear();
            var (wornGold, wornMerchantGold, wornRevision) = (owner.QueryGold(), owner.QueryNpcGold("merchant") ?? 0, owner.Version.Revision);
            area.PressAt(vestPoint);
            Require(area.Held is { Entity: "vest", Partner: true, Worn: null }, "a press on the merchant's armour slot lifts the worn vest");
            area.ReleaseAt(vestPoint);
            Require(area.Held is null && owner.Version.Revision == wornRevision, "released on its own doll it goes back");
            area.PressAt(vestPoint); area.ReleaseAt(AreaInventoryGridArea.CellCentre(119));
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(owner.QueryGold() == wornGold && owner.QueryNpcGold("merchant") == wornMerchantGold && owner.Version.Revision == wornRevision && area.Held is null && panel.ArtView!.BodyDoll.Any(slot => slot.Entity == "vest"),
                "the worn vest dragged onto the hero's grid was refused (no price below Master haggle) and stays worn: " + area.BarterFrame!.Quote);
            Require(area.BarterFrame!.Quote.Contains("vest", StringComparison.Ordinal) && panel.MessageForSelfTest()!.StartsWith("won't sell", StringComparison.Ordinal),
                $"the refusal is the project's text and leaves the quote line: '{area.BarterFrame.Quote}' '{panel.MessageForSelfTest()}'");
            var restedVest = area.BarterFrame.Quote;
            RequireItemSounds("a ware put back, then one refused for its price", "lift vest", "lift vest", "drop vest", "drop vest");
            area.RightReleaseAt(vestPoint);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(owner.QueryGold() == wornGold && owner.Version.Revision == wornRevision && panel.ArtView!.BodyDoll.Any(slot => slot.Entity == "vest"), "a right release on the worn vest buys nothing either");
            RequireItemSounds("a right release the merchant refuses", "lift vest", "drop vest");
            area.PressAt(AreaInventoryGridArea.CellCentre(axe.Slot)); area.ReleaseAt(vestPoint);
            Require(area.Held is null && owner.Version.Revision == wornRevision, "the hero's axe released on the merchant's filled armour slot goes back (an occupied slot is never swapped, IW35)");
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(area.BarterFrame!.Quote == restedVest, "a slot that refuses the item leaves the quote line: " + area.BarterFrame.Quote);
            area.ScrollLoot(1);
            Require(area.LootScroll == 0, "the wheel leaves the hidden grid's scroll alone");
            area.PressAt(bagPoint); area.ReleaseAt(bagPoint);
            Require(!area.BodyDoll && area.BarterHit(Ware(sword.Location)).Location == sword.Location, "the bag button shows the grid again");
            area.PressAt(dollPoint); area.ReleaseAt(dollPoint);
            area.Render(panel.ArtView!);
            Require(area.BodyDoll, "a redraw of the same window (a trade's) keeps the toggle");
            area.PressAt(bagPoint); area.ReleaseAt(bagPoint);

            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            RequireItemSounds("the hero's axe on the merchant's filled slot", "lift axe", "drop axe");
            var revision = owner.Version.Revision;
            area.PressAt(Ware(sword.Location)); area.ReleaseAt(Ware(69));
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(owner.Version.Revision == revision && area.Held is null, "a ware released on its own grid goes back");
            RequireItemSounds("a ware put back on its grid", "lift kit:1", "drop kit:1");

            var (gold, merchantGold, sounds) = (owner.QueryGold(), owner.QueryNpcGold("merchant") ?? 0, _barterSounds.Count);
            var sale = panel.View!.Hero.Single(line => line.Entity == "axe").Quote.Price;
            await RequireRestedFillAsync("barter", area, Require);
            area.StillAt(AreaInventoryGridArea.CellCentre(axe.Slot));
            var quoted = area.BarterFrame!.Quote;
            Require(quoted.Contains("axe", StringComparison.Ordinal), "the resting pointer quotes the axe: " + quoted);
            area.PressAt(AreaInventoryGridArea.CellCentre(axe.Slot)); area.ReleaseAt(Ware(69));
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(area.Remembered is null, "a placed item is remembered no more, so nothing is filled");
            var paid = Math.Min(sale, merchantGold);
            Require(owner.QueryGold() == gold + paid && panel.ArtView!.LootGrid.Any(item => item.Entity == "axe" && item.Location == 69) && _barterSounds.Count == sounds + 1,
                $"the axe dragged onto the merchant's grid sold for {paid} and lies on the released cell: {area.BarterFrame!.Quote}");
            Require(area.BarterFrame!.Quote == quoted && panel.MessageForSelfTest() == $"sold axe for {paid}",
                $"the finished trade left the quote and reported in the diagnostic text alone: '{area.BarterFrame.Quote}' '{panel.MessageForSelfTest()}'");
            RequireItemSounds("a sale", "lift axe", "drop axe");
            RequireBarterScriptLine(quoted); sounds++;

            gold = owner.QueryGold();
            var price = panel.View!.Wares.Single(line => line.Entity == "kit:1").Quote.Price;
            Require(price > 0 && price <= gold, $"the sword is affordable ({price} of {gold})");
            var ware = panel.ArtView!.LootGrid.Single(item => item.Entity == "kit:1");
            area.PressAt(Ware(ware.Location)); area.ReleaseAt(AreaInventoryGridArea.CellCentre(119));
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(owner.QueryGold() == gold - price && panel.ArtView!.Grid.Any(item => item.Entity == "kit:1") && _barterSounds.Count == sounds + 2,
                $"the sword dragged onto the hero's grid was bought for {price}: {area.BarterFrame!.Quote}");

            RequireItemSounds("a buy", "lift kit:1", "drop kit:1");
            // A right release on the hero's sword moves it to the merchant's side: a sale (IW36).
            gold = owner.QueryGold();
            var resale = Math.Min(panel.View!.Hero.Single(line => line.Entity == "kit:1").Quote.Price, owner.QueryNpcGold("merchant") ?? 0);
            area.RightReleaseAt(AreaInventoryGridArea.CellCentre(panel.ArtView!.Grid.Single(item => item.Entity == "kit:1").Slot));
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(resale > 0 && owner.QueryGold() == gold + resale && panel.ArtView!.LootGrid.Any(item => item.Entity == "kit:1") && _barterSounds.Count == sounds + 3,
                $"the right release sold the sword for {resale}: {area.BarterFrame!.Quote}");

            RequireItemSounds("a sale by a right release", "lift kit:1", "drop kit:1");
            // ARC-UI-1925 (IW35, IW36, IW45): the hero's worn item right-released on the doll is sold (the executor unwears it); the merchant's item released on the emptied slot is bought and worn at once.
            string wearMoves;
            var wornEntry = panel.ArtView!.Doll.FirstOrDefault(entry => entry.Entity is not null);
            if (wornEntry is null || !area.HeroTogglesShown) wearMoves = "worn sale and buy-wear not driven (no worn item or no toggle art)";
            else
            {
                var (wornItem, wornSlot) = (wornEntry.Entity!, wornEntry.Slot);
                var slotPoint = new Vector2(AreaHeroDollToggle.SlotRects[wornSlot].X + AreaHeroDollToggle.SlotRects[wornSlot].Width / 2, AreaHeroDollToggle.SlotRects[wornSlot].Y + AreaHeroDollToggle.SlotRects[wornSlot].Height / 2);
                area.SetHeroDoll(true);
                area.RightReleaseAt(slotPoint);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                if (owner.QueryEquipment().Worn.Any(entry => entry.Entity == wornItem)) wearMoves = $"worn {wornSlot} sale refused ({_barterText.Message})";
                else
                {
                    Require(panel.ArtView!.LootGrid.Any(item => item.Entity == wornItem), "the sold worn item is among the merchant's wares");
                    gold = owner.QueryGold();
                    var quote = panel.View!.Wares.FirstOrDefault(line => line.Entity == wornItem)?.Quote.Price ?? int.MaxValue;
                    if (quote > gold) wearMoves = $"worn {wornSlot} sold, buy-wear not driven ({quote} of {gold})";
                    else
                    {
                        var shown = panel.ArtView!.LootGrid.Single(item => item.Entity == wornItem);
                        area.PressAt(Ware(shown.Location)); area.ReleaseAt(slotPoint);
                        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                        Require(owner.QueryEquipment().Worn.Any(entry => entry.Slot == wornSlot && entry.Entity == wornItem) && owner.QueryGold() == gold - quote,
                            $"the merchant's item released on the empty {wornSlot} slot was bought and worn: {area.BarterFrame!.Quote}");
                        wearMoves = $"worn {wornSlot} sold by right release and bought back worn";
                    }
                }
                area.SetHeroDoll(false);
            }

            // ARC-UI-2138 (IW35, BW5): the hero's sword (bought back first) released on the merchant's empty weapon slot is sold and worn by the merchant; when the host gives no wearer for the merchant (the wear test cannot run) it goes back and
            // nothing changes.
            string slotSale;
            gold = owner.QueryGold();
            var again = panel.View!.Wares.FirstOrDefault(line => line.Entity == "kit:1");
            if (again is null || again.Quote.Price > gold || !panel.ArtView!.LootGrid.Any(item => item.Entity == "kit:1")) slotSale = "sale onto the merchant's slot not driven (the sword cannot be bought back)";
            else
            {
                area.PressAt(Ware(panel.ArtView!.LootGrid.Single(item => item.Entity == "kit:1").Location)); area.ReleaseAt(AreaInventoryGridArea.CellCentre(119));
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                Require(panel.ArtView!.Grid.Any(item => item.Entity == "kit:1"), "the sword is the hero's again");
                area.PressAt(dollPoint); area.ReleaseAt(dollPoint);
                var weapon = AreaBarterArtLayout.BodySlotRects[Arcanum.Simulation.Equipment.EquipmentSlot.Weapon];
                var weaponPoint = new Vector2(weapon.X + weapon.Width / 2f, weapon.Y + weapon.Height / 2f);
                Require(area.BarterHit(weaponPoint).Location == (int)Arcanum.Simulation.Equipment.EquipmentSlot.Weapon, "the weapon slot's rectangle is hit");
                (gold, merchantGold, revision) = (owner.QueryGold(), owner.QueryNpcGold("merchant") ?? 0, owner.Version.Revision);
                var swordPrice = Math.Min(panel.View!.Hero.Single(line => line.Entity == "kit:1").Quote.Price, merchantGold);
                _itemSounds.Clear();
                area.PressAt(AreaInventoryGridArea.CellCentre(panel.ArtView!.Grid.Single(item => item.Entity == "kit:1").Slot)); area.ReleaseAt(weaponPoint);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                RequireItemSounds("the sword on the merchant's empty weapon slot, sold or put back", "lift kit:1", "drop kit:1");
                var wornByMerchant = owner.QueryNpcWorn("merchant")?.Worn.Any(entry => entry.Slot == Arcanum.Simulation.Equipment.EquipmentSlot.Weapon && entry.Item == "kit:1") == true;
                if (wornByMerchant)
                {
                    Require(owner.QueryGold() == gold + swordPrice && panel.ArtView!.BodyDoll.Any(entry => entry.Slot == Arcanum.Simulation.Equipment.EquipmentSlot.Weapon && entry.Entity == "kit:1") && area.Held is null,
                        $"the sword sold onto the merchant's weapon slot is paid ({swordPrice}) and drawn on its doll: {area.BarterFrame!.Quote}");
                    slotSale = $"sword sold onto the merchant's weapon slot for {swordPrice} and worn";
                }
                else
                {
                    Require(owner.QueryGold() == gold && owner.Version.Revision == revision && area.Held is null, "a refused sale onto the slot changes nothing");
                    slotSale = "sword put back from the merchant's weapon slot (the wear test refused or the host gives no wearer)";
                }
                area.PressAt(bagPoint); area.ReleaseAt(bagPoint);
            }

            // ARC-UI-1918 (IW26, IW30): the hero's own doll toggle of the window (mode 1): the cover and the hero's slots with the doll button, the grid again with the bag button.
            var heroToggle = HeroDollToggleForSelfTest(area, panel.ArtView!, "barter");
            var heldFrame = area.BarterFrame!;

            panel.DiagnosticSwitch = true;
            panel._lookToggle.EmitSignal(BaseButton.SignalName.Pressed);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(!panel.ArtMode && panel.BuyButtonsForSelfTest().Count > 0 && panel.BuyButtonsForSelfTest()[0].IsVisibleInTree(), $"the switch shows the diagnostic window (art {panel.ArtMode}, buttons {panel.BuyButtonsForSelfTest().Count}, open {BarterOpen})");
            panel._lookToggle.EmitSignal(BaseButton.SignalName.Pressed);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(panel.ArtMode, "and the original look again");
            panel.DiagnosticSwitch = false;

            var (holeX, holeY) = AreaInventoryHole.Corner(AreaInventoryMode.Barter);
            _itemSounds.Clear();
            var last = panel.ArtView!.Grid.First(item => item.Entity != SessionHeroGrid.GoldEntity).Entity;
            area.Hold(new(last, null, 0));
            area.ReleaseAt(new(holeX + 10, holeY + 10));
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(!BarterOpen, "a release on the round view closed the window");
            RequireItemSounds("a held item over the round view", $"drop {last}");
            GD.Print("ARC-UI-5614 self-test held-window-buttons " + await HeldWindowButtonsForSelfTestAsync(heldFrame));
            return $"original look: quote, sell {paid} and buy {price} by drag, right-release sale {resale}, {wearMoves}, {slotSale}, {heroToggle}, switch, round-view close";
        }
        finally
        {
            if (BarterOpen) EndBarter();
            _inventoryArtLookForSelfTest = null;
            _inventoryHost = host;
        }
    }

    /// <summary>
    /// ARC-WORLD-096 native observation (stage `barter`, after the barter part, on the live session): the open scheduled the merchant's
    /// substitute container (its inventory source); the game time jumps to the event with the container on screen (the event is
    /// scheduled again), then, with the camera moved until the container is off screen, to the new event: the merchant regenerates when
    /// it has a source of its own and the container is cleared and generated again; the window opened again shows the new wares.
    /// Prints counts and outcomes only. SKIP for a merchant without a container or without lighting (no event pump).
    /// </summary>
    private async Task RunAreaRestockSmokeAsync(AreaConversationHost talk, string merchant, int speaker, AreaBarterView before)
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-WORLD-096 restock smoke: " + why); }
        if (_areaSession is not { } session || before.Merchant.Container is not { } container) { GD.Print("ARC-WORLD-096 native-smoke restock SKIP (the merchant has no substitute container)"); return; }
        if (_areaAmbient is not { Events: not null } driver || _camera is null) { GD.Print("ARC-WORLD-096 native-smoke restock SKIP (no event pump)"); return; }
        var host = RestockHostNow();
        Require(host is not null, "the restock host is ready");
        var map = new SessionMapId(CurrentAreaMap);
        var key = _inventoryHost!.Maps.Single(m => m.RuntimeMap == map.RuntimeMap).Row(container).Key;
        Require(_canvas!.AreaBodyRect(key) is not null, "the container draws a body");
        Require(session.QueryRestocks().Any(e => e.Holder == container), "the open scheduled the container (RK2, RK9)");
        var zoom = _camera.State.Zoom;
        // Moves the camera by the production manual pan until the container's screen test answers as wanted.
        bool Camera(bool onScreen)
        {
            var body = _canvas.AreaBodyRect(key)!.Value;
            var centre = body.GetCenter();
            for (var attempt = 0; attempt < 12 && host!.OnScreen(map, container) != onScreen; attempt++)
            {
                // Farther in each direction in turn; the zoom stays (the merchant search's area does not follow it, but the view does).
                var far = onScreen ? centre : centre + new Vector2(attempt % 2 == 0 ? 4000 : -4000, attempt % 4 < 2 ? 3000 : -3000) * (1 + attempt / 4);
                _camera.UpdateWorld(WorldAnchor, new GamepadLab.Core.Vec2(_camera.State.X - far.X, _camera.State.Y - far.Y), false, true, WorldViewport);
                _camera.Camera.ForceUpdateScroll();
            }
            return host!.OnScreen(map, container) == onScreen;
        }
        SessionRestockFiring Wait()
        {
            var due = session.QueryRestocks().Single(e => e.Holder == container).DeadlineMs - session.QueryClockSnapshot().GameTimestampMs;
            driver.AdvanceMilliseconds(Math.Max(1, due), AmbientSector());
            LogAreaEvents(driver);
            return driver.Events!.Last.Restocks.Single(f => f.Holder == container);
        }
        try
        {
            string first;
            if (Camera(onScreen: true))
            {
                var waited = Wait();
                Require(waited.Decision.Step == Arcanum.Simulation.Items.RestockStep.Reschedule && session.QueryRestocks().Any(e => e.Holder == container),
                    "on screen the event is scheduled again: " + waited.Decision.Step);
                first = "on screen: rescheduled";
            }
            else first = "could not show the container: on-screen half skipped";
            Require(Camera(onScreen: false), "the camera could not leave the container off screen");
            var fired = Wait();
            Require(fired is { Postponed: false, Decision.Step: Arcanum.Simulation.Items.RestockStep.RegenerateMerchantAndContainer },
                $"off screen it regenerates through its merchant: {fired.Decision.Step} postponed {fired.Postponed}");
            var done = fired.Regenerations.Single(r => r.Holder == container);
            Require(done.Outcome == SessionRestockOutcome.Regenerated && session.QueryRestocks().All(e => e.Holder != container), "the container regenerated: " + done.Outcome);
            _camera.ResetWorld(WorldAnchor, WorldViewport, zoom); _camera.Camera.ForceUpdateScroll();
            QueueDialogBarter(talk, (merchant, speaker));
            TakeDialogBarter();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(BarterOpen && _barterPanel!.View is { } again && again.Merchant.Entity == merchant, "the window opened again: " + _barterStatus);
            var after = _barterPanel!.View!;
            CloseBarterByPlayer();
            Require(!BarterOpen, "the player's close closed it");
            GD.Print("ARC-WORLD-096 native-smoke restock PASS " + System.Text.Json.JsonSerializer.Serialize(new {
                First = first,
                Fired = $"{fired.Decision.Step}, merchant regenerates {fired.Decision.MerchantRegenerates}",
                Container = $"removed {done.Removed}, coins {done.Coins}, created {done.Created.Count}, refused {done.Refused}, skipped {done.Skipped}",
                Wares = $"{before.Wares.Count} before, {after.Wares.Count} after; merchant gold {before.MerchantGold} before, {after.MerchantGold} after",
                Rescheduled = session.QueryRestocks().Any(e => e.Holder == container) }));
        }
        finally { _camera.ResetWorld(WorldAnchor, WorldViewport, zoom); _camera.Camera.ForceUpdateScroll(); }
    }

    /// <summary>
    /// ARC-WORLD-103 native observation (stage `barter`, after the barter part, on the live session): the first living NPC of the shown
    /// map's seed with an inventory source of its own whose set the project admits and with combat values gets its restock event through the window open's schedule
    /// (<see cref="AreaRestockHost.Schedule"/>); the game time jumps to it, the NPC regenerates and then wields its best items through the
    /// production event world (its combat values from the area's combat fields, its items' wear facts from their rows or prototypes), and
    /// the session's list shows the worn slots its record names. Prints counts and slots only. SKIP when the map has no such NPC.
    /// </summary>
    private void RunAreaNpcRedressSmoke()
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-WORLD-103 redress smoke: " + why); }
        if (_areaSession is not { } session || _areaAmbient is not { Events: not null } driver || _inventoryHost is not { } inventory || _combatHost is not { } combat)
        { GD.Print("ARC-WORLD-103 native-smoke redress SKIP (no session, event pump or combat host)"); return; }
        var host = RestockHostNow();
        Require(host is not null, "the restock host is ready");
        var map = inventory.Maps.Single(m => m.RuntimeMap == CurrentAreaMap);
        // A set the project does not admit keeps the list (Unsupported): only an NPC whose set reads regenerates.
        var npc = map.Seed.Holders.Where(holder => holder.Kind == SessionHolderKind.Npc).Select(holder => holder.Entity)
            .FirstOrDefault(entity => map.RestockSeed(entity).InventorySource is var source and not 0 && host!.Set(source).Status != SessionRestockSetStatus.Unsupported &&
                !session.QueryNpcDead(entity) && !session.QueryCompanion(entity).LedByPc && combat.Critter(CurrentAreaMap, entity) is not null &&
                !session.QueryRestocks().Any(e => e.Holder == entity));
        if (npc is null) { GD.Print("ARC-WORLD-103 native-smoke redress SKIP (no living NPC with a readable source of its own on this map)"); return; }
        Require(AreaRestockHost.Schedule(session, inventory, npc)?.Disposition == GameSessionDisposition.Changed, "the window open's schedule set the NPC's event");
        var before = session.QueryMapInventory(new(CurrentAreaMap))!.Holders.Single(h => h.Entity == npc).Items.Count(item => item.Facts.Worn);
        var due = session.QueryRestocks().Single(e => e.Holder == npc).DeadlineMs - session.QueryClockSnapshot().GameTimestampMs;
        driver.AdvanceMilliseconds(Math.Max(1, due), AmbientSector());
        LogAreaEvents(driver);
        var fired = driver.Events!.Last.Restocks.Single(f => f.Holder == npc);
        Require(fired is { Postponed: false, Decision.Step: Arcanum.Simulation.Items.RestockStep.Regenerate }, $"the NPC regenerates: {fired.Decision.Step} postponed {fired.Postponed}");
        var done = fired.Regenerations.Single();
        Require(done.Outcome is SessionRestockOutcome.Regenerated or SessionRestockOutcome.Cleared, "a regeneration: " + done.Outcome);
        Require(done.Wield is { Failure: GameSessionFailure.None }, "the NPC wielded its best items: " + done.Wield?.Failure);
        var worn = session.QueryNpcWorn(npc);
        Require(worn is not null, "the session records what the NPC wears");
        var shown = session.QueryMapInventory(new(CurrentAreaMap))!.Holders.Single(h => h.Entity == npc).Items.Where(item => item.Facts.Worn)
            .Select(item => (item.Entity, item.Facts.InventoryLocation)).ToArray();
        Require(shown.OrderBy(item => item.InventoryLocation).SequenceEqual(worn!.Worn.Select(item => (item.Item, (int)item.Slot))), "the list shows the recorded slots");
        GD.Print("ARC-WORLD-103 native-smoke redress PASS " + System.Text.Json.JsonSerializer.Serialize(new {
            Npc = $"source {map.RestockSeed(npc).InventorySource}, worn {before} before",
            Regeneration = $"{done.Outcome}: removed {done.Removed}, coins {done.Coins}, created {done.Created.Count}, refused {done.Refused}, skipped {done.Skipped}",
            Wield = string.Join(", ", done.Wield!.Steps.Select(step => $"{step.Slot}:{(step.Wielded is null ? "-" : "on")}{(step.Unsupported is null ? "" : " unsupported " + step.Failure)}")),
            Worn = string.Join(", ", worn.Worn.Select(item => $"{item.Slot}:{(item.Item.StartsWith("made:", StringComparison.Ordinal) ? "made" : "kept")}")) }));

        // ARC-WORLD-106: the viewer's NPC combat values read what the session dressed the NPC in (made items by their prototypes).
        static void Check(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-WORLD-106 npc-wear smoke: " + why); }
        var fights = combat.Worn(session, CurrentAreaMap, npc);
        Check(fights is not null && fights.Select(item => (item.Entity, item.Slot)).SequenceEqual(worn.Worn.Select(item => (item.Item, item.Slot))),
            "the combat host wears the recorded items: " + string.Join(", ", fights?.Select(item => item.Slot) ?? []));
        var build = combat.Build(session, CurrentAreaMap, npc);
        Check(build.Combat is not null, "the NPC builds: " + build.Failure);
        var life = session.QueryLife(build.Combat!.Target).View;
        Check(life is not null, "the NPC's life view");
        var state = life!.Record.State;
        var attack = build.Combat.AttackValues(life.Status, state, session.Rules.Combat);
        var weapon = worn.Worn.Any(item => item.Slot == Arcanum.Simulation.Equipment.EquipmentSlot.Weapon);
        Check(weapon == (attack.Weapon.Kind == WeaponKind.Weapon), $"a wielded weapon strikes ({weapon}, {attack.Weapon.Kind})");
        GD.Print("ARC-WORLD-106 native-smoke npc-wear PASS " + System.Text.Json.JsonSerializer.Serialize(new {
            Worn = string.Join(", ", fights!.Select(item => item.Slot)), Weapon = attack.Weapon.Kind.ToString(), attack.Skill, attack.SkillLevel,
            Firearms = build.Combat.Chooser(state).FirearmsLevel }));
    }

    /// <summary>
    /// ARC-UI-1765 native observation (stage `barter`, after the barter part, on the live session): the speaker's item identify and then item repair window opened through the path the
    /// dialog replies `ii` and `ri` take show the original look (the own window's frame with the NPC's image art read, the round view, every art of the window read); the pointer resting on the first of the
    /// hero's grid items quotes it (the item is remembered in the frame and the quote line holds the speaker's generated line) and a close frees the stack. A click would pay, so none is made.
    /// <c>ARC_AREA_SERVICE_CAPTURE=PREFIX</c> saves a readback of each window before the rest (PREFIX-identify-open.png, PREFIX-repair-open.png) and after it (PREFIX-identify.png, PREFIX-repair.png). Prints counts only.
    /// </summary>
    private async Task<string> ItemServiceArtForSmokeAsync(AreaConversationHost talk, string entity, int speaker)
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-UI-1765 item-service-art smoke: " + why); }
        var parts = new List<string>();
        foreach (var window in new[] { DialogWindowKind.ItemIdentify, DialogWindowKind.ItemRepair })
        {
            var name = window == DialogWindowKind.ItemIdentify ? "identify" : "repair";
            QueueDialogItemService(talk, (window, entity, speaker));
            TakeDialogItemService();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(ItemServiceOpen && _servicePanel is { IsOpen: true }, $"the {name} window opened: {_serviceStatus}");
            var panel = _servicePanel!;
            var area = panel._area;
            var look = area.Look;
            Require(panel.ArtMode && area.ServiceLook && look is not null && look.Art.ContainsKey(AreaServiceArtLayout.BackgroundArt), $"the {name} window shows the original look: " + (_inventoryArtContent?.Detail ?? "no art read"));
            var image = area.ServiceFrame?.Image;
            Require(image is null || look!.Art.ContainsKey(image.Value), $"the NPC's image {image} reads");
            Require(panel.RoundViewShown, "the round view shows the game view around the PC");
            var view = panel.ArtView!;
            var quote = "-";
            // Any item of the grid is quoted, the coins too (IS12): the hero of this stage may carry nothing else.
            if (view.Grid.FirstOrDefault() is { } item)
            {
                if (System.Environment.GetEnvironmentVariable("ARC_AREA_SERVICE_CAPTURE") is { Length: > 0 } before)
                {
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    using var open = GetViewport().GetTexture().GetImage();
                    if (open.SavePng($"{before}-{name}-open.png") != Error.Ok) throw new InvalidOperationException("AREA_SERVICE_CAPTURE_FAILED");
                }
                var described = _hotkeyDescriptionsForSelfTest;
                area.StillAt(AreaInventoryGridArea.CellCentre(item.Slot));
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                Require(!InterfaceBarsOn || _hotkeyDescriptionsForSelfTest == described + 1, "the resting pointer described the item in the message window");
                Require(area.ServiceFrame!.Selected == item.Entity && area.ServiceFrame.Quote.Length > 0, "the resting pointer remembered the item and quoted it: " + area.ServiceFrame.Quote);
                quote = area.ServiceFrame.Quote;
            }
            // ARC-UI-1820: the NPC's image (a kept picture) is printed with whether it fits the name plate (the original draws a larger one regardless; the generated plate it once had to fit is retired, ARC-UI-3143).
            if (image is { } art && look!.Art.GetValueOrDefault(art) is { } portrait)
            {
                var fits = AreaServiceArtLayout.ImageFitsNamePlate(portrait.GetWidth(), portrait.GetHeight());
                GD.Print($"ARC-UI-1820 NPC image {art} {portrait.GetWidth()}x{portrait.GetHeight()} fits the name plate: {fits}");
            }
            // ARC_AREA_WINDOW_ART=legacy|hd (the generated mode is retired, ARC-UI-3143): the window's three frames (the own window's `PDoll` and `Inventor` and the round view's lens) draw plain frames (ARC_AREA_WINDOW_CAPTURE=PREFIX saves PREFIX-item-service-NAME-MODE.png).
            await WindowArtSmokeAsync("item-service-" + name, area, [AreaServiceArtLayout.BackgroundArt, AreaInventoryArtLayout.PackArt, AreaInventoryHole.Art(AreaInventoryMode.Own), AreaInventoryArtLayout.ArrangeArt]);
            // The interface switch may rebuild the panel's view: read it again.
            area = _servicePanel!._area;
            Require(ItemServiceOpen && area.ServiceLook, $"the {name} window is still open in its original look after the window art run");
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_SERVICE_CAPTURE") is { Length: > 0 } capture)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var shot = GetViewport().GetTexture().GetImage();
                if (shot.SavePng($"{capture}-{name}.png") != Error.Ok) throw new InvalidOperationException("AREA_SERVICE_CAPTURE_FAILED");
                // ARC-UI-1908: the same frame with a portrait in the NPC's place (0x4CE680, 32 x 32 at the image's corner), the hero's own portrait standing in for a follower's: no
                // merchant of this map is led by the hero. ARC_AREA_SERVICE_CAPTURE saves it as PREFIX-NAME-portrait.png.
                if (_areaSession?.QueryHero()?.Portrait is > 0 and var standIn && area.ServiceFrame is { } plain)
                {
                    area.SetService(plain with { Portrait = standIn });
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    using var withPortrait = GetViewport().GetTexture().GetImage();
                    if (withPortrait.SavePng($"{capture}-{name}-portrait.png") != Error.Ok) throw new InvalidOperationException("AREA_SERVICE_CAPTURE_FAILED");
                    var standInTexture = HolderPortraitTexture(standIn);
                    Require(standInTexture is not null || SelfTestBootstrap, $"the portrait {standIn} reads, so the window draws it and not the art");
                    GD.Print($"ARC-UI-1908 service portrait stand-in {standIn} texture {(standInTexture is { } texture ? texture.GetWidth() + "x" + texture.GetHeight() : "not read")}");
                    area.SetService(plain);
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                }
                // The "before" of the graphics comparison: the diagnostic list behind the switch.
                panel.DiagnosticSwitch = true;
                panel._lookToggle.EmitSignal(BaseButton.SignalName.Pressed);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var list = GetViewport().GetTexture().GetImage();
                if (list.SavePng($"{capture}-{name}-diagnostic.png") != Error.Ok) throw new InvalidOperationException("AREA_SERVICE_CAPTURE_FAILED");
                panel._lookToggle.EmitSignal(BaseButton.SignalName.Pressed);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                Require(panel.ArtMode, "the switch went back to the original look");
                panel.DiagnosticSwitch = false;
            }
            parts.Add($"{name}: image {area.ServiceFrame!.Image?.ToString() ?? "none"}, portrait {area.ServiceFrame.Portrait?.ToString() ?? "none"}, items {view.Grid.Count}, quote '{quote}'");
            EndItemService();
            Require(!ItemServiceOpen, "the close closed it");
        }
        var line = string.Join("; ", parts);
        GD.Print("ARC-UI-1765 native-smoke item-service-art PASS " + line);
        return line;
    }

    /// <summary>ARC-UI-064 native observation (stage `barter`, on the live window): with the game's art the window shows the original barter
    /// window: mode 1, the background by the follower rule, the merchant's image and every shown item's inventory art read, the round view
    /// shown; a resting pointer on the first shown ware puts its quote on the quote line, and that ware pressed and released on its own grid
    /// goes back, changing nothing. <c>ARC_AREA_BARTER_CAPTURE=PATH.png</c> saves a readback of the window. Prints counts only.</summary>
    private async Task<string> BarterArtForSmokeAsync()
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-UI-064 barter-art smoke: " + why); }
        var panel = _barterPanel!;
        var area = panel._area;
        Require(panel.ArtMode && area.BarterLook && area.LookMode == AreaInventoryMode.Barter && area.Look is { } look
            && AreaBarterArtLayout.ArtNumbers.All(look.Art.ContainsKey), "the barter window shows the original look: " + (_inventoryArtContent?.Detail ?? "no art read"));
        var view = panel.ArtView!;
        var merchant = panel.View!.Merchant;
        var background = AreaBarterArtLayout.Background(merchant.Follower, _areaSession!.QueryParty().Followers.Count);
        Require(area.BarterFrame is { } frame && frame.Background == background && frame.Name == merchant.Name, $"background {area.BarterFrame?.Background} name '{area.BarterFrame?.Name}'");
        Require(view.HolderImage is not { } image || area.Look!.Art.ContainsKey(image), $"the merchant's image {view.HolderImage} reads");
        Require(panel.RoundViewShown, "the round view shows the game view around the PC");
        var drawn = view.LootGrid.Count(item => area.Look!.ItemArt(item.Entity) is not null);
        Require(drawn == view.LootGrid.Count, $"every shown item has its art ({drawn}/{view.LootGrid.Count})");
        var quote = "-";
        if (view.LootGrid.FirstOrDefault(item => AreaBarterArtLayout.ItemRect(item, area.LootScroll) is not null) is { } ware)
        {
            var rect = AreaBarterArtLayout.ItemRect(ware, area.LootScroll)!.Value;
            var point = new Vector2(rect.X + 16, rect.Y + 16);
            area.StillAt(point);
            quote = area.BarterFrame!.Quote;
            Require(quote.Length > 0 || merchant.Follower || panel.View.Wares.All(line => line.Entity != ware.Entity), "the resting pointer quotes the ware");
            area.PressAt(point);
            Require(area.Held is { Partner: true }, "the ware is on the cursor");
            area.ReleaseAt(new(AreaBarterArtLayout.GridX + 1, AreaBarterArtLayout.GridY + 1));
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(area.Held is null && panel.ArtView!.LootGrid.Any(item => item.Entity == ware.Entity), "released on its own grid it went back");
        }
        await CheckHeldOverBarsAsync("barter", area, panel.SetArtLook, true, Require);
        // ARC-UI-1194: with ARC_AREA_WINDOW_ART the window's frames (its background, the lens, the pack) are checked in the window-art mode under test (the pack's frames or the Legacy art) and captured.
        await WindowArtSmokeAsync("barter", area, [background, AreaInventoryHole.BarterArt, AreaInventoryArtLayout.PackArt, AreaInventoryArtLayout.ArrangeArt]);
        string doll;
        try { doll = await BarterDollForSmokeAsync(panel, area); }
        catch (Exception failure) { GD.Print("ARC-UI-1917 native-smoke barter-doll FAIL " + failure.Message); throw; }
        // ARC-UI-1750: with ARC_AREA_WINDOW_ART the hero's doll cover 341 (drawn over the pack with the hero's toggle set) is checked in the window-art mode under test too, and captured.
        if (WindowArtSmokeRequested)
        {
            Require(area.HeroTogglesShown, "the hero's doll toggle is shown (the cover and the buttons' art read), so the cover 341 can be checked");
            area.SetHeroDoll(true);
            try
            {
                await WindowArtSmokeAsync("barter-hero-doll", area, [AreaHeroDollToggle.CoverArt]);
                Require(area.HeroDoll, "the hero's doll toggle survives the window art check");
            }
            finally { area.SetHeroDoll(false); }
        }
        // ARC-UI-1751: the follower's window (825 on the follower background) also draws the two cycle buttons (757, 758): with ARC_AREA_WINDOW_ART they are checked in the window-art mode under test (the pack's frames or the Legacy art) too.
        if (WindowArtSmokeRequested)
        {
            var merchantFrame = area.BarterFrame!;
            area.SetBarter(merchantFrame with { Background = AreaBarterArtLayout.FollowerArt });
            Require(area.CycleShown, "the follower background shows the cycle buttons for the window art run");
            await WindowArtSmokeAsync("barter-follower", area, [AreaBarterArtLayout.FollowerArt, AreaInventoryHole.BarterArt, AreaInventoryArtLayout.PackArt, AreaInventoryArtLayout.ArrangeArt, AreaBarterArtLayout.CycleLeftArt, AreaBarterArtLayout.CycleRightArt]);
            area.SetBarter(merchantFrame);
        }
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_BARTER_CAPTURE") is { Length: > 0 } capture)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var shot = GetViewport().GetTexture().GetImage();
            if (shot.SavePng(capture) != Error.Ok) throw new InvalidOperationException("AREA_BARTER_CAPTURE_FAILED");
        }
        await RequireRestedFillAsync("barter", area, Require);
        var line = $"background {background}, image {view.HolderImage?.ToString() ?? "none"}, shown {view.LootGrid.Count} (drawn {drawn}, container {view.HolderContainer}), "
            + $"hero grid {view.Grid.Count}, quote '{quote}', {doll}";
        GD.Print("ARC-UI-064 native-smoke barter-art PASS " + line);
        return line;
    }

    /// <summary>
    /// ARC-UI-1917 native observation (stage `barter`, on the live window with the game's art): the doll and bag buttons are made at (8, 123) and (46, 123), the doll button shows the
    /// merchant's doll view (337 <c>Barter_PD</c> at (0, 157)) with its nine slots (a worn item's art or the slot's cover) and hides the grid, and the bag button shows the grid again; the
    /// toggle starts clear. With ARC_AREA_WINDOW_ART legacy or hd the doll's frame is checked in that mode and captured (ARC-UI-1750; the `generated` mode is retired, ARC-UI-3143);
    /// ARC_AREA_WINDOW_CAPTURE=PREFIX saves it as PREFIX-barter-doll-MODE.png. Prints counts only; a window without the buttons (the doll arts did not read) says so.
    /// </summary>
    private async Task<string> BarterDollForSmokeAsync(AreaBarterPanel panel, AreaInventoryGridArea area)
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-UI-1917 barter-doll smoke: " + why); }
        if (area.Look is not { } look) return "doll none (no look)";
        if (!area.TogglesShown)
        {
            // Without all three arts the window keeps the grid view by design; with them read, missing buttons are a regression.
            Require(!AreaBarterArtLayout.DollArtNumbers.All(look.Art.ContainsKey), "the doll arts read but the toggles are not shown");
            return "doll none (the doll arts did not read)";
        }
        Require(!area.BodyDoll, "the toggle starts clear at every open");
        var (dollPoint, bagPoint) = (new Vector2(AreaBarterArtLayout.DollButton.X + 2, AreaBarterArtLayout.DollButton.Y + 2), new Vector2(AreaBarterArtLayout.BagButton.X + 2, AreaBarterArtLayout.BagButton.Y + 2));
        Require(area.ToggleAt(dollPoint) == true && area.ToggleAt(bagPoint) == false, "the buttons are at (8, 123) and (46, 123)");
        area.PressAt(dollPoint); area.ReleaseAt(dollPoint);
        Require(area.BodyDoll && area.Held is null, "the doll button shows the doll view");
        var body = panel.ArtView!.BodyDoll;
        Require(body.Count == 9, $"the merchant's nine slots are in the view ({body.Count})");
        var worn = body.Count(slot => slot.Entity is not null);
        Require(body.Where(slot => slot.Entity is not null).All(slot => look.ItemArt(slot.Entity!) is not null), "every worn item has its art");
        Require(body.Where(slot => slot.Entity is null).All(slot => look.Art.ContainsKey(AreaInventoryArtLayout.Covers[slot.Slot])), "every empty slot has its cover art");
        Require(area.BarterHit(new(AreaBarterArtLayout.GridX + 5, AreaBarterArtLayout.GridY + 5)) == AreaBarterHit.None, "the grid is hidden in the doll view");
        // ARC-UI-2138 (IW35): the hero's first grid item released on a slot of the merchant's doll it cannot be worn on goes back silently (the merchant's wear test, 0x464D20), nothing changes; the sale onto a fitting slot would change
        // the live session, so the unit tests and the synthetic self-test drive it.
        var slotRelease = "no hero item";
        if (panel.ArtView!.Grid.FirstOrDefault() is { } heroItem && _areaSession is { } liveSession)
        {
            var fits = _inventoryHost!.Wearable(liveSession, heroItem.Entity, _areaKitWear) is { } wearable ? AreaInventoryHost.WearSlots(wearable) : [];
            if (AreaBarterArtLayout.BodySlotRects.Keys.FirstOrDefault(slot => !fits.Contains(slot), (Arcanum.Simulation.Equipment.EquipmentSlot)0) is var misfit && misfit != 0)
            {
                var rect = AreaBarterArtLayout.BodySlotRects[misfit];
                var revisionBefore = liveSession.Version.Revision;
                area.PressAt(AreaInventoryGridArea.CellCentre(heroItem.Slot));
                Require(area.Held is { Partner: false }, "the hero's item is on the cursor");
                area.ReleaseAt(new(rect.X + rect.Width / 2f, rect.Y + rect.Height / 2f));
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                Require(area.Held is null && liveSession.Version.Revision == revisionBefore && panel.ArtView!.Grid.Any(item => item.Entity == heroItem.Entity), $"the hero's item released on the merchant's {misfit} slot went back and changed nothing");
                slotRelease = $"hero item put back from the merchant's {misfit} slot";
            }
            else slotRelease = "the hero's item fits every slot";
        }
        // ARC-UI-1750: the doll 337 has a generated recipe, so the doll view is checked in the generated run too (every frame generated at the window's own device scale).
        await WindowArtSmokeAsync("barter-doll", area, [AreaBarterArtLayout.DollViewArt]);
        Require(area.BodyDoll, "the doll view survives the window art check");
        area.PressAt(bagPoint); area.ReleaseAt(bagPoint);
        Require(!area.BodyDoll, "the bag button shows the grid again");
        return $"doll {body.Count} slots ({worn} worn), {slotRelease}";
    }

    /// <summary>
    /// ARC-UI-1740 native observation (stage `barter`, on the live window with the game's art): a ware pressed and carried over the bet box asks the gate once
    /// (art 344 when it passes, 346 when it refuses, with the gate's line on the quote line), moving out sets the resting art 345, and the ware released on its
    /// own grid goes back. Nothing is released on the box (that would bet on the live session). Prints counts only.
    /// </summary>
    private async Task<string> BarterGambleHoverSmokeAsync()
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-UI-1740 barter-gamble smoke: " + why); }
        var panel = _barterPanel!;
        var area = panel._area;
        var view = panel.ArtView;
        if (!panel.ArtMode || view is null || area.Look is null) return "no original look";
        if (view.LootGrid.FirstOrDefault(item => AreaBarterArtLayout.ItemRect(item, area.LootScroll) is not null) is not { } ware) return "no ware shown";
        Require(area.GambleArtNow == AreaBarterArtLayout.GambleArt, "the box rests on art 345");
        var rect = AreaBarterArtLayout.ItemRect(ware, area.LootScroll)!.Value;
        area.PressAt(new(rect.X + 16, rect.Y + 16));
        Require(area.Held is { Partner: true }, "the ware is on the cursor");
        area.TrackGambleAt(new(AreaBarterArtLayout.GambleBox.X + 4, AreaBarterArtLayout.GambleBox.Y + 4));
        var over = area.GambleArtNow;
        Require(over is AreaBarterArtLayout.GambleOnArt or AreaBarterArtLayout.GambleRefusedArt, $"held over the box it shows 344 or 346, not {over}");
        var line = area.BarterFrame!.Quote;
        // ARC_AREA_BARTER_BET_CAPTURE saves an in-app readback of the window with the ware over the box to the caller's ignored path (a graphics report, never committed).
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_BARTER_BET_CAPTURE") is { Length: > 0 } capture)
        {
            for (var i = 0; i < 2; i++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            }
            using var image = GetViewport().GetTexture().GetImage();
            Require(image.SavePng(capture) == Error.Ok, "the capture saved to " + capture);
        }
        area.TrackGambleAt(new(AreaBarterArtLayout.GridX + 1, AreaBarterArtLayout.GridY + 1));
        Require(area.GambleArtNow == AreaBarterArtLayout.GambleArt, "moving out sets 345 again");
        area.ReleaseAt(new(AreaBarterArtLayout.GridX + 1, AreaBarterArtLayout.GridY + 1));
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Require(area.Held is null && panel.ArtView!.LootGrid.Any(item => item.Entity == ware.Entity), "released on its own grid it went back");
        return $"art {over}, line '{line}'";
    }

    /// <summary>
    /// ARC-UI-050 native observation on the original data (stage `barter`, with --hero): a living NPC speaker of the shown map, a merchant
    /// when one is there, is passed to the production path a `b:` reply takes once its talk ended; the window opens over the live session
    /// with its quotes (ARC-WORLD-090: the open moves a substitute container's coins onto the merchant and identifies the goods, its only
    /// change) and Escape closes it, changing nothing. Then, on a detached copy with the seeds attached again, the hero sells one item to
    /// that NPC (into its container when it has one) as a merchant buying everything and buys one ware it can pay for. Prints counts and
    /// outcomes only.
    /// </summary>
    private async Task RunAreaBarterSmokeAsync()
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-UI-050 barter smoke: " + why); }
        if (_areaSession is not { } session || _conversationHost is not { } talk) { GD.Print("ARC-UI-050 native-smoke barter SKIP (no area session or dialog host)"); return; }
        if (!AreaBarter.HeroCanTrade(session)) { GD.Print("ARC-UI-050 native-smoke barter SKIP (no living hero: start with --hero)"); return; }
        for (long until = 0; _barterData is null && SmokeWaiting(ref until);) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); AdoptBarterData(); }
        Require(_barterData is { Status: AreaBarterDataStatus.Ready, Data: not null }, "data " + _barterData?.Status + " " + _barterData?.Detail);
        var data = _barterData!.Value.Data!;
        var candidates = talk.Speakers.Select((speaker, index) => (Entity: AreaConversationState.EntityId(speaker.Row), Index: index, Fields: CombatFieldReader.Read(speaker.Row).Fields))
            .Where(c => c.Fields?.Npc is not null && !session.QueryNpcDead(c.Entity)).ToArray();
        if (candidates.Length == 0) { GD.Print($"ARC-UI-050 native-smoke barter SKIP (no living NPC speaker among {talk.Speakers.Count})"); return; }
        var chosen = candidates.FirstOrDefault(c => data.BuyList(c.Fields!.Critter!.InventorySource).Status is InventorySourceBuyStatus.Listed or InventorySourceBuyStatus.Everything);
        // ARC-WORLD-090: else a speaker with a substitute container in reach that buys something (the installed merchants).
        if (chosen.Entity is null)
            chosen = candidates.FirstOrDefault(c => new AreaBarterMerchant(c.Entity, "", 0, false, false, InventorySourceBuyList.Nothing, session.QueryCompanion(c.Entity).LedByPc)
                .WithSubstitute(_inventoryHost?.Substitute(session, c.Entity), talk.Speakers[c.Index], SpeakerCell, data)
                .ContainerBuyList?.Status is InventorySourceBuyStatus.Listed or InventorySourceBuyStatus.Everything);
        if (chosen.Entity is null) chosen = candidates.FirstOrDefault(c => c.Fields!.Npc!.RetailPriceMultiplier != 0);
        if (chosen.Entity is null) chosen = candidates[0];
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused;
        _worldFocusSimulationForSelfTest = true; _worldFocused = true;
        try
        {
            // The scenery loops of a newly shown map start on its first frame with a hero cell (ProcessAreaSceneryAnimation), a retry later when the
            // goal table was busy: four goal runs, one session revision. Let that happen before the baseline revision, or the look's frames below
            // pay for it (stage alone, ARC-DEV-393).
            // ARC-DEV-2042: an earlier stage (knockdown) leaves a test clock set, and in a native smoke ProcessWorld then returns before
            // ProcessAreaSceneryAnimation, so the shown session's host (replaced by that stage) is never rebuilt and its start never retried. The stage
            // drives that per-frame step itself, as the scenery smokes do.
            for (long until = 0; (ShownSceneryHost is not { StartPending: false }) && SmokeWaiting(ref until);) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); ProcessAreaSceneryAnimation(); }
            Require(ShownSceneryHost is { StartPending: false }, "the scenery loops started within 60 s (the first frame with a hero cell)");
            var revision = session.Version.Revision;
            QueueDialogBarter(talk, (chosen.Entity, chosen.Index));
            TakeDialogBarter();
            Require(BarterOpen && _barterPanel!.View is { } view && view.Merchant.Entity == chosen.Entity, "the window opened with the speaker: " + _barterStatus);
            var live = _barterPanel!.View!;
            // ARC-WORLD-090: the open's coins and identification; ARC-WORLD-096: the restock schedule of the shown object.
            // ARC-UI-1740: the first open of the session also throws the gambling roll (one revision, once).
            Require(session.Version.Revision - revision is >= 0 and <= 3, "the open is three revisions at most");
            revision = session.Version.Revision;
            var art = await BarterArtForSmokeAsync();
            Require(session.Version.Revision == revision, "the original look's checks changed nothing");
            // ARC-UI-1740: the bet box's hover (its gate's line is a random pick of the session generator, so it comes after the no-change check).
            var gamble = await BarterGambleHoverSmokeAsync();
            revision = session.Version.Revision;
            CloseBarterByPlayer();
            Require(!BarterOpen && session.Version.Revision == revision, "the player's close closed it; nothing changed");
            var saved = session.Capture();
            GameSessionRestoreOptions CopyOptions() => new(new(saved.Identity.World, session.Flags.Binding.Identity.Module),
                session.QueryClockSnapshot().ProfileBinding, new(Guid.NewGuid()), session.Limits, session.Rules.Mode, session.Experience, session.Difficulty,
                LoadRandom: session.QueryRandom());
            using var copy = GameSessionOwner.Restore(saved, CopyOptions()).Owner ?? throw new InvalidOperationException("copy");
            Require(_inventoryHost?.Attach(copy) == GameSessionFailure.None, "seeds attached to the copy");
            var buysAll = live.Merchant with { BuyList = new InventorySourceBuyList(InventorySourceBuyStatus.Everything, []) };
            var inventory = _inventoryHost!;
            // ARC-UI-1740: the copy's merchant gambles (3 points, level 12) with the fallback lines (the generated ones draw from the live session).
            var model = new AreaBarter(copy, inventory, data, buysAll, () => 50, _ => true,
                (item, kind) => inventory.KnownRow(item) is not null ? inventory.Name(item, _hoverNames?.Catalog) : AreaInventoryHost.KindName(kind, _hoverNames?.Catalog),
                merchantGambling: () => new(Arcanum.Simulation.Skills.Skill.Gambling, 3, 3, 12, Arcanum.Simulation.Combat.SkillTraining.None));
            var before = model.View();
            var sellable = before.Hero.FirstOrDefault(line => line.Quote.Price > 0);
            Require(sellable is not null, "no hero item sells to a merchant buying everything");
            var gold = copy.QueryGold();
            var sold = model.Sell(sellable!.Entity);
            Require(sold.Moved && copy.QueryGold() == gold + sold.Total, "the sale moved the item and paid at most the merchant's coins: " + sold.Text);
            var ware = model.View().Wares.FirstOrDefault(line => line.Quote.Price > 0 && (long)line.Quote.Price * line.Count <= copy.QueryGold());
            var bought = ware is null ? "none affordable" : model.Buy(ware.Entity) is var trade && trade.Moved ? trade.Text : "refused: " + trade.Text;
            // ARC-UI-1809: the bets on detached sessions that never replace the live one: the real merchant's wares (its seeds attached), the player's item prototypes and
            // the real prices, with a gambler hero (the self-test's: 5 Gambling points, 5000 coins; the live hero seldom has Gambling points or the coins of a ware) whose
            // saved roll is chosen by the session seed, so the roll is controlled: at most 90 against a merchant of level 0 must win (the check's effectiveness is capped at
            // 95), 96 or more must lose whatever the merchant's level. Each bet uses exactly the saved roll, costs nothing on a win and the quote on a loss, and saves the
            // check's own draw as the next roll.
            string BetOnDetached(string label, int merchantLevel, Func<int, bool> rollWanted, bool expectWin)
            {
                int[] basicPoints = new int[12];
                basicPoints[(int)Arcanum.Simulation.Skills.Skill.Gambling] = 5;
                var gamblerHero = new SessionHeroDefinition(16089, CharacterRace.HalfElf, CharacterGender.Male, [20, 20, 20, 20, 20, 20, 20, 20, 0, 0], 1, 5, 0,
                    null, null, 5000, [], Advancement: SessionHeroAdvancement.None with { BasicSkills = [.. basicPoints] });
                var actor = session.QueryActor();
                GameSessionOwner? detached = null;
                for (ulong randomSeed = 0; randomSeed < 400 && detached is null; randomSeed++)
                {
                    var made = AreaTransitionCoordinator.CreateSession(session.QueryClockSnapshot().ProfileBinding, Guid.NewGuid(), Guid.NewGuid(), new(actor.Cell.X, actor.Cell.Y),
                        actor.Map.RuntimeMap, new AreaHeroLoad(AreaHeroStatus.Ready, AreaStartingHero.Find("half-elf-male")!, gamblerHero, 2352, 0, null, "synthetic"),
                        randomSeed: randomSeed).Owner ?? throw new InvalidOperationException("gambler session");
                    made.EnsureGamblingRoll(made.Version);
                    if (made.QueryGamblingRoll() is { } thrown && rollWanted(thrown)) detached = made; else made.Dispose();
                }
                Require(detached is not null, $"a seed with a {label} first roll within 400 seeds");
                using var gamblerSession = detached!;
                Require(inventory.Attach(gamblerSession) == GameSessionFailure.None, $"the real seeds attached to the {label} gambler's session");
                var gambler = new AreaBarter(gamblerSession, inventory, data, buysAll, () => 50, _ => true,
                    (item, kind) => inventory.KnownRow(item) is not null ? inventory.Name(item, _hoverNames?.Catalog) : AreaInventoryHost.KindName(kind, _hoverNames?.Catalog),
                    merchantGambling: () => new(Arcanum.Simulation.Skills.Skill.Gambling, 3, 3, merchantLevel, Arcanum.Simulation.Combat.SkillTraining.None));
                var wares = gambler.View().Wares;
                if (wares.FirstOrDefault(line => !line.Stack && gambler.CheckGamble(line.Entity).Allowed) is not { } stake)
                    return $"{label}: NOT BET, no single ware passed the gate ({(wares.Count == 0 ? "no wares" : gambler.CheckGamble(wares[0].Entity).Gate.Refusal.ToString())})";
                var (goldBefore, rollBefore, revisionBefore) = (gamblerSession.QueryGold(), gamblerSession.QueryGamblingRoll(), gamblerSession.Version.Revision);
                var price = stake.Quote.Price;
                var bet = gambler.Gamble(stake.Entity);
                Require(bet.Settled, $"the {label} bet settled: " + bet.Text);
                var check = bet.Bet!.Check!;
                Require(check.Check.Roll == rollBefore, $"the {label} bet used the saved roll {rollBefore}, not {check.Check.Roll}");
                Require(check.Fated || check.Success == (check.Check.Roll + check.Check.Difficulty <= check.Check.Effectiveness), $"the {label} outcome follows roll + difficulty <= effectiveness");
                Require(bet.Won == expectWin, $"the {label} bet {(expectWin ? "wins" : "loses")} on roll {rollBefore} (effectiveness {check.Check.Effectiveness}, difficulty {check.Check.Difficulty}): {bet.Text}");
                Require(bet.Paid == (bet.Won ? 0 : price * stake.Count) && gamblerSession.QueryGold() == goldBefore - bet.Paid, $"a win costs nothing and a loss the quote ({label})");
                // ARC-UI-2215: a win moves the ware to the hero, a loss only pays and the ware stays with the merchant.
                Require(gamblerSession.QueryPcInventory().Any(item => item.Entity == stake.Entity) == bet.Won, $"a win moved the ware to the hero, a loss left it with the merchant ({label}): " + bet.Text);
                Require(gamblerSession.QueryGamblingRoll() == check.NextGamblingRoll && check.NextGamblingRoll is >= 1 and <= 100 && gamblerSession.Version.Revision == revisionBefore + 1,
                    $"the check's own draw is the next saved roll, the win's move or the loss's payment, one revision ({label}): next {gamblerSession.QueryGamblingRoll()} vs {check.NextGamblingRoll}, revisions {revisionBefore} -> {gamblerSession.Version.Revision}");
                return $"{label}: {(bet.Won ? "won" : "lost")} {stake.Text} (roll {check.Check.Roll} + {check.Check.Difficulty} against {check.Check.Effectiveness}, paid {bet.Paid}, reaction {bet.ReactionChange})";
            }
            var betText = BetOnDetached("won", 0, roll => roll <= 90, true) + "; " + BetOnDetached("lost", Arcanum.Simulation.Skills.SkillRules.MaxLevel, roll => roll >= 96, false);
            // A merchant without Gambling points refuses every ware (category 9), as the live merchant of the first shop does.
            var noGambler = new AreaBarter(copy, inventory, data, buysAll, () => 50, _ => true, (item, kind) => item, merchantGambling: () => new(Arcanum.Simulation.Skills.Skill.Gambling, 0, 0, 0, Arcanum.Simulation.Combat.SkillTraining.None));
            if (noGambler.View().Wares.FirstOrDefault() is { } anyWare)
                Require(noGambler.CheckGamble(anyWare.Entity).Gate.Refusal == Arcanum.Simulation.Items.GambleRefusal.NoGambler, "a merchant without Gambling points refuses the bet");
            Require(session.Version.Revision == revision, "the live session is untouched");
            GD.Print("ARC-UI-1740 native-smoke barter-gamble PASS " + gamble + "; detached gambler: " + betText);
            GD.Print("ARC-UI-050 native-smoke barter PASS " + System.Text.Json.JsonSerializer.Serialize(new {
                Merchant = $"speaker {chosen.Index} of {talk.Speakers.Count}, multiplier {live.Merchant.Multiplier}, buys {live.Merchant.BuyList.Status}, fence {live.Merchant.Fence}, script {live.Merchant.BuyScript}",
                Container = live.Merchant.Container is null ? "none" : $"buys {live.Merchant.ContainerBuyList?.Status}, identified {session.Capture().Inventory.Identified.Count}",
                Live = $"hero items {live.Hero.Count} (priced {live.Hero.Count(l => l.Quote.Price > 0)}), wares {live.Wares.Count} (priced {live.Wares.Count(l => l.Quote.Price > 0)}), gold {live.HeroGold}/{live.MerchantGold}, haggle {live.Haggle} {live.Training}, reaction {live.Reaction}",
                Sold = sold.Text, Bought = bought, Art = art }));
            // ARC-UI-1765: the same speaker's item identify and repair windows in the original look (the quote only: nothing is paid on the live session).
            var service = await ItemServiceArtForSmokeAsync(talk, chosen.Entity, chosen.Index);
            await RunAreaRestockSmokeAsync(talk, chosen.Entity, chosen.Index, live);
            // ARC-UI-1925 (IW35, IW36, IW45): last, because it changes the live session (the hero's gold and slots): the window again, for the wear moves of the hero's doll.
            QueueDialogBarter(talk, (chosen.Entity, chosen.Index));
            TakeDialogBarter();
            GD.Print($"ARC-UI-1925 barter {(BarterOpen ? await BarterHeroDollMovesStepAsync(session) : "not driven (the window did not reopen)")}");
            if (BarterOpen && _barterPanel is { ArtMode: true } shownPanel)
                GD.Print($"ARC-UI-6543 barter {await SlotlessOnHeroDollStepAsync(shownPanel._area, session, "barter", () => (shownPanel.ArtView!.Grid, shownPanel.ArtView.LootGrid), () => SyncAreaBarter(force: true))}");
            if (BarterOpen) CloseBarterByPlayer();
            GD.Print($"ARC-UI-6453 barter coins {await BarterCoinsStepAsync(session, talk, chosen.Entity, chosen.Index, companion: false)}");
            // ARC-UI-3198 (IW38): last, because it joins the speaker to the party: the arrange button in the window of a shop's NPC and of the hero's follower.
            GD.Print($"ARC-UI-3198 barter {await BarterArrangeFollowerStepAsync(session, talk, chosen.Entity, chosen.Index)}");
            GD.Print($"ARC-UI-6453 barter coins {await BarterCoinsStepAsync(session, talk, chosen.Entity, chosen.Index, companion: true)}");
            GD.Print($"ARC-UI-6522 barter release {await BarterReleaseStepAsync(session, talk, chosen.Entity, chosen.Index)}");
        }
        finally
        {
            if (BarterOpen) EndBarter();
            if (ItemServiceOpen) EndItemService();
            _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused;
        }
    }

    /// <summary>
    /// ARC-UI-3198 native observation (stage `barter`, on the live window with the game's art): the arrange button (art 340) of the barter window arranges the hero's grid and, when the partner's
    /// direct leader is the hero (the original's follower flag of the window, ledger IW38), the follower's grid in the same layout; a shop's NPC (no leader) is left as it is. First the speaker as it
    /// stands: a press changes none of its shown slots. Then the speaker joins the party and the window opens again: the first press lays the follower's items out row by row (inside the grid,
    /// no shared cell, the tallest, widest item at cell 0, the same items), the next column by column, and at least one of the two moved its slots. Returns a line for the log; a speaker with fewer than two shown
    /// items or a window whose art did not read says so.
    /// </summary>
    private async Task<string> BarterArrangeFollowerStepAsync(GameSessionOwner session, AreaConversationHost talk, string entity, int index)
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-UI-3198 barter-arrange smoke: " + why); }
        async Task<(AreaInventoryGridArea Area, Vector2 Centre)?> OpenAsync()
        {
            QueueDialogBarter(talk, (entity, index));
            TakeDialogBarter();
            if (!BarterOpen || _barterPanel is not { ArtMode: true } panel || panel._area is not { BarterLook: true, ArrangeShown: true } area) { if (BarterOpen) EndBarter(); return null; }
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var art = area.Look!.Art[AreaInventoryArtLayout.ArrangeArt];
            var centre = new Vector2(AreaInventoryArtLayout.ArrangeButton.X + art.GetWidth() / 2f, AreaInventoryArtLayout.ArrangeButton.Y + art.GetHeight() / 2f);
            Require(area.ArrangeAt(centre), "the arrange button is hit at its art's centre");
            return (area, centre);
        }
        (string Entity, int Slot, int Width, int Height)[] Shown() => _barterPanel!.ArtView!.LootGrid.Select(item => (item.Entity, item.Location, item.Width, item.Height)).ToArray();
        async Task PressAsync(AreaInventoryGridArea area, Vector2 centre)
        {
            var (flag, quote) = (_arrangeLayout, area.BarterFrame!.Quote);
            area.PressAt(centre); area.ReleaseAt(centre);
            // frames: an input event reaches the app within a few frames
            for (var frame = 0; frame < 6 && _arrangeLayout == flag; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(_arrangeLayout != flag, "the release reaches the app (the layout flag flips once per press)");
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(area.BarterFrame!.Quote == quote && _barterText.Message.Length > 0 && _barterText.Message != quote, $"the arrange button leaves the quote line '{quote}': '{area.BarterFrame.Quote}'");
        }
        // 1. The speaker as it stands (a shop's NPC, or a speaker the hero already leads is not driven here): the press leaves its shown slots alone.
        if (session.QueryCompanion(entity).LedByPc) return "not driven (the speaker already follows the hero)";
        if (await OpenAsync() is not { } shop) return "not driven (the window's art did not read)";
        Require(!_barter!.Merchant.Follower, "a speaker that does not follow the hero is no follower in the window");
        var shopBefore = Shown();
        await PressAsync(shop.Area, shop.Centre);
        Require(Shown().SequenceEqual(shopBefore), "the button leaves a shop's NPC's grid as it is");
        CloseBarterByPlayer();
        // 2. The speaker joins the party: the window is the follower's.
        var join = session.ForceJoinParty(session.Version, entity);
        if (join.Disposition == GameSessionDisposition.Rejected) return $"not driven (the speaker did not join: {join.Failure})";
        if (await OpenAsync() is not { } follower) return "not driven (the follower's window did not open with the art)";
        Require(_barter!.Merchant.Follower && BarterOpen, "the joined speaker's window is the follower's");
        var before = Shown();
        if (before.Length < 2) { CloseBarterByPlayer(); return $"not driven (the follower shows {before.Length} item(s))"; }
        void Check(string layout, (string Entity, int Slot, int Width, int Height)[] items)
        {
            Require(items.Select(item => item.Entity).Order(StringComparer.Ordinal).SequenceEqual(before.Select(item => item.Entity).Order(StringComparer.Ordinal)), $"{layout}: the same items are shown");
            var cells = items.Sum(item => item.Width * item.Height);
            var marked = InventoryGridRules.Occupied(items.Select(item => new InventoryGridItem(item.Slot, item.Width, item.Height)), InventoryGridRules.CritterRows).Count(cell => cell);
            Require(marked == cells, $"{layout}: no two items share a cell and all lie inside the grid ({marked} marked of {cells})");
            var first = items.OrderBy(item => item.Slot).First();
            var largest = items.OrderByDescending(item => item.Height).ThenByDescending(item => item.Width).First();
            Require(first.Slot == 0 && (first.Height, first.Width) == (largest.Height, largest.Width), $"{layout}: the tallest, widest item lies at cell 0");
        }
        var revision = session.Version.Revision;
        await PressAsync(follower.Area, follower.Centre);
        var rows = Shown(); Check("rows", rows);
        Require(session.Version.Revision >= revision, "the press kept the session's revision");
        await PressAsync(follower.Area, follower.Centre);
        var columns = Shown(); Check("columns", columns);
        Require(!rows.SequenceEqual(before) || !columns.SequenceEqual(rows), "the follower's slots moved by one of the two presses");
        var heroCells = session.QueryHeroGrid().Items.Sum(item => item.Width * item.Height);
        Require(InventoryGridRules.Occupied(session.QueryHeroGrid().Items.Select(item => new InventoryGridItem(item.Slot, item.Width, item.Height)), SessionHeroGrid.Rows).Count(cell => cell) == heroCells,
            "the hero's grid is laid out without a shared cell as well");
        CloseBarterByPlayer();
        return $"PASS shop-unchanged follower items={before.Length} rows=[{string.Join(' ', rows.OrderBy(i => i.Slot).Select(i => $"{i.Slot}:{i.Width}x{i.Height}"))}] columns=[{string.Join(' ', columns.OrderBy(i => i.Slot).Select(i => $"{i.Slot}:{i.Width}x{i.Height}"))}]";
    }

    /// <summary>
    /// ARC-UI-1918 (IW26, IW30, IW45): the hero's own doll toggle of a window of modes 1 to 4 over the synthetic art set. Both buttons are shown at (713, 37) and (751, 37) with the toggle
    /// clear; a press on the doll button sets it, so no cell of the hero's grid is hit and the slot of its worn item is, which lifts the item with its slot; a release on the same slot puts it back
    /// and the bag button clears the toggle, the grid being hit again. <paramref name="picks"/> false is the See Contents window (mode 4), which
    /// lifts nothing (the left press skips mode 4, XR16) while its toggle buttons, the button system's, work. Returns a line for the log. ARC-UI-3370: the press itself sets the toggle.
    /// </summary>
    private static string HeroDollToggleForSelfTest(AreaInventoryGridArea area, AreaInventoryView view, string window, bool picks = true)
    {
        void Require(bool value, string why) { if (!value) throw new InvalidOperationException($"ARC-UI-1918 hero doll toggle ({window}): " + why); }
        Require(area.HeroTogglesShown && !area.HeroDoll, "both buttons are shown with the toggle clear");
        // The doll button's top-left corner and the bag button's right end: the synthetic buttons (80 pixels wide) overlap, and the point on the bag button's free part is right of the doll button's.
        var dollPoint = new Vector2(AreaHeroDollToggle.DollButton.X + 2, AreaHeroDollToggle.DollButton.Y + 2);
        var bagPoint = new Vector2(AreaHeroDollToggle.BagButton.X + area.Look!.Art[AreaLootArtLayout.BagButtonArt].GetWidth() - 2, AreaHeroDollToggle.BagButton.Y + 2);
        // On no button and beside the round view, where a release closes the window (IW34).
        var away = new Vector2(120, 60);
        Require(area.HeroToggleAt(dollPoint) == true && area.HeroToggleAt(bagPoint) == false && area.HeroToggleAt(away) is null, "the buttons are hit at their places");
        var sounds = new List<int>();
        void Heard(int sound) => sounds.Add(sound);
        area.SoundRequested += Heard;
        var inPlay = area.InterfaceRules;
        try
        {
            Require((area.ButtonFrame(AreaWindowButton.HeroDoll), area.ButtonFrame(AreaWindowButton.HeroBag)) == (0, 1), "the bag button is down at the open");
            area.PressAt(dollPoint);
            Require(area.HeroDoll && (area.ButtonFrame(AreaWindowButton.HeroDoll), area.ButtonFrame(AreaWindowButton.HeroBag)) == (1, 0), "the press sets the toggle and swaps the frames");
            area.ReleaseAt(away);
            Require(area.HeroDoll, "a release away from the button changes nothing");
            area.PressAt(dollPoint); area.ReleaseAt(dollPoint);
            Require(area.HeroDoll && area.Held is null, "a press on the chosen button does nothing more");
            Require(sounds.SequenceEqual([AreaGameBarLayout.PressSound]), "ARC-UI-4289 (IW48): only the press that switches is heard; the chosen button's press and the releases are silent: " + string.Join(",", sounds));
            // In Steamwoven a press answers only the button it began on: dragged onto the other one, or from an empty place onto it, it chooses nothing (ARC-UI-5667).
            area.InterfaceRules = () => InterfaceRuleProfile.Steamwoven;
            var due = (long)Time.GetTicksMsec() + 1000;
            foreach (var from in new[] { dollPoint, away })
            {
                area.PressAt(from); area.MoveAt(bagPoint); area.PollHeld(due); area.PollHeld(due + 251); area.ReleaseAt(bagPoint);
                Require(area.HeroDoll && sounds.Count == 1, $"a press begun at {from} chooses no other button in Steamwoven");
            }
            // ARC-UI-4289 (CHW29): in the original a member of the pair is never held, so the press dragged onto the other one chooses it at the next due repeat.
            area.InterfaceRules = () => InterfaceRuleProfile.Original;
            due = (long)Time.GetTicksMsec() + 1000;
            area.PressAt(dollPoint); area.MoveAt(bagPoint);
            Require(area.HeroDoll, "a drag onto the other button chooses nothing by itself");
            area.PollHeld(due);
            Require(!area.HeroDoll && sounds.Count == 2, "the due repeat chooses the button dragged onto, with the press sound");
            area.MoveAt(dollPoint); area.PollHeld(due + 250);
            Require(!area.HeroDoll, "no repeat before 251 ms");
            area.PollHeld(due + 251);
            Require(area.HeroDoll && sounds.Count == 3, "and back at the next one");
            area.ReleaseAt(dollPoint); area.MoveAt(bagPoint); area.PollHeld(due + 2000);
            Require(area.HeroDoll && sounds.Count == 3, "the release ends the repeats, silently");
            // With the toggle set no cell of the hero's grid is hit.
            if (view.Grid.Count > 0)
            {
                area.PressAt(AreaInventoryGridArea.CellCentre(view.Grid[0].Slot));
                Require(area.Held is null, "no grid cell exists with the toggle set");
            }
            var worn = view.Doll.FirstOrDefault(slot => slot.Entity is not null);
            if (worn is not null)
            {
                var rect = AreaHeroDollToggle.SlotRects[worn.Slot];
                var centre = new Vector2(rect.X + rect.Width / 2, rect.Y + rect.Height / 2);
                area.PressAt(centre);
                if (picks) Require(area.Held is { Partner: false } held && held.Entity == worn.Entity && held.Worn == worn.Slot, "a press on the slot of a worn item lifts it with its slot");
                else Require(area.Held is null, "a press on the slot of a worn item lifts nothing in the See Contents window");
                area.ReleaseAt(centre);
                Require(area.Held is null, "a release on its own slot puts it back");
            }
            area.PressAt(bagPoint); area.ReleaseAt(bagPoint);
            Require(!area.HeroDoll, "the bag button clears the toggle");
            if (view.Grid.Count > 0 && picks)
            {
                area.PressAt(AreaInventoryGridArea.CellCentre(view.Grid[0].Slot));
                Require(area.Held is not null, "the grid is hit again with the toggle clear");
                area.ReleaseAt(AreaInventoryGridArea.CellCentre(view.Grid[0].Slot));
            }
            area.SetHeroDoll(true);
            area.ResetLoot();
            Require(!area.HeroDoll, "the open clears the toggle");
            return $"hero doll toggle shown, set, slot {(worn is null ? "-" : worn.Slot.ToString())}, cleared";
        }
        finally { area.InterfaceRules = inPlay; area.SoundRequested -= Heard; }
    }
}
