using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Data.Messages;
using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Reaction;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-UI-050: the barter window of the session's hero in crash-site-area (exterior, cave and map mode). A conversation reply `b:` ends
// the talk (the original's interface-mode change, ledger BT7) and the window opens with the speaker as merchant once nothing else
// owns input. Like the schematic window it is modal (gate closed, clock paused, a walk stopped); Escape, a controller cancel or the
// button closes it, and the talk does not resume. Trades run through the session (AreaBarter); a merchant's buy list, price multiplier
// and fence flag come from its stored fields and the module's inventory sources, loaded once per module in the background. ARC-UI-064:
// with the game's art the window draws the original barter window (docs/ui/original-windows.md, ledger BW1–BW5): the open centres the
// game view on the PC for the round view, a drag from the merchant's grid onto the hero's buys, one the other way sells, and a resting
// pointer puts the item's quote on the frame's quote line.
public partial class TerrainViewerApp
{
    /// <summary>The trade sound the original requests after every completed move (0x578EA0, SN31).</summary>
    private protected const int BarterTradeSound = ViewerSound.TradeSound;
    private protected AreaBarterPanel? _barterPanel;
    private protected AreaBarter? _barter;
    private protected GameSessionOwner? _barterSession;
    private (long Revision, GameRules? Rules) _barterShown = (-1, null); // the player's options change the prices without a revision
    private protected string? _barterStatus;
    private protected AreaBarterText _barterText = new();
    private Task<(AreaBarterDataStatus Status, AreaBarterData? Data, string Detail)>? _barterDataTask;
    private string? _barterDataModule;
    private protected (AreaBarterDataStatus Status, AreaBarterData? Data, string Detail)? _barterData;
    // The session and talk host whose b: reply asked for the window, and the merchant (entity, speaker); a replaced session drops it.
    private (ObjectMark Session, AreaConversationHost Host, string Entity, int Speaker)? _barterPending;
    // The trade sounds requested, newest last (the self-test reads them; the audio may be absent).
    private protected Queue<int> _barterSounds => _sound._tradeSounds;
    // ARC-UI-038: the window is the opening shop's (its session is the shop's, the menu owns the keys).
    private protected bool _barterInShop;
    private protected bool BarterOpen => WindowOpen(InterfaceMode.Barter);
    private bool BarterActive => _barterInShop ? ShopBarterActive : _areaSession is not null && _readyMode == TerrainViewerMode.Area;

    /// <summary>Starts loading the barter data for this module once; a reload, the cave or a map transfer reuses them.</summary>
    private void BindAreaBarter(TerrainViewerArguments arguments)
    {
        if (_barterDataModule == arguments.ModulePath) return;
        _barterDataModule = arguments.ModulePath; _barterData = null;
        var module = arguments.ModulePath;
        _barterDataTask = Task.Run(() => AreaBarterData.Load(module));
    }

    private protected void AdoptBarterData()
    {
        if (_barterData is not null || _barterDataTask is not { IsCompleted: true } task) return;
        _barterData = task.IsCompletedSuccessfully ? task.Result
            : (AreaBarterDataStatus.SourcesFailed, null, "load threw " + (task.Exception?.GetBaseException().GetType().Name ?? "cancelled"));
        _barterDataTask = null;
        GD.Print($"ARC-UI-050 barter data status={_barterData.Value.Status} detail={_barterData.Value.Detail}");
    }

    /// <summary>A `b:` reply ended the conversation (<see cref="Arcanum.Scripting.Dialog.DialogEndKind.BarterWindow"/>): the window opens
    /// with the speaker as merchant once nothing else owns input.</summary>
    private protected void QueueDialogBarter(AreaConversationHost host, (string Entity, int Speaker) merchant)
    {
        GD.Print($"ARC-UI-050 dialog barter merchant={merchant.Entity}");
        _barterPending = (ObjectMark.Of(_areaSession!), host, merchant.Entity, merchant.Speaker);
    }

    private protected void TakeDialogBarter()
    {
        if (_barterPending is not { } pending) return;
        if (!ReferenceEquals(pending.Session, ObjectMark.Of(_areaSession)) || !BarterActive) { _barterPending = null; return; }
        if (BarterOpen || WorldModal) return;
        AdoptBarterData();
        if (_barterData is null) { _barterStatus = "barter data loading"; return; }
        _barterPending = null;
        OpenBarter(pending.Host, pending.Entity, pending.Speaker);
    }

    /// <summary>ARC-DEV-297 (NR2): the hero's recognition of an NPC for the names the windows show (the hover's rule, read from the live session).</summary>
    private CritterRecognition WindowRecognition(AreaObjectRecord row) =>
        AreaHoverIndex.RecognitionFrom(row, entity => _areaSession?.QueryReactionRecord(entity));

