using Arcanum.Data.Traversal;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-UI-038: the opening shop's merchant (window 15, ledger OS2, OS7). The original's new game runs on the map list's shopping map behind
// the menu and the shop's refresh opens barter with that map's first NPC. Steamwoven loads the shop map in the background once a run (from
// the new-character window on), and when the shop opens it makes the new character's session on the shop map's start as the start makes
// it (the window's choices and the editor's presses), opens the shop there (AreaShopSession) and shows the barter window above the shop.
// Accept starts the game on that session (best items, then the teleport to the start map, OS5); Back drops it with the kit. ARC-UI-069: the
// barter window shows the original look (ARC-UI-064) docked at the screen's (0, 41) between the shop's strips and art buttons (MW30).
public partial class TerrainViewerApp
{
    // ARC-UI-069: the shop map's inventory host and the shop session it serves (the barter window's original look and its items' art).
    private AreaInventoryHost? _shopInventoryHost;
    private GameSessionOwner? _shopInventorySession;

    // ARC-UI-1806: the script content the shop merchant's bet lines are read from (the generated dialog texts and its override dialog), opened at the first line (or at the first item-script run of the opening regeneration, ARC-SCRIPT-3242) and
    // owned by the shop (the game's conversation content is another, which the shop never releases); released when the shop's window ends.
    private AreaScriptContentLoad? _shopContent;

    private Arcanum.Data.Scripts.ScriptContent? ShopScriptContent()
    {
        // Only while the shop's window is open (or the shop is opening, whose regeneration may run an item script, ARC-SCRIPT-3242): a line asked after its end opens nothing.
        if (!_barterInShop && !_shopOpening || (_launchArguments ?? _arguments)?.ModulePath is not { } module) return null;
        if (_shopContent is null)
        {
            _shopContent = AreaContentRoot.OpenScripts(module);
            GD.Print($"ARC-UI-1806 shop script content status={_shopContent.Status} detail={_shopContent.Detail}");
        }
        return _shopContent.Content;
    }

    // ARC-SCRIPT-3242: set while OpenShopSession runs, so the regeneration's item scripts may open the shop's script content before the window shows.
    private bool _shopOpening;

    private void ReleaseShopContent() { _shopContent?.Content?.Dispose(); _shopContent = null; }

    // ARC-UI-3230: the item window's texts (intgame.mes) for the shop's hover, read once a module (the menu has not built the game bar that holds them).
    private AreaGameBarTexts? _shopItemTexts;
    private string? _shopItemTextsModule;

    private AreaGameBarTexts? ShopItemTexts()
    {
        var module = (_launchArguments ?? _arguments)?.ModulePath;
        if (SelfTestBootstrap || module is null) return null;
        if (_shopItemTexts is not null && _shopItemTextsModule == module) return _shopItemTexts;
        var found = AreaContentRoot.Discover(module);
        if (found.Status != AreaContentRootStatus.Ready) return null;
        var opened = Arcanum.Data.Content.ContentStack.OpenShared(found.Plan!);
        if (opened.Status != Arcanum.Data.Content.ContentStackStatus.Ready) return null;
        using var stack = opened.Stack!;
        (_shopItemTexts, _shopItemTextsModule) = (AreaGameBarTexts.Load(stack), module);
        return _shopItemTexts;
    }

    /// <summary>ARC-UI-3230 (ledger MW32 F1): the pointer resting on an item of the opening shop's barter window writes the item window (icon, name, lines) to the
    /// menu's bottom message window, as the in-game barter's still-pointer handler does (the shop is the same inventory window in barter mode 1). Leaving an item
    /// posts and clears nothing, so the text stays. Known gap: the item's examine script is not run (the shop has no running area to host it).</summary>
    // Exe: 0x545E80 opens the shop as the inventory in mode 1; 0x573C74 describes the item (0x57CCF0, 0x553BE0 to 0x554F10); 0x573850 never calls 0x550720.
    private void ShopDescribeItem(string item)
    {
        if (DescribeInShop(item) is not { } described || _mainMenuPanel is not { MessageWindowShownForSelfTest: true } panel || !panel.MessageLog.ShowItem(AreaHoverDescriptions.ItemWindow(described))) return;
        panel.RenderMessageWindow();
    }

    private AreaItemDescription? DescribeInShop(string item)
    {
        if (_shopInventorySession is not { } session || _shopInventoryHost is not { } host) return null;
        var kind = InventoryItemKind(session, item) ?? session.QueryPrototypeItemKind(item);
        var row = host.KnownRow(item);
        if (kind is null && row is null) return null;
        var catalog = _hoverNames?.Catalog;
        var fallback = row is not null ? host.Name(item, catalog) : AreaInventoryHost.KindName(kind!.Value, catalog);
        var window = session.QueryItemViewer() is { } viewer && ShopItemTexts() is { } texts
            ? new AreaItemWindowContext(viewer, texts, session, item) { GoldCoins = _barterPanel?.ArtView?.LootGrid.FirstOrDefault(entry => entry.Entity == item)?.Quantity } : null;
        return InventoryItemIcons()?.Describe(kind ?? default, row, session.QueryItemIdentified(item), catalog, fallback, window)
            ?? new AreaItemDescription(null, fallback, AreaMessageColour.White);
    }

