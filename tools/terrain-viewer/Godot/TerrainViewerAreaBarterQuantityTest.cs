using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Data.Messages;
using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Items;
using Arcanum.World;
using Arcanum.World.Tests;
using Godot;
using System.Reflection;

namespace Arcanum.TerrainViewer;

// ARC-UI-3343 (ledger QW1–QW6): the barter window asks the quantity of an ammunition stack of more than one unit in both directions, in the production app over the synthetic AREA owner:
// a buy and a sale open the quantity window (interface mode 13) over the barter window, Accept trades the count shown at its price, Cancel and a count of 0 move nothing, a stack of one unit
// trades at once, and the frame does nothing while the question is up.
public static partial class TerrainViewerSelfTest
{
    private static async Task AssertAreaBarterQuantityAsync(Node host)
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
            summary = await app.AreaBarterQuantityForSelfTestAsync();
        }
        finally
        {
            app.ClearSyntheticForSelfTest();
            viewport.Free();
        }
        GD.Print($"ARC-UI-3343 self-test PASS synthetic barter quantity ({summary})");
    }
}

public partial class ViewerToolsApp
{
    internal async Task<string> AreaBarterQuantityForSelfTestAsync()
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-UI-3343 barter quantity: " + why); }
        if (!SelfTestBootstrap || _readyArea is null || _areaSession is null) throw new InvalidOperationException("AREA_BARTER_READY_REQUIRED");
        var simulatedFocus = _worldFocusSimulationForSelfTest;
        _worldFocusSimulationForSelfTest = true; _worldFocused = true;
        try
        {
            const int Sword = 4030, Axe = 4040, Bolts = 7059;
            var session = _areaSession;
            var hero = new SessionHeroDefinition(16089, CharacterRace.HalfElf, CharacterGender.Male, [8, 8, 8, 8, 8, 8, 8, 8, 0, 0], 1, 5, 0,
                null, null, 1000, [new SessionHeroKitItem(new(SessionItemType.Weapon, Sword, 4100, 34100))]);
            var actor = session.QueryActor();
            var created = AreaTransitionCoordinator.CreateSession(session.QueryClockSnapshot().ProfileBinding, Guid.NewGuid(), Guid.NewGuid(),
                new(actor.Cell.X, actor.Cell.Y), actor.Map.RuntimeMap,
                new AreaHeroLoad(AreaHeroStatus.Ready, AreaStartingHero.Find("half-elf-male")!, hero, 2352, 0, null, "synthetic"));
            var owner = created.Owner ?? throw new InvalidOperationException("ARC-UI-3343 barter quantity: session " + created.Failure);
            ReplaceAreaSession(owner, AreaRuntimes(), actor.Map.RuntimeMap, _conversationHost?.Rebind(owner));
            SessionItemFacts Facts(SessionItemType type, int prototype, int location = 0, int? quantity = null) => new(new(type, prototype, 4200, 34200), 1, 0, location, quantity, []);
            var seed = new SessionMapInventorySeed([new("merchant", SessionHolderKind.Npc, false, false, [], ["axe", "bolts", "coins"])],
                [new("axe", Facts(SessionItemType.Weapon, Axe), null), new("bolts", Facts(SessionItemType.Ammo, Bolts, quantity: 20) with { AmmoType = 1 }, null),
                 new("coins", Facts(SessionItemType.Gold, AreaBarterData.GoldPrototype, quantity: 500), null)]);
            Require(owner.AttachMapInventory(actor.Map, seed).Failure == GameSessionFailure.None, "the merchant's seed attached");
            static CombatFields Fields(SessionItemType type, int prototype, int worth) =>
                new(CombatFieldOrigin.Prototype, new CombatObjectFields((int)type, prototype, 0, 0, 0, 0, 0, 1, 0, 0, 4, [0, 0, 0, 0, 0], 0),
                    new CombatItemFields(0, 1, worth, 0, 0, 0, 0, [], 0, 0, 0, 0), null, null, null, null, null, null);
            static MesFile Mes(string text) => MesFile.Parse(System.Text.Encoding.ASCII.GetBytes(text)).File!;
            // The set buys the bolts' basic number (the prototype less 20, 0x575360).
            var data = AreaBarterData.Create(Mes("{1}{Smith: 1,1}{2}{End: 1,1}"), Mes("{1}{4010 4020 7039}"),
                new Dictionary<int, CombatFields> { [Sword] = Fields(SessionItemType.Weapon, Sword, 100), [Axe] = Fields(SessionItemType.Weapon, Axe, 400), [Bolts] = Fields(SessionItemType.Ammo, Bolts, 10) });
            var merchant = new AreaBarterMerchant("merchant", "Smith", 100, false, false, data.BuyList(1), false);
            AreaBarter Model(GameSessionOwner on) => new(on, _inventoryHost ?? new AreaInventoryHost([]), data, merchant, () => 50, _ => true, (entity, _) => entity);
            int MerchantBolts() => owner.QueryNpcHolder("merchant")!.Value.Holder.Items.Where(item => item.Entity == "bolts").Sum(item => item.Facts.Quantity ?? 0);
            var barter = Model(owner);
            OpenBarterWindow(barter);
            var panel = _barterPanel!;
            var unit = panel.View!.Wares.Single(line => line.Entity == "bolts").Quote.Price;
            var gold = owner.QueryGold();
            Require(unit > 0 && gold == 1000 && MerchantBolts() == 20, "the stack is for sale");

            // A right release asks the receiver before the question (R6261-4): a stack without room stays, unasked and unpaid.
            void RefusedRightRelease(AreaInventoryDropKind kind, string item, string large, int rows, Func<object?> units)
            {
                var (coins, held, revision, quote) = (owner.QueryGold(), units(), owner.Version, _barterText.Quote);
                owner.AttachItemArtSizes((entity, _) => entity == large ? (320u, (uint)rows * 32u) : null);
                BarterDrop(new(kind, new(item, null, 0)));
                owner.AttachItemArtSizes((entity, placed) => InventoryItemArtSize(owner, entity, placed));
                Require(!panel.Asking && Equals(units(), held) && owner.QueryGold() == coins && owner.Version == revision && _barterText.Quote == quote && _barterText.Message.StartsWith("refused:", StringComparison.Ordinal),
                    $"a right-released {item} without room stays: {_barterText.Message}, quote {_barterText.Quote}, revision {owner.Version.Revision}");
            }
            RefusedRightRelease(AreaInventoryDropKind.Buy, "bolts", "bolts", InventoryGridRules.CritterRows + 1, () => MerchantBolts());
            RefusedRightRelease(AreaInventoryDropKind.Sell, owner.QueryHeroKit().Single().Entity, "axe", InventoryGridRules.CritterRows, () => owner.QueryHeroKit().Count);

            // Buy: the press asks (mode 13 over the barter window, count 0 of 20); nothing has moved; the frame and the buttons do nothing (QW6).
            panel.BuyButtonsForSelfTest().Single(button => button.Text.StartsWith("Buy: bolts", StringComparison.Ordinal)).EmitSignal(BaseButton.SignalName.Pressed);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(panel.Asking && panel.Quantity == new QuantityBar(0, 20) && _interfaceWindows.Stack.Contains(InterfaceMode.QuantityPicker) && BarterOpen, "a purchase of a stack asks: " + panel.MessageForSelfTest());
            Require(owner.QueryGold() == gold && MerchantBolts() == 20 && ReferenceEquals(AskingQuantityHostForSelfTest, panel), "nothing moved while it asks");
            Require(panel._area.HiddenEntity == "bolts", "the requested stack is not drawn on its grid while it asks (QW2)");
            Require(panel.BuyButtonsForSelfTest().All(button => button.Disabled) && panel.SellButtonsForSelfTest().All(button => button.Disabled), "the lines do nothing while it asks");

            // Accept with 3 units: three at the unit price; the rest stays with the merchant.
            for (var i = 0; i < 3; i++) panel.PressQuantity(QuantityAction.Up);
            Require(panel.Quantity == new QuantityBar(3, 20), "the count is 3");
            panel.AcceptQuantity();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(!panel.Asking && !_interfaceWindows.Stack.Contains(InterfaceMode.QuantityPicker) && BarterOpen, "Accept closed the question and kept the window");
            Require(owner.QueryGold() == gold - 3 * unit && MerchantBolts() == 17, $"three units bought for {3 * unit}: gold {owner.QueryGold()}, left {MerchantBolts()}");
            Require(panel.MessageForSelfTest().StartsWith("bought ", StringComparison.Ordinal) && panel.MessageForSelfTest().Contains($"for {3 * unit}", StringComparison.Ordinal), "the trade line: " + panel.MessageForSelfTest());

            // Cancel and a count of 0 move nothing.
            var afterBuy = owner.QueryGold();
            panel.BuyButtonsForSelfTest().Single(button => button.Text.StartsWith("Buy: bolts", StringComparison.Ordinal)).EmitSignal(BaseButton.SignalName.Pressed);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(panel.Quantity == new QuantityBar(0, 17), "asks again over the 17 left");
            panel.PressQuantity(QuantityAction.All);
            panel.CancelQuantity();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(!panel.Asking && owner.QueryGold() == afterBuy && MerchantBolts() == 17 && panel.MessageForSelfTest().StartsWith("nothing moved", StringComparison.Ordinal), "Cancel moved nothing: " + panel.MessageForSelfTest());
            panel.BuyButtonsForSelfTest().Single(button => button.Text.StartsWith("Buy: bolts", StringComparison.Ordinal)).EmitSignal(BaseButton.SignalName.Pressed);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            panel.AcceptQuantity();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(!panel.Asking && owner.QueryGold() == afterBuy && MerchantBolts() == 17, "a count of 0 moved nothing (QW5): " + panel.MessageForSelfTest());

            // The keys of the window (QW4): the keypad digit 2 and Enter buy two more; a main-row digit does nothing.
            panel.BuyButtonsForSelfTest().Single(button => button.Text.StartsWith("Buy: bolts", StringComparison.Ordinal)).EmitSignal(BaseButton.SignalName.Pressed);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            InventoryKey(Key.Key5);
            Require(panel.Quantity == new QuantityBar(0, 17), "a main-row digit does nothing");
            InventoryKey(Key.Kp2);
            Require(panel.Quantity == new QuantityBar(2, 17), "the keypad digit counts");
            InventoryKey(Key.Enter);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(!panel.Asking && panel._area.HiddenEntity is null && owner.QueryGold() == afterBuy - 2 * unit && MerchantBolts() == 15, "Enter accepted the count of the keys");
            afterBuy = owner.QueryGold();

            // Sell: the hero's stack of 5 asks too; 2 of them go to the merchant at the unit sale price.
            var heroStack = panel.View!.Hero.Single(line => line.Stack);
            Require(heroStack.Count == 5, "the hero holds the bought 5");
            var sellUnit = heroStack.Quote.Price;
            panel.SellButtonsForSelfTest().Single(button => button.Text.Contains("bolts", StringComparison.OrdinalIgnoreCase) || button.Text.Contains(heroStack.Entity, StringComparison.Ordinal)).EmitSignal(BaseButton.SignalName.Pressed);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(panel.Asking && panel.Quantity == new QuantityBar(0, 5), "a sale of a stack asks: " + panel.MessageForSelfTest());
            panel.PressQuantity(QuantityAction.Up); panel.PressQuantity(QuantityAction.Up);
            panel.AcceptQuantity();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(!panel.Asking && owner.QueryGold() == afterBuy + 2 * sellUnit && owner.QueryAmmo(heroStack.Entity)!.Value.Units == 3 && MerchantBolts() == 17,
                $"two units sold for {2 * sellUnit}: gold {owner.QueryGold()}, hero {owner.QueryAmmo(heroStack.Entity)?.Units}, merchant {MerchantBolts()}");

            panel.SellButtonsForSelfTest().Single(button => button.Text.Contains(heroStack.Entity, StringComparison.Ordinal) || button.Text.Contains("bolts", StringComparison.OrdinalIgnoreCase)).EmitSignal(BaseButton.SignalName.Pressed);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(panel.Quantity == new QuantityBar(0, 3), "asks over the 3 left");
            panel.PressQuantity(QuantityAction.Up); panel.PressQuantity(QuantityAction.Up);
            panel.AcceptQuantity();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            // The last unit is a stack of one: it trades at once, no question (QW1).
            var last = panel.View!.Hero.Single(line => line.Stack);
            Require(last.Count == 1, "one unit left");
            panel.SellButtonsForSelfTest().Single(button => button.Text.Contains(last.Entity, StringComparison.Ordinal) || button.Text.Contains("bolts", StringComparison.OrdinalIgnoreCase)).EmitSignal(BaseButton.SignalName.Pressed);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(!panel.Asking && MerchantBolts() == 20, "a single unit sold at once");
            EndBarter();
            var bets = await AreaBarterBetQuestionForSelfTestAsync(seed, data, merchant);
            return bets + $", asks both ways, Accept {3 * unit} then {2 * sellUnit}, Cancel and 0 move nothing, one unit at once";
        }
        finally
        {
            if (BarterOpen) EndBarter();
            _worldFocusSimulationForSelfTest = simulatedFocus;
        }
    }

    internal object? AskingQuantityHostForSelfTest => AskingQuantityHost;
}