    private void OpenBarter(AreaConversationHost host, string entity, int speaker)
    {
        var (barter, refusal) = BarterModel(host, entity, speaker, substitute: true, "ARC-UI-050 barter");
        if (barter is null) { _barterStatus = refusal; RefreshAreaStatus(); return; }
        OpenBarterWindow(barter);
    }

    /// <summary>The barter model of a speaker over the area session (the window's, and ARC-UI-1731 the item identify and repair windows' item
    /// facts); null with the reason when the open is refused. With <paramref name="substitute"/> the merchant's substitute container is found
    /// (ARC-WORLD-090, BT4), which only the barter window shows.</summary>
    private protected (AreaBarter? Barter, string? Refusal) BarterModel(AreaConversationHost host, string entity, int speaker, bool substitute, string tag)
    {
        var session = _areaSession!;
        (AreaBarter?, string?) Refuse(string why) { GD.Print($"{tag} refused: {why}"); return (null, why); }
        if (!AreaBarter.HeroCanTrade(session)) return Refuse("no living hero");
        if (_barterData is not { Data: { } data }) return Refuse($"no barter data ({_barterData?.Status}: {_barterData?.Detail})");
        if (speaker < 0 || speaker >= host.Speakers.Count || CombatFieldReader.Read(host.Speakers[speaker].Row).Fields is not { } fields) return Refuse("no data of the merchant");
        // ARC-DEV-297 (NR2): the window's name is the examine rule for the PC (0x441B60 at the open): the merchant's own description once it remembers the hero.
        var name = AreaHoverIndex.Text(host.Speakers[speaker].Row, _hoverNames?.Catalog, WindowRecognition(host.Speakers[speaker].Row)) ?? "merchant";
        if (AreaBarterMerchant.From(entity, name, fields, data, session) is not { } merchant) return Refuse("the speaker is not an NPC");
        var inventory = _inventoryHost ?? new AreaInventoryHost([]);
        // ARC-WORLD-090: the substitute container of a merchant without a leader within 20 tiles of where it stands now (BT4, ARC-WORLD-2245: the live cell, as the talk reach's).
        if (substitute)
            merchant = merchant.WithSubstitute(inventory.Substitute(session, entity), host.Speakers[speaker], SpeakerCell, data);
        var state = host.State;
        return (new AreaBarter(session, inventory, data, merchant, () => state.Reaction(speaker),
            delta => session.AdjustReaction(session.Version, entity, state.NpcFactsFor(speaker), state.PcFactsFor(speaker), delta).Disposition == GameSessionDisposition.Changed,
            (item, kind) => inventory.KnownRow(item) is not null ? inventory.Name(item, _hoverNames?.Catalog) : AreaInventoryHost.KindName(kind, _hoverNames?.Catalog),
            // ARC-UI-1740: the merchant's Gambling skill from its sheet, and its generated lines for the bet (the gate's refusals, the confirm, the won and lost lines).
            merchantGambling: () => AreaFollowerSheet(entity) is { } sheet ? session.QueryNpcSkills(sheet.Loaded, sheet.Modifiers)[Arcanum.Simulation.Skills.Skill.Gambling] : null,
            npcLine: category => host.PickLine(host.Speakers[speaker], new(GamblingRules.LineRange(category).First, GamblingRules.LineRange(category).Last)))
        {
            Lines = new((first, last) => host.PickLine(host.Speakers[speaker], new(first, last)), group => host.PickClassLine(host.Speakers[speaker], group),
                () => DialogStartCanSpeak(host.Speakers[speaker]) == CanSpeakRules.Free),
        }, null);
    }

    /// <summary>Shows the window over the area session for <paramref name="barter"/> (the dialog path above, or a self-test's model), after
    /// the open's session part (ARC-WORLD-090: the container's coins, the identification); a refused open shows no window.</summary>
    private protected void OpenBarterWindow(AreaBarter barter)
    {
        // Before the session part of the open moves anything: another window on the stack refuses it.
        if (!WindowCanOpen(InterfaceMode.Barter)) return;
        var opened = barter.Open();
        // ARC-WORLD-090: a substitute container an attack broke is gone (0x45F650 finds no object): the merchant trades from its own list.
        if (opened is { Disposition: GameSessionDisposition.Rejected, Failure: GameSessionFailure.UnknownHolder } && barter.Merchant.Container is not null)
        {
            barter = barter.WithoutContainer();
            opened = barter.Open();
        }
        if (opened.Disposition == GameSessionDisposition.Rejected)
        {
            _barterStatus = "open refused: " + opened.Failure;
            GD.Print($"ARC-UI-050 barter refused: open {opened.Failure}");
            RefreshAreaStatus();
            return;
        }
        // ARC-WORLD-096: the open schedules the shown object's restock: the substitute container, else the merchant (0x573042, RK9).
        ScheduleRestock(barter.Merchant.Container ?? barter.Merchant.Entity, "barter");
        ShowBarterWindow(barter, _areaSession!, opened, shop: false);
    }