    private Task<AreaShopMapLoad>? _shopMapTask;
    private protected string? _shopMapModule;
    private protected AreaShopMapLoad? _shopMap;
    // Self-test seam: the shop map a synthetic menu test gives instead of loading one.
    private protected Func<AreaShopMapLoad>? _shopMapForSelfTest;

    /// <summary>Starts loading the launch module's shop map once (a later call for the same module keeps the load or its result).</summary>
    private void BeginShopMapLoad()
    {
        if (_shopMapForSelfTest is { } fixture) { _shopMap ??= fixture(); return; }
        if ((_launchArguments ?? _arguments) is not { } launch) return;
        if (_shopMapModule == launch.ModulePath && (_shopMapTask is not null || _shopMap is not null)) return;
        _shopMapModule = launch.ModulePath; _shopMap = null; _shopMapTask = null;
        _shopMapTask = Task.Run(() => AreaShopMap.Load(launch));
    }

    private AreaShopMapLoad? AdoptShopMap()
    {
        if (_shopMap is null && _shopMapTask is { IsCompleted: true } task)
        {
            _shopMap = task.IsCompletedSuccessfully ? task.Result
                : new(AreaShopMapStatus.Failed, null, "the load threw " + (task.Exception?.GetBaseException().GetType().Name ?? "cancelled"));
            _shopMapTask = null;
            GD.Print($"ARC-UI-038 shop map status={_shopMap.Status} detail={_shopMap.Detail}");
        }
        return _shopMap;
    }

    /// <summary>Per frame while the menu shows the opening shop waiting for its merchant: once the shop map and the barter data are loaded
    /// the shop's session opens and the barter window shows; a module without a shop map or a shop map without an NPC starts the game at
    /// once, as the original (OS2); a shop the project cannot open is the kit alone, with the reason in the window's note.</summary>
    private void SyncShopBarter()
    {
        if (_mainMenu is not { Window: AreaMenuWindow.Shop, QuitPending: false, ShopNote: AreaMainMenu.ShopLoading, Creation: { Kit: { } kit, Shop: null } creation } menu
            || !MainMenuOpen) return;
        if (AdoptShopMap() is not { } load) { BeginShopMapLoad(); return; }
        if (load.Status is AreaShopMapStatus.NoShopMap or AreaShopMapStatus.NoMerchant)
        {
            menu.ShopNote = null;
            GD.Print($"ARC-UI-038 shop starts the game at once: {load.Detail}");
            MainMenuCommand(() => new(AreaMenuCommandKind.StartNewCharacter));
            return;
        }
        string? why = null;
        if (load.Map is not { } map) why = load.Detail;
        else
        {
            AdoptBarterData();
            if (_barterData is null) { if (_barterDataTask is null && _arguments is { } arguments) BindAreaBarter(arguments); return; }
            if (_barterData is not { Data: { } data }) why = $"no barter data ({_barterData.Value.Status}: {_barterData.Value.Detail})";
            else if (OpenShopSession(creation, kit, map, data, out why) is { Owner: { } owner } shop)
            {
                creation.TakeShop(shop, kit);
                menu.ShopNote = null;
                GD.Print($"ARC-UI-038 shop barter open map={map.Name} runtime={map.RuntimeMap} merchant={map.Merchant} container={shop.Barter.Merchant.Container ?? "none"} "
                    + $"merchantRegen={shop.MerchantRegeneration.Regeneration?.Outcome} removed={shop.MerchantRegeneration.Regeneration?.Removed} "
                    + $"containerRegen={shop.ContainerRegeneration?.Regeneration?.Outcome.ToString() ?? "-"} created={shop.ContainerRegeneration?.Regeneration?.Created.Count ?? 0} "
                    + $"coins={shop.ContainerRegeneration?.Regeneration?.Coins ?? 0} moved={shop.Opened.Coins} identified={shop.Opened.Identified}");
                ShowBarterWindow(shop.Barter, owner, shop.Opened, shop: true);
            }
        }
        if (why is not null)
        {
            menu.ShopNote = AreaMainMenu.ShopUnavailable(why);
            GD.Print("ARC-UI-038 shop without its merchant: " + why);
        }
        RenderMainMenu();
    }

