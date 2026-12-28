using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Data.Maps;
using Arcanum.Data.Messages;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// The opening shop trades under the player's difficulty and rule mode: a part of the synthetic main menu self-test, which stands in the character editor before and after it. The shop map, its merchant
// (one axe of worth 400 that the regeneration leaves, price multiplier 100) and the prototypes are invented.
public partial class ViewerToolsApp
{
    private void ShopSettingsForSelfTest()
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("AREA opening shop settings: " + why); }
        var (settings, rules, map, load, data) = (_gameSettings, _scene.ChosenRules, _shopMapForSelfTest, _shopMap, _barterData);
        var quotes = new Dictionary<GameDifficulty, (int Haggle, int Price)>();
        try
        {
            _shopMapForSelfTest = SyntheticShopMap; _shopMap = SyntheticShopMap();
            _barterData = (AreaBarterDataStatus.Ready, SyntheticShopData(), "synthetic");
            foreach (var mode in new[] { RuleMode.Steamwoven, RuleMode.Original })
                foreach (var (value, difficulty) in new[] { (0, GameDifficulty.Easy), (1, GameDifficulty.Normal), (2, GameDifficulty.Hard) })
                {
                    _gameSettings = settings with { Difficulty = value };
                    _scene.ChosenRules = rules.With(mode);
                    InventoryKey(Key.Enter);
                    Require(_mainMenu is { Window: AreaMenuWindow.Shop, Creation.Shop.Owner: not null } && BarterOpen && _barterInShop, $"[{mode} {difficulty}] the shop trades: {_mainMenu?.ShopNote}");
                    var owner = _mainMenu!.Creation!.Shop!.Owner!;
                    Require(owner.Difficulty == difficulty && owner.Rules.Mode == mode, $"the shop's session has {owner.Difficulty} and {owner.Rules.Mode}, the player set {difficulty} and {mode}");
                    var view = _barter!.View();
                    var quote = (view.Haggle, view.Wares.Single().Quote.Price);
                    if (!quotes.TryAdd(difficulty, quote)) Require(quotes[difficulty] == quote, $"[{mode} {difficulty}] the price does not follow the rule mode: {quote} and {quotes[difficulty]}");
                    _mainMenuPanel!.ShopPressForSelfTest(accept: false);
                    Require(_mainMenu.Window == AreaMenuWindow.CharacterEditor && !BarterOpen, $"[{mode} {difficulty}] Back returned to the editor");
                }
            var normal = quotes[GameDifficulty.Normal];
            Require(quotes[GameDifficulty.Easy].Haggle == normal.Haggle + normal.Haggle / 2 && quotes[GameDifficulty.Hard].Haggle == normal.Haggle - normal.Haggle / 4
                && quotes[GameDifficulty.Easy].Price < normal.Price && normal.Price < quotes[GameDifficulty.Hard].Price,
                "Easy asks less than Normal and Hard more: " + string.Join(", ", quotes));
            GD.Print("ARC-UI-6108 self-test PASS opening shop settings " + string.Join(", ", quotes));
        }
        finally { (_gameSettings, _scene.ChosenRules, _shopMapForSelfTest, _shopMap, _barterData) = (settings, rules, map, load, data); }
    }

    /// <summary>The stage menu's part on the installed shop map: a shop on Hard under the Original rules against the shop of the same hero on Normal (<paramref name="normal"/>).</summary>
    private static void RequireHardShop(Action<bool, string> require, GameSessionOwner owner, AreaBarterView normal, AreaBarterView hard)
    {
        require(owner.Difficulty == GameDifficulty.Hard && owner.Rules.Mode == RuleMode.Original, $"the shop has the player's settings: {owner.Difficulty} {owner.Rules.Mode}");
        require(hard.Haggle == normal.Haggle - normal.Haggle / 4 && hard.Haggle < normal.Haggle, $"Hard takes a quarter of the haggle: {normal.Haggle} and {hard.Haggle}");
        static Dictionary<int, int> Prices(AreaBarterView view) => view.Wares.Where(line => line.Quote.Refusal == Arcanum.Simulation.Items.TradeRefusal.None)
            .GroupBy(line => line.Kind.Prototype).ToDictionary(group => group.Key, group => group.Max(line => line.Quote.Price));
        var (before, after) = (Prices(normal), Prices(hard));
        var both = before.Keys.Intersect(after.Keys).ToArray();
        require(both.Length > 0 && both.All(ware => after[ware] >= before[ware]) && both.Any(ware => after[ware] > before[ware]), $"the wares of both shops ({both.Length}) cost more on Hard");
        var dearest = both.MaxBy(ware => before[ware]);
        GD.Print($"ARC-UI-6108 native-smoke opening shop settings PASS haggle {normal.Haggle} to {hard.Haggle}, wares in both {both.Length}, ware {dearest} costs {before[dearest]} on Normal and {after[dearest]} on Hard");
    }

    /// <summary>ARC_SHOP_SETTINGS_CAPTURE: a folder for two pictures of the open Hard shop with the pointer on its dearest ware (never in git): normal.png as at Normal difficulty, hard.png as the player set it.</summary>
    private async Task CaptureShopPricesAsync(GameSessionOwner owner)
    {
        if (System.Environment.GetEnvironmentVariable("ARC_SHOP_SETTINGS_CAPTURE") is not { Length: > 0 } folder) return;
        var ware = _barter!.View().Wares.Where(line => line.Quote.Refusal == Arcanum.Simulation.Items.TradeRefusal.None).MaxBy(line => line.Quote.Price)!.Entity;
        foreach (var (difficulty, name) in new[] { (GameDifficulty.Normal, "normal"), (GameDifficulty.Hard, "hard") })
        {
            owner.SelectDifficulty(difficulty);
            BarterPointerStill(null);
            BarterPointerStill(ware);
            for (var i = 0; i < 4; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            if (image.SavePng(System.IO.Path.Combine(folder, name + ".png")) != Error.Ok) throw new InvalidOperationException("AREA opening shop settings: the capture was not saved");
            GD.Print($"ARC-UI-6108 capture {name}: '{_barterText.Quote}'");
        }
        BarterPointerStill(null);
    }

    private const int ShopAxe = 4040;

    private static AreaShopMapLoad SyntheticShopMap()
    {
        static AreaObjectRecord Row(int index, int type) => new(
            new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100), 0, type, 0, "p", "p", "r", "s", AreaScope.Core, null, 31, 25,
            Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], [], true, true, true);
        var (merchant, axe) = (Row(0, 16), Row(1, 5));
        static string Entity(AreaObjectRecord row) => "oid:" + row.Key.ObjectIdSha256;
        var inventory = new AreaInventoryMap(14, new SessionMapInventorySeed([new(Entity(merchant), SessionHolderKind.Npc, false, true, [], [Entity(axe)])],
                [new(Entity(axe), new(new(SessionItemType.Weapon, ShopAxe, 4200, 34200), 10, 0, 0, null, []), null)]),
            new[] { merchant, axe }.ToDictionary(Entity), persistent: [Entity(axe)]);
        var npc = new CombatFields(CombatFieldOrigin.AreaObject, new CombatObjectFields(16, 17102, 0, 0, 0, 0, 0, 1, 2, 0, 4, [0, 0, 0, 0, 0], 0), null, null, null, null, null,
            new CombatCritterFields(0, 0, [.. Enumerable.Repeat(8, 8), .. new int[20]], new int[12], new int[4], new int[25], 0, 0, 0, 1, 0, 0),
            new CombatNpcFields(0, 0, 0, 0, 0, 0, 0, [new(0, 0), new(0, 0), new(0, 0), new(0, 0), new(0, 0)], RetailPriceMultiplier: 100));
        return AreaShopMap.From(new MapListEntry(5013, "ShopMap", new(31, 29)) { Type = MapListType.Shopping }, inventory, _ => npc);
    }

    private static AreaBarterData SyntheticShopData() => AreaBarterData.Create(MesFile.Parse("{1}{Smith: 1,1}"u8.ToArray()).File!, null, new Dictionary<int, CombatFields>
    {
        [ShopAxe] = new(CombatFieldOrigin.Prototype, new CombatObjectFields((int)SessionItemType.Weapon, ShopAxe, 0, 0, 0, 0, 0, 40, 0, 0, 4, [0, 0, 0, 0, 0], 0),
            new CombatItemFields(0, 10, 400, 0, 0, 0, 0, [], 0, 0, 0, 0), null, null, null, null, null, null),
    });
}