    /// <summary>The window over <paramref name="session"/> for <paramref name="barter"/> after its open (<paramref name="opened"/>).
    /// ARC-UI-038: <paramref name="shop"/>, the opening shop's: the window sits above the shop's buttons, which stay the menu's, and has no
    /// Close of its own (the shop's Back closes it, OS1).</summary>
    private void ShowBarterWindow(AreaBarter barter, GameSessionOwner session, SessionBarterOpenResult opened, bool shop)
    {
        if (!WindowCanOpen(InterfaceMode.Barter)) return;
        var merchant = barter.Merchant;
        _barter = barter;
        if (_barterPanel is null)
        {
            _barterPanel = new AreaBarterPanel(); AddChild(_barterPanel); _barterPanel.DiagnosticSwitch = DebugMode;
            _barterPanel.CloseRequested += CloseBarterByPlayer;
            _barterPanel.QuantityAccepted += AcceptQuantity;
            _barterPanel.QuantityCancelled += CancelQuantity;
            _barterPanel.SellRequested += SellToMerchant;
            _barterPanel.BuyRequested += BuyFromMerchant;
            _barterPanel.DropRequested += drop => _sound.Release(drop, BarterDrop);
            _sound.SoundItemsOf(_barterPanel._area, item => _barterSession is { } session ? (InventoryItemKind(session, item) ?? session.QueryPrototypeItemKind(item))?.Prototype : null);
            _barterPanel.GambleEntered += BarterGambleEntered;
            _barterPanel.PointerStill += BarterPointerStill;
            _barterPanel.ArrangeRequested += BarterArrange;
            _barterPanel.StatRequested += ShowStatLines;
            _barterPanel.CycleRequested += BarterCycle;
            _barterPanel.InterfaceRules = () => _areaSession?.Rules.Interface;
            _barterPanel.SoundRequested += id => PlayInterfaceSound(id, "barter arrange button");
            _barterPanel.HolderView = InventoryHolderView;
            _barterPanel.PortraitTextures = HolderPortraitTexture;
        }
        // A quick key held across the window must not act on its release afterwards (its press predates the window).
        QuarantineWorld(); _quickKeys.Reset();
        _barterText = new(); _barterStatus = null; _barterSession = session; _barterInShop = shop;
        // ARC-SCRIPT-2855: a line the merchant's container piles' insert-item scripts printed at the open.
        PostBarterLines(opened.Messages);
        // ARC-DEV-339: the arrange button's layout flag is cleared at every open (ledger IW37).
        _arrangeLayout = InventoryArrangeLayout.Horizontal;
        _barterPanel.Docked = shop;
        SyncShopKit();
        _mainMenuPanel?.SetDockedBelow(shop);
        // ARC-UI-064: the window in the world shows the original look when the game's art read; the open centres the game view on the PC
        // (0x5732D5 → 0x4B8CE0, IW33) at the current zoom, as the inventory window's. ARC-UI-069: the opening shop's docked window too (with
        // the main menu up the view is not centred, IW33), when the shop's own strips and buttons can be drawn around it; else both stay
        // diagnostic (the docked diagnostic window keeps room for the shop's panel below it).
        _barterPanel.SetArtLook(!shop || _mainMenuPanel?.ShopArtSet == true ? InventoryArtLook() : null);
        if (!shop) CentreGameViewOnHolder();
        var view = _barter.View();
        var art = BarterArt(view);
        if (!OpenWindowMode(InterfaceMode.Barter, () => _barterPanel!.Open(view, null, art), () => _barterPanel!.CloseView()))
        {
            _barter = null; _barterSession = null; _barterInShop = false; _barterPanel.Docked = false; _mainMenuPanel?.SetDockedBelow(false);
            return;
        }
        ClearItemStolenAtOpen();
        _barterShown = (session.Version.Revision, session.Rules);
        GD.Print($"ARC-UI-050 barter open merchant={merchant.Entity} follower={merchant.Follower} multiplier={merchant.Multiplier} buys={merchant.BuyList.Status} fence={merchant.Fence} script={merchant.BuyScript} hero={view.Hero.Count} wares={view.Wares.Count} gold={view.HeroGold}/{view.MerchantGold} haggle={view.Haggle} reaction={view.Reaction}");
        GD.Print($"ARC-WORLD-090 barter stock container={merchant.Container ?? "none"} containerBuys={merchant.ContainerBuyList?.Status.ToString() ?? "-"} movedCoins={opened.Coins} movedPiles={opened.Piles} identified={opened.Identified}");
        RefreshReadyStatus();
    }