    /// <summary>The new character's session on the shop map's start, made as the start makes it (this scene's new-game recipe, the kit's
    /// hero, the window's choices and the editor's presses), with the shop opened on it; null with the reason (the session is disposed).</summary>
    private AreaShopSession? OpenShopSession(AreaNewCharacter creation, AreaOpeningKit kit, AreaShopMap map, AreaBarterData data, out string? why)
    {
        why = null;
        if (_newGameRecipe is not { } recipe) { why = "this scene has no new-game start to make the session from"; return null; }
        var hero = kit.Hero;
        var created = AreaTransitionCoordinator.CreateSession(recipe.Clock, Guid.NewGuid(), recipe.Module, new AreaStepCell(map.Start.X, map.Start.Y), map.RuntimeMap,
            hero, recipe.Reputations, NewSessionSeed(), NewSessionThrowsGamblingRoll());
        if (created.Owner is not { } owner) { why = $"the session was not created ({created.Failure})"; return null; }
        ApplySessionSettings(owner); // the shop trades under the player's difficulty (0x404590, ledger R6108-1) and rules
        if (creation.Apply(owner, hero.Effects ?? (_ => null)) is { } applied) { owner.Dispose(); why = applied; return null; }
        var catalog = _hoverNames?.Catalog;
        var names = new AreaInventoryHost([map.Inventory], prototypeFields: data.Prototype) { PortraitCatalogueSource = PortraitCatalogueNow };
        // ARC-UI-2283: the session knows its items' art sizes before the shop opens, so the merchant container's regeneration (0x463E20) lays the
        // created wares out by their inventory art (0x461780) and not as 1 x 1 cells drawn over each other; the shop's host rows name their art.
        (_shopInventoryHost, _shopInventorySession) = (names, owner);
        owner.AttachItemArtSizes((item, kind) => InventoryItemArtSize(owner, item, kind));
        // ARC-SCRIPT-3242: a created ware reads its prototype's script array (the get and insert-item points the regeneration runs), as the session does wherever the viewer builds one (ARC-DEV-099).
        owner.AttachItemScripts(prototype => PrototypeItems()?.Item(prototype)?.Scripts);
        AreaShopSession? shop;
        _shopOpening = true;
        try
        {
            shop = AreaShopSession.Open(owner, map, data,
                (item, kind) => map.Inventory.TryGetRow(item, out _) ? names.Name(item, catalog) : AreaInventoryHost.KindName(kind, catalog),
                AreaHoverIndex.Text(map.MerchantRow, catalog) ?? "merchant", out why, hero.Effects, ShopScriptContent,
                // ARC-SCRIPT-2811 (NM3): the bet lines' @npcname@ is the merchant's recognized description, the window's name its not-yet-met one.
                AreaDialogNames.NpcNameSource(() => _hoverNames?.Catalog));
        }
        finally { _shopOpening = false; }
        if (shop is null) { owner.Dispose(); ReleaseShopContent(); (_shopInventoryHost, _shopInventorySession) = (null, null); return null; }
        return shop;
    }

    /// <summary>ARC-UI-069: the opening shop's barter window in the original look: the shop session's hero and the merchant's shown object
    /// (its substitute container when it has one) from the shop map's host, with the kit's tables; null when the shop's session is gone.</summary>
    private (AreaInventoryView Inventory, AreaBarterFrame Frame)? ShopBarterArt(AreaBarterView view)
    {
        if (_mainMenu?.Creation is not { Shop: { Owner: { } owner } shop, Kit: { Hero: var hero } } || _shopInventoryHost is not { } host
            || !ReferenceEquals(_shopInventorySession, owner) || !ReferenceEquals(_barterSession, owner)) return null;
        var merchant = view.Merchant;
        var map = shop.Map.RuntimeMap;
        var inventory = host.View(owner, _hoverNames?.Catalog, map, merchant.Container ?? merchant.Entity, hero.KitHealing, hero.KitLockpicks,
            hero.KitDurability, hero.KitWear, hero.KitUse) with { HolderImage = host.HolderImage(map, merchant.Entity), HolderPortrait = host.HolderPortrait(owner, map, merchant.Entity) };
        // ARC-UI-1917: the merchant's doll view, from the merchant's own view when a substitute container is the shown grid (the shop map has no combat host: no ratings).
        if (merchant.Container is not null)
            inventory = WithMerchantDoll(inventory, host.View(owner, _hoverNames?.Catalog, map, merchant.Entity, hero.KitHealing, hero.KitLockpicks, hero.KitDurability, hero.KitWear, hero.KitUse));
        var frame = new AreaBarterFrame(AreaBarterArtLayout.Background(merchant.Follower, owner.QueryParty().Followers.Count), merchant.Name, _barterText.Quote);
        return (inventory, frame);
    }

    /// <summary>The hero's doll of the shop's session, with the kit's wear facts; null for any other session.</summary>
    private protected AreaHeroDoll? ShopHeroDoll(GameSessionOwner session) =>
        _mainMenu?.Creation is { Shop: { } shop, Kit: { } kit } && ReferenceEquals(shop.Owner, session) ? shop.HeroDoll(kit.Hero.KitWear, CritterArtFileExists) : null;

    /// <summary>ARC-UI-069: the opening shop's window is drawn in its art: its barter window is open in the original look.</summary>
    private bool ShopArtShown => ShopBarterActive && _barterPanel is { IsOpen: true, ArtMode: true };

    /// <summary>Whether the open barter window is the opening shop's and its session is still the shop's.</summary>
    private bool ShopBarterActive => _barterInShop && _mainMenu is { Window: AreaMenuWindow.Shop, QuitPending: false } menu && MainMenuOpen
        && menu.Creation?.Shop?.Owner is { } owner && ReferenceEquals(owner, _barterSession);
}