    /// <summary>
    /// ARC-UI-3041 (census M09, M10): the kit's body of the opening shop or the creation editor (the strips view of the main menu draws it) tells the window over it to skip exactly its own backdrop: the shop's docked barter frame (no background art of
    /// its own, the kit's doll view and doll cover) and the editor's sheet (no art 22, its stand-ins and stat names instead); with no kit body both draw their own art as before. Called when the kit's body changes and when either window comes up.
    /// </summary>
    private void SyncShopKit()
    {
        if (_mainMenuPanel is not { } panel) return;
        var window = panel.ShopKitWindow;
        if (_barterPanel is { } barter && GodotObject.IsInstanceValid(barter))
            barter.SetShopKitBackdrop(window is SteamwovenKitWindow.Barter or SteamwovenKitWindow.BarterFollower ? panel.ShopKitBackdrop ?? new AreaKitBackdrop(null, null) : null);
        if (_editorPanel is { } editor && GodotObject.IsInstanceValid(editor)) editor.SetKitBody(window == SteamwovenKitWindow.Character, panel.ShopKitLensRing, panel.ShopKitLensCentre);
    }

    private void SellToMerchant(string entity) => Trade(entity, sell: true);

    private protected void BuyFromMerchant(string entity) => Trade(entity, sell: false);

    private bool Trade(string entity, bool sell, int? units = null, bool rightRelease = false, int? cell = null)
    {
        if (!BarterOpen || _barter is null || !BarterActive) return false;
        // A right release asks the receiver before the quote, the price and the quantity question (R6261-4).
        if (rightRelease && _barter.RefusedBeforeLift(entity, sell) is { } refused)
        {
            GD.Print($"ARC-UI-050 barter {(sell ? "sell" : "buy")} item={entity} moved=False before-lift failure={refused.Result.Failure} verdict={refused.Result.Verdict}");
            _sound.MoveAnswered(entity, refused.Result); _heroItems.Answers.Note(refused.Result);
            return ShowTrade(refused);
        }
        // ARC-UI-3343 (QW1): an ammunition stack, or a companion's window's coins, of more than one unit asks how many move, in both directions of the barter.
        if (units is null && AskBarterQuantity(entity, sell)) return false;
        var trade = sell ? _barter.Sell(entity, units, cell) : _barter.Buy(entity, units);
        GD.Print($"ARC-UI-050 barter {(sell ? "sell" : "buy")} item={entity} moved={trade.Moved} count={trade.Count} total={trade.Total} reaction={trade.ReactionChange} failure={trade.Result.Failure} text={trade.Text}");
        _sound.MoveAnswered(entity, trade.Result); _heroItems.Answers.Note(trade.Result);
        return ShowTrade(trade);
    }

    /// <summary>A trade's outcome on screen: the texts, the item scripts' lines, the trade sound of a move and the window's new lists.</summary>
    private protected bool ShowTrade(AreaBarterTrade trade)
    {
        _barterText.Take(trade);
        PostBarterLines(trade.Printed);
        if (trade.Moved) _sound.PlayTradeSound();
        SyncAreaBarter(force: true);
        return trade.Moved;
    }

    // The message window under the barter window: the game bar's, or the menu's in the opening shop.
    private void PostBarterLines(IReadOnlyList<SessionScriptMessage> lines)
    {
        if (!_barterInShop) PostScriptLines(lines);
        else foreach (var entry in AreaScriptMessages.ShopEntries(_barterSession!, lines, () => LevelTexts(TimeSpan.FromSeconds(1)))) MenuPost(entry, "trade line");
    }

    /// <summary>
    /// ARC-UI-3343 (ledger QW1, QW2): the cross-holder move of a barter stores the request and reads the quantity: a stack of one unit trades at once, any other stack, ammunition or a companion's or the hero's coins, asks (the
    /// loot window's whole-stack rule does not apply to a barter, so both directions ask). Opens the quantity window (interface mode 13, bar mode 9) over the barter window and returns true; false
    /// when the line is no stack of more than one unit (the trade goes on at once) or the question could not open (nothing moves, the window says so).
    /// </summary>
    private bool AskBarterQuantity(string entity, bool sell)
    {
        if (_barterPanel is null || _barter is null) return false;
        var view = _barter.View();
        var line = _barter.Offered(view, entity, sell);
        if (line is not { Stack: true } || !_barter.CanTrade(view, line, sell) || QuantityBar.Ask((int)line.Kind.Type, line.Count, takenFromLoot: false, takeAll: false) is not null) return false;
        if (_barter.QuoteDrop(view, entity) is { } quote) { _barterText.Say(quote); _barterPanel.ShowQuote(quote); }
        AskBarterQuantity(line, sell, null);
        return true;
    }

    // The question itself, of a trade or of a bet.
    private void AskBarterQuantity(AreaBarterLine line, bool sell, AreaBarterStake? bet)
    {
        var name = line.Text.Replace($" ×{line.Count}", "");
        if (!OpenQuantityMode())
        {
            _barterText.Note($"not moved: the quantity window did not open for {name}");
            SyncAreaBarter(force: true);
            return;
        }
        _quantityMove = new AreaQuantityMove(line.Entity, name, null, line.Kind, line.Count) { BarterSell = sell, Bet = bet, AmmoType = _barterSession?.QueryAmmo(line.Entity)?.AmmoType };
        _barterText.Note($"how many of {name}? (0..{line.Count})");
        _barterPanel!.AskQuantity(name, line.Count, _barterText.Message, line.Entity);
        GD.Print($"ARC-UI-3343 quantity-ask item={line.Entity} kind={line.Kind.Type} units={line.Count} from=barter-{(bet is not null ? "bet" : sell ? "sell" : "buy")}");
        RefreshReadyStatus();
    }

    /// <summary>ARC-UI-3343 (QW4, QW5): the quantity window's Accept: the trade of the count shown; 0 moves nothing (the request returns before any move).</summary>
    private void FinishBarterQuantity(AreaQuantityMove move, bool sell, int count)
    {
        if (!BarterOpen || _barter is null || !BarterActive) return;
        GD.Print($"ARC-UI-3343 quantity-move item={move.Item} count={count} of={move.Units} from=barter-{(move.Bet is not null ? "bet" : sell ? "sell" : "buy")}");
        if (count == 0) { _barterText.Note($"nothing {((move.Bet, _barter.Merchant.Follower, sell) switch { (not null, _, _) => "staked", (_, true, true) => "given", (_, true, _) => "taken", (_, _, true) => "sold", _ => "bought" })}: 0 of {move.Name}"); SyncAreaBarter(force: true); }
        else if (move.Bet is { } bet) Gamble(move.Item, count, bet.Thrown);
        else Trade(move.Item, sell, count);
        RefreshReadyStatus();
    }

    /// <summary>ARC-UI-3343 (QW4): the quantity window's Cancel (or the window closing under it): nothing moves.</summary>
    private void CancelBarterQuantity(AreaQuantityMove move)
    {
        if (!BarterOpen || _barter is null || !BarterActive) return;
        _barterText.Note($"nothing moved: {move.Name} stays");
        GD.Print($"ARC-UI-3343 quantity-cancel item={move.Item}");
        SyncAreaBarter(force: true);
        RefreshReadyStatus();
    }

    // The player closed it (Escape, Cancel, the button); a teardown closes it the same way, silently (the original plays nothing).
    private protected void CloseBarterByPlayer() => EndBarter();

    // The two windows of trade, and the sheets that a barter opens.
    private void RetireBarterAndService()
    {
        EndBarter(); EndItemService(); _serviceStatus = null; _servicePending = null; _barterStatus = null; _barterPending = null; _npcSheetPending = null; _identifySheetPending = null;
    }

    private protected void EndBarter()
    {
        if (_barterPanel is null || !BarterOpen) return;
        GD.Print("ARC-UI-050 barter closed");
        CloseWindowMode(InterfaceMode.Barter); _barter = null; _barterSession = null; _barterShown = (-1, null);
        if (_barterInShop)
        {
            _barterInShop = false; _barterPanel.Docked = false; _mainMenuPanel?.SetDockedBelow(false);
            // ARC-UI-069: a session the start took is the game's now; its items' rows come from the game's maps (the art and sizes
            // read from the shop map's rows are read again).
            (_shopInventoryHost, _shopInventorySession) = (null, null);
            ReleaseShopContent();
            _inventoryItemPictures.Forget(); _inventoryItemSizeCache.Clear();
        }
        QuarantineWorld(); RefreshReadyStatus();
    }

    /// <summary>Per frame: a pending dialog open; while open, a changed session rebuilds the window and a replaced or inactive one
    /// (a quick load, a map change) or a dead hero closes it.</summary>
    private protected void SyncAreaBarter(bool force = false)
    {
        TakeDialogBarter();
        if (!BarterOpen) { AdoptBarterData(); return; }
        if (!BarterActive || !_barterInShop && !ReferenceEquals(_barterSession, _areaSession) || !AreaBarter.HeroCanTrade(_barterSession!) || !_barterInShop && _barter!.ShownRemoved(CurrentAreaMap)) { EndBarter(); return; }
        (long, GameRules?) now = (_barterSession!.Version.Revision, _barterSession.Rules);
        if (!force && now == _barterShown) return;
        _barterShown = now;
        var view = _barter!.View();
        _barterPanel!.Render(view, _barterText.Message, BarterArt(view));
    }

    /// <summary>ARC-UI-064: the original look's view of the window: the hero's side and the shown object's grid (its substitute container when
    /// it has one, BT4) from the inventory host, the merchant's image (0x553D10 with the merchant, not the container, BW2), the background
    /// by the follower rule, the merchant's name and the quote line. ARC-UI-069: in the opening shop the
    /// shop session's, from the shop map's host and the kit's tables. Null without the art.</summary>
    private (AreaInventoryView Inventory, AreaBarterFrame Frame)? BarterArt(AreaBarterView view)
    {
        if (_barterInShop)
        {
            // ARC-UI-3041: the shop's view draws the kit piece of this merchant's side (a follower's background art is its own piece).
            var shopArt = ShopBarterArt(view);
            _mainMenuPanel?.SetShopBarterBackground(shopArt?.Frame.Background ?? AreaBarterArtLayout.BarterArt);
            return shopArt;
        }
        if (_inventoryHost is null || _areaSession is not { } session || !ReferenceEquals(_barterSession, session)) return null;
        var merchant = view.Merchant;
        var inventory = WithMerchantDoll(InventoryView(merchant.Container ?? merchant.Entity) with { HolderImage = _inventoryHost.HolderImage(CurrentAreaMap, merchant.Entity), HolderPortrait = _inventoryHost.HolderPortrait(session, CurrentAreaMap, merchant.Entity) },
            merchant.Container is null ? null : InventoryView(merchant.Entity));
        var frame = new AreaBarterFrame(AreaBarterArtLayout.Background(merchant.Follower, session.QueryParty().Followers.Count), merchant.Name, _barterText.Quote);
        return (inventory, frame);
    }

    /// <summary>ARC-UI-1917 (IW29): the barter window's doll view shows the merchant's worn items and ratings (the window's redraw reads the merchant with the doll toggle set), even when the shown
    /// grid is its substitute container's: then the merchant's own view (<paramref name="merchantBody"/>) gives them; without one the shown view is the merchant's.</summary>
    internal static AreaInventoryView WithMerchantDoll(AreaInventoryView shown, AreaInventoryView? merchantBody) =>
        merchantBody is null ? shown : shown with { BodyDoll = merchantBody.BodyDoll, BodyRatings = merchantBody.BodyRatings };

    /// <summary>
    /// ARC-UI-1120 (BW6, 0x574FD0): a cycle button of a follower's window was released: the window switches to the previous (<paramref name="direction"/> 0)
    /// or next (1) follower of the PC's follower list, wrapping, skipping the ones that cannot be talked to (<see cref="BarterCycleAccepts"/>); the
    /// window closes and the other follower's opens through the pending open the dialog's <c>b:</c> reply uses, so the next frame shows it. No other
    /// acceptable follower leaves the window as it is.
    /// </summary>
    private void BarterCycle(int direction)
    {
        if (!BarterOpen || _barter is not { Merchant.Follower: true } barter || !BarterActive || _barterInShop || _barterSession is not { } session || _conversationHost is not { } host) return;
        AdmitCompanionSpeakers();
        var followers = session.QueryParty().Followers.Select(follower => follower.Entity).ToList();
        var chosen = AreaBarterCycle.Step(followers, barter.Merchant.Entity, direction == 1, entity => BarterCycleSpeaker(host, session, entity) is not null);
        GD.Print($"ARC-UI-1120 barter cycle direction={direction} from={barter.Merchant.Entity} to={chosen ?? "-"} followers={followers.Count}");
        if (chosen is null || BarterCycleSpeaker(host, session, chosen) is not { } speaker) return;
        EndBarter();
        _barterPending = (ObjectMark.Of(session), host, chosen, speaker.Index);
    }

    /// <summary>ARC-UI-1120 (0x575080): the speaker of a follower the cycle may switch to, or null. The original asks the can-speak test (0x4AD800; its
    /// head is <see cref="CanSpeakRules.Head"/>, its tail is not modelled), then refuses the critter flags 0x20000008 and accepts a critter whose spell
    /// flags do not carry bit 0x4000 (summoned); the viewer also asks that the follower is a speaker standing in the world (<see cref="SpeakerPresent"/>).</summary>
    private AreaSpeaker? BarterCycleSpeaker(AreaConversationHost host, GameSessionOwner session, string entity)
    {
        var speaker = host.Speakers.FirstOrDefault(candidate => AreaConversationState.EntityId(candidate.Row) == entity);
        if (speaker is null || !SpeakerPresent(speaker)) return null;
        var (critter, spell) = FollowerFlagWords(session, entity);
        var head = CanSpeakRules.Head(SpeakerCanSpeakFacts(session, speaker, entity));
        return head is { } answer && answer != CanSpeakRules.Free || (critter & 0x20000008) != 0 || (spell & 0x4000) != 0 ? null : speaker;
    }

    /// <summary>The critter flags and the spell flags of a follower now: the session's writes over the stored fields.</summary>
    private (uint Critter, uint Spell) FollowerFlagWords(GameSessionOwner session, string entity)
    {
        var fields = _combatHost?.Fields(entity);
        var written = session.QueryObjectFlags(entity);
        return (unchecked((uint)written.Critter(unchecked((int)(fields?.Critter?.Flags ?? 0)))),
            unchecked((uint)written.Spell(unchecked((int)(fields?.Object.SpellFlags ?? 0)))));
    }

    /// <summary>ARC-UI-1736 (FP8, FP11): what a follower's order menu draws greyed: Wait for a mind-controlled follower (spell flag 0x8000000), Inventory when the
    /// can-open test (0x575080, <see cref="BarterCycleSpeaker"/>) fails.</summary>
    private (bool MindControlled, bool CanOpenInventory) FollowerMenuFacts(string entity)
    {
        if (_areaSession is not { } session || _conversationHost is not { } host) return (false, false);
        AdmitCompanionSpeakers();
        var (_, spell) = FollowerFlagWords(session, entity);
        return ((spell & AreaFollowerPanelRules.MindControlledSpellFlag) != 0, BarterCycleSpeaker(host, session, entity) is not null);
    }

    /// <summary>ARC-UI-1736 (FP11, 0x56AB09–0x56AB67): the menu's Inventory row opens the follower's barter-style inventory (BW1, mode 1) when the can-open test
    /// passes; the window opens through the pending open the dialog's <c>b:</c> reply uses.</summary>
    private void OpenFollowerInventory(string entity)
    {
        if (_areaSession is not { } session || _conversationHost is not { } host || !BarterActive) return;
        AdmitCompanionSpeakers();
        if (BarterCycleSpeaker(host, session, entity) is not { } speaker) { _companionNotice = "inventory: the follower cannot be opened now"; RefreshReadyStatus(); return; }
        GD.Print($"ARC-UI-1736 follower inventory entity={entity}");
        _barterPending = (ObjectMark.Of(session), host, entity, speaker.Index);
    }

    /// <summary>ARC-DEV-339 (B54): the arrange button of the barter window (IW30) lays the hero's items out as the own window's does. ARC-UI-3198 (IW38, 0x573850):
    /// when the partner's direct leader is the hero (the window's follower mode, flag 0x6810FC) the same press also arranges the follower's grid in the same layout;
    /// a shop's NPC is not arranged by the button (PROJECT: the shown wares have no grid slots here; the original arranges its list once at the open).</summary>
    private void BarterArrange()
    {
        if (!BarterOpen || _barter is null || !BarterActive || _barterSession is null) return;
        _barterText.Note(ArrangeHero(_barterSession, _barter.Merchant.Follower && !_barterInShop ? _barter.Merchant.Entity : null));
        SyncAreaBarter(force: true);
    }

    /// <summary>ARC-UI-064: an item released in the original look: the merchant's on the hero's grid is bought, the hero's on the merchant's grid
    /// sold onto the released cell (BT5; PROJECT: a bought item goes to the hero's first free cells; a stack asks the quantity); anything else goes back.</summary>
    private protected void BarterDrop(AreaInventoryDrop drop)
    {
        if (!BarterOpen || _barter is null || !BarterActive) return;
        GD.Print($"ARC-UI-064 barter drag kind={drop.Kind} item={drop.Held.Entity} cell={drop.GridSlot?.ToString() ?? "-"}");
        if (drop.Kind == AreaInventoryDropKind.Buy) Trade(drop.Held.Entity, sell: false, rightRelease: drop.GridSlot is null);
        else if (drop.Kind == AreaInventoryDropKind.Sell) Trade(drop.Held.Entity, sell: true, rightRelease: drop.GridSlot is null, cell: drop.GridSlot);
        else if (drop.Kind == AreaInventoryDropKind.Gamble) Gamble(drop.Held.Entity);
        // ARC-UI-1925: the wear moves on the hero's doll (a ring to the other slot, the merchant's item bought and worn).
        else if (drop.Kind is AreaInventoryDropKind.Wear or AreaInventoryDropKind.BuyWear or AreaInventoryDropKind.SellWear) BarterWearDrop(drop);
        else { _sound.PlayReleasedItemSounds(drop.Held.Entity); SyncAreaBarter(force: true); }
    }

    /// <summary>
    /// ARC-UI-1740 (BW3): an item held over the bet box entered it: the bet gate (0x579840) runs once and writes its line on the quote line (the merchant's
    /// refusal or its confirm line with the price); the box shows art 344 when it passes and 346 when it does not.
    /// </summary>
    private void BarterGambleEntered(AreaInventoryHeld held)
    {
        if (!BarterOpen || _barter is null || _barterPanel is null || !BarterActive) return;
        var check = _barter.CheckGamble(held.Entity);
        _barterText.Say(check.Text);
        _barterPanel.ShowQuote(check.Text);
        _barterPanel.SetGambleGate(check.Allowed);
        GD.Print($"ARC-UI-1740 barter gamble gate item={held.Entity} allowed={check.Allowed} refusal={check.Gate.Refusal} price={check.Price} text={check.Text}");
    }

    /// <summary>ARC-UI-1740 (0x579B60): the merchant's item released on the bet box is bet. A refused gate says nothing (the hover's line stays); a settled bet
    /// prints its line, asks the trade sound (0x578EA0, SN31) and rebuilds the window. A stack of more than one unit first asks how many are staked (0x578AEA).</summary>
    private void Gamble(string entity, int? units = null, SessionGambleThrow? thrown = null)
    {
        if (!BarterOpen || _barter is null || !BarterActive) return;
        if (units is null && _barter.AskStake(entity) is { } stake) { AskBarterQuantity(stake.Line, sell: false, stake); return; }
        var result = _barter.Gamble(entity, units, thrown);
        if (result.Bet is null)
        {
            GD.Print($"ARC-UI-1740 barter gamble item={entity} refused by the gate: {result.Gate.Refusal}");
            SyncAreaBarter(force: true);
            return;
        }
        _barterText.Take(result);
        PostBarterLines(result.Printed);
        GD.Print($"ARC-UI-1740 barter gamble item={entity} settled={result.Settled} won={result.Won} paid={result.Paid} reaction={result.ReactionChange} failure={result.Bet.Failure} roll={result.Bet.Check?.Check.Roll.ToString() ?? "-"} effectiveness={result.Bet.Check?.Check.Effectiveness.ToString() ?? "-"} fate={result.Bet.FateUsed} text={result.Text}");
        if (result.Settled) _sound.PlayTradeSound();
        if (result.Settled && AreaItemMoveSounds.WonBet(result.Won, InventoryItemKind(_barterSession!, entity)?.Type)) _sound.PlayReleasedItemSounds(entity);
        SyncAreaBarter(force: true);
    }

    /// <summary>ARC-UI-064: the pointer rested on an item of the original look, or on none: the quote line takes what <see cref="AreaBarter.Hover"/> says.
    /// ARC-UI-1120 (HK25): the still-pointer handler (0x573C74) first describes the item (0x57CCF0, <see cref="DescribeRestedItem"/>) and then quotes it.</summary>
    private protected void BarterPointerStill(string? item)
    {
        if (!BarterOpen || _barterPanel?.View is null || _barter is null) return;
        if (_barterInShop && item is not null) ShopDescribeItem(item);
        else if (item is not null) DescribeRestedItem(item);
        if (_barter.Hover(item) is not { } quote || quote == _barterText.Quote && quote == _barterText.Message) return;
        _barterText.Say(quote);
        _barterPanel.ShowQuote(quote);
    }

    /// <summary>While the window is open it owns every key: Escape closes it on a fresh press.</summary>
    private void HandleBarterKey(InputEventKey key)
    {
        // ARC-UI-038: in the opening shop the menu keeps its keys (Return accepts, Escape goes back and closes the window, OS1).
        if (_barterInShop) { HandleMainMenuKey(key); return; }
        // ARC-UI-3343: while the quantity window asks it owns the keys (QW4).
        if (_barterPanel?.Asking == true) { HandleQuantityKey(key); return; }
        // ARC-DEV-111: Escape opens the menu (kind 3), which closes the window; the window has no key of its own.
    }

    private void HandleBarterPulse(IntentFrame intent)
    {
        // ARC-UI-038: in the opening shop a controller moves over the shop's Accept and Back; the wares take the pointer.
        if (_barterInShop) { HandleMainMenuPulse(intent); return; }
        if (intent.Cancel && _barterPanel!.Asking) _barterPanel.CancelQuantity();
        else if (intent.Cancel) CloseBarterByPlayer();
        else if (intent.MenuPressedDirection != 0) _barterPanel!.Navigate(intent.MenuPressedDirection);
        else if (intent.Confirm) _barterPanel!.Confirm();
    }

    private string AreaBarterStatus() => !BarterActive ? "" : BarterOpen ? " | barter open"
        : _barterStatus is null ? "" : " | barter: " + _barterStatus;
}
