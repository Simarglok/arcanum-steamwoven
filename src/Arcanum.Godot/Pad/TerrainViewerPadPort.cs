using Arcanum.Data.Area;
using Arcanum.Data.Messages;
using Arcanum.Data.Magic;
using Arcanum.Data.Terrain;
using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Hotkeys;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Arcanum.Simulation.Travel;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// The client's side of the pad: what ViewerPad asks back, and the old names, which only pass on to it. New code goes into that class or into a page of Arcanum.Presentation.Pad.
public partial class TerrainViewerApp : IViewerPadPort, IViewerPadChoicePort, IViewerPadTargetMenuPort, IViewerPadHudPort, IViewerPadPagesHost, IShopItemsPort
{
    ControlSchemeSettings IViewerPadPort.Controls => _gameSettings.Controls;
    bool IViewerPadPort.AutomatedVisualRun => AutomatedVisualRun;
    bool IViewerPadPort.WindowFocused => _worldFocused;
    void IViewerPadPort.ConnectionChanged(long id, bool connected) => WorldConnectionChanged(id, connected);
    void IViewerPadPort.PlayerActs() => NotePacingActivity();
    void IViewerPadPort.EndStickFollow() => _camera?.EndStickFollow(); // the walk it orders is not followed
    // A change of place that waits for its fade takes no press either, as HandleWorldPulse has it.
    string IViewerPadPort.Screen => !IsWorld || TransitionFadePending || ReportWindowOpen || PaletteOpen ? PadPages.OutsidePanel
        : MovieCovering ? PadPages.Movie : HeroDeathCovering ? PadPages.Slides
        : SaveListOpen ? PadPages.Saves : _mainMenu is { } menu ? ((IViewerPadPagesHost)this).TradeWith(shop: true) is not null ? PadPages.Shop : !MainMenuOpen || BarterOpen ? PadPages.OutsidePanel : PadMenuPage.Shows(menu.Window) ? PadPages.Menu : menu is { Window: AreaMenuWindow.CharacterEditor, QuitPending: false } ? PadPages.NewCharacter : PadPages.OutsidePanel : WindowScreen;
    // The quantity box is a question over the window that asked, and the Fate Points window is no mode of the stack.
    private string WindowScreen => _inventoryPanel is { IsOpen: true, TargetPicking: true, Holder: null } ? PadPages.BagChoice : _interfaceWindows.Stack.Modes is var modes && modes[^1] == InterfaceMode.QuantityPicker ? ScreenOf(modes[^2])
        : modes[^1] == InterfaceMode.WorldMap && _worldMapPanel is { ArtMode: true, ArtView.Kind: AreaWorldMapKind.Town } ? PadPages.TownMap
        : modes[^1] == InterfaceMode.Game && FateOpen ? PadPages.Fate : _pad._choice.Opens ? PadPages.Choice : ScreenOf(modes[^1]);
    private string ScreenOf(InterfaceMode mode) => mode switch
    {
        InterfaceMode.Barter when CompanionBelongings is not null => PadPages.Belongings,
        InterfaceMode.Barter when ((IViewerPadPagesHost)this).TradeWith(shop: false) is null => PadPages.PlainWindow,
        InterfaceMode.InventoryKind5 or InterfaceMode.InventoryKind6 when ((IViewerPadPagesHost)this).Service is null => PadPages.PlainWindow,
        _ => PadPages.Of(mode),
    };
    ViewerOpenTrade? IViewerPadPagesHost.TradeWith(bool shop) => BarterOpen && shop == _barterInShop && (!shop || ShopBarterActive) && _barter is { Merchant.Follower: false } model && _barterPanel is { ArtView: not null } panel
        ? new(panel, model, _barterText) : null;
    (AreaItemServicePanel Panel, AreaItemService Model)? IViewerPadPagesHost.Service => ItemServiceOpen && _itemService is { } model && _servicePanel is { ArtView: not null } panel ? (panel, model) : null;
    ViewerShopItems IViewerPadPagesHost.ShopItems => field ??= new(this);
    (GameSessionVersion, GameRules)? IShopItemsPort.ShopVersion => _shopInventorySession is { } session && _shopInventoryHost is not null ? (session.Version, session.Rules) : null;
    SessionItemKind? IShopItemsPort.KindInShop(string item) => _shopInventorySession is not { } session ? null : InventoryItemKind(session, item) ?? session.QueryPrototypeItemKind(item);
    AreaExchangeForecast? IShopItemsPort.ForecastInShop(string holder, string item, SessionItemKind kind, bool take) => _shopInventorySession is not { } session || _shopInventoryHost is not { } host ? null
        : take ? AreaExchangeForecast.Take(session, host, holder, item, kind) : AreaExchangeForecast.Give(session, host, holder, item, kind);
    AreaItemDescription? IShopItemsPort.DescribeInShop(string item) => DescribeInShop(item);
    IReadOnlyList<EquipmentSlot> IShopItemsPort.WearSlotsInShop(string item) => _shopInventorySession is { } session && ShopHeroDoll(session) is { } doll && ((IShopItemsPort)this).KindInShop(item) is { } kind
        ? AreaInventoryHost.WearSlots(doll.Host.HolderItemWearable(session, item, kind)) : [];
    // The hero trades with nobody there: his companion's side has no prices.
    private AreaBarterPanel? CompanionBelongings => BarterOpen && !_barterInShop && _barter is { Merchant.Follower: true } && _barterPanel is { ArtView: not null } panel ? panel : null;
    AreaBarterPanel? IViewerPadPagesHost.Belongings => CompanionBelongings;
    IReadOnlyList<PadExchangeCompanion> IViewerPadPagesHost.Companions => _areaSession is not { } session || _areaCompanions is not { } group ? []
        : [.. session.QueryParty().Followers.Select(follower => group.Companions.FirstOrDefault(c => c.Entity == follower.Entity)).OfType<AreaCompanion>()
            .Select(c => new PadExchangeCompanion(c.Entity, CompanionName(c), FollowerMenuFacts(c.Entity).CanOpenInventory))];
    void IViewerPadPagesHost.TurnCompanion(bool next) { BarterCycle(next ? 1 : 0); TakeDialogBarter(); }
    (IAreaQuantityHost Host, AreaQuantityMove Move)? IViewerPadPagesHost.AskingPile => _interfaceWindows.Stack.Current == InterfaceMode.QuantityPicker && (!MainMenuOpen || _barterInShop) && !SaveListOpen && !ReportWindowOpen
        && AskingQuantityHost is { Quantity: not null } host && _quantityMove is { } move ? (host, move) : null;
    AreaReadingPanel? IViewerPadPagesHost.Reading => _readingPanel;
    AreaLogbookView? IViewerPadPagesHost.Logbook => LogbookOpen ? _logbookPanel?._view : null;
    void IViewerPadPagesHost.KeepLogbook(LogbookLook look) => SaveGameSettings(_gameSettings with { PadPreferences = _gameSettings.PadPreferences with { Logbook = look } });
    void IViewerPadPagesHost.ChooseLogbookTab(AreaLogbookTab tab) => SelectLogbookTab(tab);
    private GameSessionOwner? PadSheetSession => SheetOpen ? _areaSession : null;
    object? IViewerPadSheetHost.SheetStamp => PadSheetSession is { } session ? PadHeroPages.StampOf(session) : null;
    PadHeroPages? IViewerPadSheetHost.SheetPages => PadSheetSession is { } session ? PadHeroPages.Of(session, _sheetArtContent?.Texts ?? NoSheetTexts, _skillTexts?.Texts, HeroWornIdentified(session)) : null;
    PointChange? IViewerPadSheetHost.SheetPoint(AdvancementTrack track, int index, bool spend) => PadSheetSession?.QueryHeroPoint(track, index, spend);
    AreaSpellsPageView? IViewerPadSheetHost.SheetCollege(int college)
    {
        AdoptSpellData();
        return PadSheetSession is not { } session ? null
            : _sheetNpc is not null ? NpcSpells(college) : AreaSpellsPage.Build(session, _spellData?.Data, college);
    }
    AreaNpcSheetPages? IViewerPadSheetHost.SheetPerson => _sheetNpc;
    AreaCharacterSheetTexts IViewerPadSheetHost.SheetTexts => _sheetArtContent?.Texts ?? NoSheetTexts;
    private static readonly AreaCharacterSheetTexts NoSheetTexts = AreaCharacterSheetTexts.Project("no game folder");
    SkillTexts? IViewerPadSheetHost.SheetSkillTexts => _skillTexts?.Texts;
    AreaSpellDataLoad? IViewerPadSheetHost.SheetSpells { get { AdoptSpellData(); return _spellData; } }
    AreaMainMenu? IViewerPadSheetHost.AnyMenu => _mainMenu;
    void IViewerPadSheetHost.PressSheetScheme(int scheme) => PressScheme(scheme);
    void IViewerPadSheetHost.PressSheet(AreaSheetPage page, int row, bool spend) => PressSheet(page, row, spend);
    bool IViewerPadSheetHost.SheetTurns(bool next, bool press)
    {
        if (_sheetNpc is not { } person || SheetCycleTarget(person.Entity, next) is null) return false;
        if (press) SheetCycle(next);
        return true;
    }
    AreaMessageLog IViewerPadSpellsHost.MessageLog => _messageLog;
    SpellData? IViewerPadSpellsHost.SpellData { get { AdoptSpellData(); return _spellData?.Data; } }
    SessionSpellCaster? IViewerPadSpellsHost.SpellCaster => SpellCasterNow();
    int IViewerPadSpellsHost.SpellCollege { get => _spellCollege; set => ChooseSpellCollege(value); }
    AreaWeaponSpellPane? IViewerPadSpellsHost.HeldSpells => WeaponPaneNow();
    string IViewerPadSpellsHost.ItemName(string item) => ItemAimHost.NameOf(item);
    private readonly AreaCreatureNames _creatureNames = new();
    string? IViewerPadSpellsHost.CreatureName(int prototype) => _creatureNames.Of(_createdPrototypeRead, _hoverNames?.Catalog, prototype);
    bool IViewerPadSpellsHost.PressSpell(int spell) => PressPaneSpell(spell);
    bool IViewerPadSpellsHost.PressHeldSpell(string item, int slot) => ActivateItemSlot(item, slot);
    void IViewerPadSpellsHost.EndKeptUp(int slot) { _maintainBar.Stop(slot, "pad"); RefreshAreaStatus(); }
    string? IViewerPadSpellsHost.SpellNotice => _spellNotice;
    Texture2D? IViewerPadSpellsHost.InterfacePicture(int art) { ReadHotkeyArt(); return First(Art(art) ?? SheetArtLookOfModule()?.Frames.GetValueOrDefault(art)); }
    AreaInventoryPanel? IViewerPadPagesHost.Bag => _inventoryPanel;
    ViewerHeroItems IViewerPadPagesHost.HeroItems => _heroItems;
    ViewerPocket IViewerPadPagesHost.Pocket => new(_areaSession?.Chances, _pickPocketVictim, _pickPocketTrying, _lastPickPocket is { } last ? new(last.Result, last.Item, last.Plant) : null, InTurnBasedRound);
    SessionPickPocketVictim? IViewerPadPagesHost.PocketVictim(string npc) => AreaAiHostNow() is { } ai ? AreaPickPocket.Victim(ai, npc) : null;
    (AreaSleepPanel Window, AreaRestFlow Flow, ClockSnapshot Clock)? IViewerPadPagesHost.Rest => SleepOpen && _sleepPanel is { } window && _areaSession is { } session ? (window, RestFlow, session.QueryClockSnapshot()) : null;
    FateWindow IViewerPadPagesHost.Fate => _fate;
    Texture2D? IViewerPadPagesHost.ItemPicture(string item) => InventoryItemArt(item);
    (ObjectMark Session, long Revision, AreaSchematicData? Data, string? Npc, bool Window)? IViewerPadSchematicsHost.Schematics => (SchematicsOpen || SheetOpen) && _areaSession is { } session
        ? (ObjectMark.Of(session), session.Version.Revision, _schematicData?.Data, SchematicsOpen ? _schematicCrafter?.Npc : _sheetNpc?.Entity, SchematicsOpen) : null;
    AreaSchematicData? IViewerPadSchematicsHost.SchematicData => _schematicData?.Data;
    AreaSchematicsBook? IViewerPadSchematicsHost.ReadSchematics() => SchematicsOpen ? PadSchematicsBook(_areaSession!, _schematicCrafter) : _sheetNpc is not { } person ? PadSchematicsBook(_areaSession!) : AreaNpcCrafter(person.Entity) is { } crafter ? PadSchematicsBook(_areaSession!, crafter) : null;
    AreaSchematicsBook? IViewerPadSchematicsHost.ReadSchematics(GameSessionOwner draft) => PadSchematicsBook(draft);
    private AreaSchematicsBook? PadSchematicsBook(GameSessionOwner session, SessionNpcCrafter? crafter = null) => AreaSchematics.Book(session, _schematicData?.Data, SchematicItems, AreaHoverIndex.TextProfile, crafter);
    Texture2D? IViewerPadSchematicsHost.SchematicArt(int art) => SchematicFrames() is { } frames && frames.TryGetValue(art, out var of) ? of[0] : null;
    string IViewerPadSchematicsHost.ItemName(int description) => AreaSchematics.Name(description, _hoverNames?.Catalog);
    string IViewerPadSchematicsHost.NpcName(string npc) => ParticipantName(SessionCombatant.Critter(npc));
    Texture2D? IViewerPadSchematicsHost.PrototypePicture(int prototype) => SchematicPicture(prototype);
    string? IViewerPadSchematicsHost.Assemble(AreaSchematicsView sheet) => AssembleSheet(sheet);

    void IViewerPadPagesHost.PressButton(AreaBarButton button) => RunBarButton(button, new([], button, false));
    void IViewerPadSheetHost.KeepSheetPoints() { if (PadSheetSession is { } session && _sheetNpc is null) { session.CloseHeroEditor(); session.OpenHeroEditor(); _sheetStamp = null; SyncAreaSheet(); } }
    string? IViewerPadPagesHost.BarNotice => _gameBarNotice;
    bool IViewerPadPagesHost.WindowOpen(InterfaceMode mode) => WindowOpen(mode);
    bool IViewerPadPagesHost.FateOpen => FateOpen;
    bool IViewerPadPagesHost.MapComes => _worldMapPress is not null;
    bool IViewerPadPagesHost.MapIsRead => _worldMapPress is { ForStep: false };
    AreaWorldMap? IViewerPadLandMapHost.LandMap => WorldMapOpen ? _worldMap : null;
    bool IViewerPadLandMapHost.LandMapTeleports => _teleportMode is not null;
    string? IViewerPadLandMapHost.LandMapNote => _worldMapMessage;
    AreaWorldMapPanel? IViewerPadLandMapHost.LandMapWindow => _worldMapPanel;
    void IViewerPadLandMapHost.ChooseLandMapPlace(int area) => ChooseWorldMapArea(area);
    void IViewerPadLandMapHost.AddLandMapPoint(WorldMapPixel pixel) => ChooseWorldMapPixel(pixel);
    void IViewerPadLandMapHost.RemoveLandMapPoint(int index) { if (_worldMap?.Select(index) == true) WorldMapRemoveWaypoint(); }
    void IViewerPadLandMapHost.TravelLandMap() => StartWorldMapTravel();
    bool IViewerPadSpellsHost.AnotherHasTheTurn => AnotherHasTheTurn;
    (bool Dead, bool Unconscious) IViewerPadPagesHost.HeroDown => HeroDownState();
    // The menu and the list behind them ask the pad nothing.
    private bool ReportWindowOpen => BugReportOpen || OwnerQaOpen;
    AreaMainMenu? IViewerPadMenuHost.Menu => MainMenuOpen && !ReportWindowOpen ? _mainMenu : null;
    AreaSaveList? IViewerPadMenuHost.Saves => SaveListOpen && !ReportWindowOpen ? _saveList : null;
    (Godot.Control Picture, bool Tells)? IViewerPadMenuHost.StripScreen => SaveListOpen ? _saveListPanel?.StripScreen : _mainMenuPanel?.StripScreen;
    void IViewerPadMenuHost.RunMenu(Func<AreaMenuCommand> step, bool cancels) => MainMenuCommand(step, cancels);
    void IViewerPadMenuHost.RunSaves(Func<AreaSaveCommand> step) => SaveListCommand(step);
    void IViewerPadMenuHost.LeaveSaves() => CancelSaveList();
    MapNoteEntry? IPadNotePort.Note => WorldMapOpen && _mapNote.IsOpen && _worldMapPanel is { EditingNote: true } && !MainMenuOpen && !SaveListOpen && !ReportWindowOpen ? _mapNote : null;
    void IPadNotePort.EndNote(bool accept) => EndMapNote(accept);
    AreaQuitPanel? IViewerPadMenuHost.QuitBox => _quitPanel;
    string? IViewerPadMenuHost.DeathQuestion => ReportWindowOpen ? null : _heroDeathPanel?.Asks;
    void IViewerPadMenuHost.AnswerDeath(bool load) => AnswerHeroDeath(load, "controller");
    // The loading picture is no movie: it stays as long as the loading takes.
    bool IViewerPadMenuHost.MovieRuns => MovieCovering && !_pictureShowing && _moviePlayback is not null;
    bool IViewerPadMenuHost.SlideRuns => _heroDeath.Stage == AreaDeathStage.Slide;
    void IViewerPadMenuHost.EndMovie() => _moviePlayback?.Skip();
    void IViewerPadMenuHost.EndSlide(bool all) { if (_heroDeathHost is { } host) _heroDeath.Input(all, host); }
    // A movie without a session plays before the first menu.
    bool IViewerPadPort.BeforeGame => _mainMenu is { Root: AreaMenuWindow.Main } || MovieCovering && _areaSession is null;
    HdPackProblemPanel? IViewerPadMenuHost.HdPackBox => _hdPackProblemPanel;

    void IViewerPadMenuHost.PressMenu()
    {
        if (_mainMenu is null && !SaveListOpen) { if (InPlayMenuMayOpen("the Menu button")) OpenInPlayMenuOverWindows(optionsWindow: false); return; }
        if (SaveListInputBlocked || _mainMenu is { Root: AreaMenuWindow.Main }) return;
        if (SaveListOpen) EndSaveList();
        EndMainMenu("the Menu button");
    }

    void IViewerPadMenuHost.PadPlays(bool on)
    {
        if (_quitPanel is { } quit) quit.StandsBack = on;
        if (_hdPackProblemPanel is { } hd) hd.StandsBack = on;
        if (_heroDeathPanel is { } death) death.QuestionStandsBack = on && !ReportWindowOpen;
        if (_saveListPanel is { } saves) saves.QuestionStandsBack = on && !ReportWindowOpen;
        if (_mainMenuPanel is { } panel) panel.QuestionStandsBack = on && !ReportWindowOpen;
        if (_mainMenu is not { } menu || menu.PadInHand == on) return;
        menu.PadInHand = on;
        if (MainMenuOpen) { RenderMainMenu(); if (on) _mainMenuPanel!.LightFocus(); }
    }

    void IViewerPadMenuHost.MenuThemeChanged() { if (_mainMenu is { Window: AreaMenuWindow.Options }) RenderMainMenu(); }

    void IViewerPadMenuHost.LightMenuFocus() { if (MainMenuOpen) _mainMenuPanel?.LightFocus(); }

    AreaConversationPanel? IViewerPadPort.Talk => _conversationPanel;
    Vector2? IViewerPadPort.TalkSpeaker => DialogBubbleOwner() is { } speaker && TextAnchor(speaker) is { } at ? at - new Vector2(0, TextBubbleRules.OverHead * AreaGameBarPanel.ScreenScale(GetViewport().GetVisibleRect().Size)) : null;
    (Vector2 Hero, Vector2 Speaker)? IViewerPadPort.TalkFeet => DialogBubbleOwner() is { } speaker && TextAnchor(speaker) is { } at && TextAnchor(HeroFloater) is { } hero ? (hero, at) : null;
    double IViewerPadPort.WorldLift { get => _camera?.Lift ?? 0; set => _camera?.SetLift(value); }
    double IViewerPadPort.WorldLiftRoom => _camera?.LiftRoom(WorldViewport) ?? 0;
    void IViewerPadPort.LeaveChoice() => _pad._choice.Leave();
    bool IPadWorldHost.WeaponReady => HeroInCombatMode;
    bool IPadWorldHost.MayTurnWeapon => CombatModeActive && _areaSession?.QueryHero() is not null && HeroDownState() is (false, false);
    void IPadWorldHost.TurnWeapon()
    {
        if (HeroCombat.ToggleCombatMode() == SessionCombatModeRefusal.UnderAttack) _pad.Tell(UnderAttackLine());
    }
    bool IViewerPadTurnPort.MayLeaveCombat => _areaSession!.QueryCanExitCombatMode(CombatExitFacts());
    void IPadWorldHost.Prowl() => UseSkillPane(SkillBarButton.Prowling);
    void IPadWorldHost.CentreView() { if (OrderInputOpen && _areaSession?.QueryHero() is not null) CentreGameViewOnHolder(); }
    void IPadWorldHost.NextZoom() { if (_camera is { } camera && ViewerPadWorld.NextZoom(camera, WorldViewport, SteamwovenWorldZoomActive ? SteamwovenWorldScale() : null) is { } zoom) SetPreferredWorldZoom(zoom); }
    PadPauseSurface IViewerPadPort.PauseSurfaces => AreaPadPause.Surfaces(_interfaceWindows.Stack.Current, AnyWindowOpen || MainMenuOpen || FateOpen,
        worldGoesOn: _restFlow?.Run is { Pending: true } || WorldMapTravelling || HeroDeathCovering || _spellTargeting is not null && CastPlays,
        thingInHand: _pad._choice.Throws);
    bool IViewerPadPort.InTurnBasedRound => InTurnBasedRound;
    bool IViewerPadPort.WorldMenuPause => WorldMenuPause;
    void IViewerPadPort.RecordPadPause(bool on) => RecordPadPause(on);
    AreaTextFonts? IViewerPadPort.TextFonts() => TextFonts();
    AreaGameBarPanel? IViewerPadPort.GameBar => _gameBarPanel;
    bool IViewerPadPort.QuantityAskedInStrip => (_gameBarPanel is { Visible: true } || _barterInShop) && AskingQuantityHost is { Quantity: not null };
    float IViewerPadPort.RestCover => RestCover;
    Vector2 IViewerPadPort.ViewSize => GetViewport().GetVisibleRect().Size;
    void IViewerPadPort.AddLayer(CanvasLayer layer) => AddChild(layer);
    void IViewerPadPort.SyncPointer() => SyncPointer();
    bool IViewerPadHudPort.WindowOpen => AnyWindowOpen || SaveListOpen || MainMenuOpen;
    bool IViewerPadHudPort.StripsMayGo => _readyArea is not null && _readyMode == TerrainViewerMode.Area && _areaSession?.QueryHero() is not null && !PaletteOpen && !_orderLine.IsOpen && _followerPortraits is not { MenuShown: true }
        && (!ViewerAutomatedStorage.Automated || _gameBarForSelfTest);
    bool IViewerPadHudPort.HudWaits => TransitionFadePending || ReportModalOpen || HeroDeathCovering || MovieCovering;
    void IViewerPadHudPort.HudChanged() { if (_readyArea is null) return; SyncGameBar(); RefreshFollowerPortraits(); }
    AreaBarLights IViewerPadHudPort.BarLights => _gameBar.Lights;
    BarCounter3 IViewerPadHudPort.HeroCounter(GameSessionOwner session) => _barCounters.HeroCounter3(session);
    IReadOnlyList<PadHudCompanion> IViewerPadHudPort.HudCompanions(GameSessionOwner session) => _areaCompanions is not { } group ? []
        : [.. session.QueryParty().Followers.Select(follower => group.Companions.FirstOrDefault(c => c.Entity == follower.Entity)).OfType<AreaCompanion>()
            .Select(c => CompanionLife(c) is { } life ? new PadHudCompanion(CompanionName(c), life) : null).OfType<PadHudCompanion>()];
    AreaCompanionGroup? IViewerPadCompanionsHost.Companions => _conversationHost is { PartyWired: true } ? _areaCompanions : null;
    string IViewerPadCompanionsHost.CompanionName(AreaCompanion companion) => CompanionName(companion);
    AreaLife? IViewerPadCompanionsHost.CompanionLife(AreaCompanion companion) => CompanionLife(companion);
    (bool, bool) IViewerPadCompanionsHost.FollowerMenuFacts(string entity) => FollowerMenuFacts(entity);
    // The portraits of the original read them too, but may not have stood on screen yet.
    AreaFollowerMenuTexts IViewerPadCompanionsHost.FollowerMenuTexts { get { if (_portraitContent is null) LoadPortraits([]); return _portraitContent?.Menu ?? AreaFollowerMenuTexts.Project("no texts read"); } }
    bool IViewerPadCompanionsHost.OrderInputOpen => OrderInputOpen;
    bool IViewerPadCompanionsHost.FollowerRowsOpen => FollowerRowsOpen;
    void IViewerPadCompanionsHost.OrderFollower(string entity, FollowerMenuItem item) => FollowerMenuChosen(entity, item);
    void IViewerPadCompanionsHost.OrderEveryone(int preset) => OrderEveryone(preset);
    AreaMessageLog IViewerPadHudPort.MessageLog => _messageLog;
    Vector2 IViewerPadHudPort.ViewSize => GetViewport().GetVisibleRect().Size;
    void IViewerPadHudPort.AddLayer(CanvasLayer layer) => AddChild(layer);
    AreaClockDateOrder IViewerPadHudPort.DateOrder => ClockDateOrder;
    Texture2D? IViewerPadFacesPort.PortraitOf(SessionCombatant who) => (who.IsHero ? _areaSession?.QueryHero()?.Portrait : _areaCompanions?.Companions.FirstOrDefault(one => one.Entity == who.Entity) is { } companion ? ShownPortrait(companion.Speaker.Row) : null)
        is > 0 and var portrait ? HolderPortraitTexture(portrait) : null;
    Texture2D? IViewerPadFacesPort.Portrait(int number) => HolderPortraitTexture(number);
    bool IViewerPadFacesPort.Accompanies(SessionCombatant who) => who.Entity is { } npc && _areaCompanions?.Companions.Any(one => one.Entity == npc) == true;
    BodyFigure? IViewerPadFacesPort.StandingOf(SessionCombatant who) => ViewerPadFaces.Standing(who.Entity is { } npc && _readyArea is { } area && BodyVisualOf(area, npc) is { } visual ? BodyMovesOf(area, visual).Stand : null);
    AreaObjectKey? IViewerPadFacesPort.KeyOf(SessionCombatant who) => who.Entity is { } npc ? KnownObjects()?.Critter(npc)?.Key : null;
    string IViewerPadHudPort.CombatantName(SessionCombatant who) => ParticipantName(who);
    string IViewerPadHudPort.SpellName(int spell) { AdoptSpellData(); return AreaSpellsPage.SpellName(_spellData?.Data, spell); }

    // Where the running press goes when no pointer makes it.
    private ViewerPressAim? _pressAim;
    private CellCoord? PressedCell(Vector2 screen) => _pressAim is { } aim ? aim.Cell
        : _canvas is { } canvas && canvas.GetGlobalTransformWithCanvas().AffineInverse() * screen is var chart ? AreaCellPicking.Pick(new(chart.X, chart.Y)) : null;
    void IViewerPadChoicePort.PressAim(ViewerPressAim aim) { _pressAim = aim; try { WorldRouteClick(default); } finally { _pressAim = null; } }
    string IViewerPadChoicePort.SpellName(int spell) => ((IViewerPadHudPort)this).SpellName(spell);
    void IViewerPadChoicePort.CancelTargetModes(string why) => CancelTargetModes(why);
    bool IViewerPadChoicePort.AnyWindowOpen => AnyWindowOpen;
    bool IViewerPadChoicePort.CastPlays => CastPlays;
    private bool CastPlays => _spellGoal is not null || _spellMissiles.Count > 0;
    Func<AreaObjectKey, bool>? IViewerPadChoicePort.PressSpares() => PressPickSpared(false);
    SpellTargeting? IViewerPadChoicePort.Spell => _spellTargeting;
    AreaItemAimHost IViewerPadChoicePort.ItemAim => ItemAimHost;
    string? IViewerPadChoicePort.ArmedLockpicks => _lockpickArmed;
    (string?, CompanionOrderType)? IViewerPadChoicePort.PendingOrder => _pendingOrder;
    (bool, bool) IViewerPadChoicePort.ArmedSkill => (PickPocketArmed, DisarmArmed);
    SessionSpellCaster? IViewerPadChoicePort.Caster => SpellCasterNow();
    AreaSpellCastMap? IViewerPadChoicePort.CastMap => _spellCastMap;
    SessionSpellRecord[]? IViewerPadChoicePort.SpellRecords => SpellRecordsNow();
    string? IViewerPadChoicePort.LockOf(AreaObjectKey key) => ((IObjectPressPort)this).DoorTarget(key) ?? (PressedInventoryTarget(key) is { Kind: AreaInventoryTargetKind.Container } box ? InventoryTargetOf(box.Row.Key) : null);
    SessionPickLockTarget? IViewerPadChoicePort.LockTarget(string target) => AiPickLockTarget(target);
    SessionNpcSkillUser? IViewerPadChoicePort.LockpickFollower(string target) => _followerSkills.LockUser(target, _followerSkills.LeftCtrlHeld());
    SessionLockpick? IViewerPadChoicePort.Lockpick(string item) => _inventoryHost?.Lockpick(_areaSession!, item, _areaKitLockpicks);
    AreaTraps? IViewerPadChoicePort.Traps => AreaTrapsNow();
    AreaObjectRecord? IViewerPadChoicePort.TrapOf(AreaObjectKey key) => KnownTrapOf(key);
    SessionNpcSkillUser? IViewerPadChoicePort.DisarmFollower(AreaObjectRecord trap) => _followerSkills.TrapUser(trap, _followerSkills.EitherCtrlHeld());
    AreaAiHost? IViewerPadChoicePort.Ai => AreaAiHostNow();
    AreaCombatHost? IViewerPadChoicePort.Combat => _combatHost;
    string? IViewerPadChoicePort.CritterOf(AreaObjectKey key) => KnownObjects()?.CritterOf(key);
    bool IViewerPadChoicePort.OrderTakes(AreaObjectKey key) => OrderTarget(key) is not null;
    string IViewerPadChoicePort.NameOf(string follower) => ((IFollowerSkillsPort)this).NameOf(follower);

    bool IViewerPadSlotsPort.SlotsWork => HotkeysActive;
    string? IViewerPadSlotsPort.PressSlot(int place) => !HotkeysActive ? null : place < HotkeyRules.Entries ? PressHotkey(place) : PressRecentAction(_areaSession!, place - HotkeyRules.Entries);
    HotkeyItemPlan? IViewerPadSlotsPort.PlanOf(string item) => PlanItemHotkey(_areaSession!, item);
    string IViewerPadSlotsPort.SkillName(int skill) => _gameBarContent?.Texts.SkillButtonName(skill) ?? ((SkillBarButton)skill).ToString();
    int? IViewerPadSlotsPort.SpellCost(int spell) { AdoptSpellData(); return AreaHoverDescriptions.SpellRow(_areaSession!, _spellData?.Data, spell)?.Cost; }
    (bool Dead, bool Unconscious) IViewerPadSlotsPort.HeroDown => HeroDownState();
    void IViewerPadSlotsPort.SlotChanged(string? sounds) { _sound.PlayReleasedItemSounds(sounds); if (InventoryOpen) ((IHeroItemsPort)this).ShowStatus(_inventoryPanel!.Holder, string.Empty); }

    AreaHoverIndex? IViewerPadWorldPort.HoverIndex() => HoverIndex();
    TerrainCanvas? IViewerPadWorldPort.WorldCanvas => _canvas;
    IAreaPickLive IViewerPadWorldPort.Pick => new PickLive(this);
    IReadOnlyList<AreaDrawCommand>? IViewerPadWorldPort.AreaMovingCommands() => AreaMovingCommands();
    byte IViewerPadWorldPort.AreaAlphaAt(AreaDrawCommand body, Transform2D transform, int x, int y) => AreaAlphaAt(body, AreaFrames(), transform, x, y);
    bool IViewerPadWorldPort.InPick(AreaDrawCommand body) => !AreaTakenByPc(body) && _areaCompanions?.Absent.Contains(body.Identity!.Value) != true && _canvas?.AreaWallFadeOf(body) is null or AreaWallFade.None;
    AreaObjectKey? IViewerPadWorldPort.PointedAt(Vector2 screen, Func<AreaObjectKey, bool>? spared) => AreaObjectAtScreen(screen, spared: spared ?? (_ => false));
    CellCoord? IViewerPadWorldPort.CellUnder(Vector2 screen) => PressedCell(screen);
    bool IViewerPadWorldPort.AreaRoofHit(Vector2 screen) => AreaRoofHit(screen);
    bool IViewerPadWorldPort.AcceptsCreature(AreaObjectKey creature, ulong mask) => AreaPointerPick.Settle(creature, _areaSession, ShownCastMapNow(), null, mask, _ => false) is not null;
    bool? IViewerPadWorldPort.HeroSees(AreaObjectKey creature) => KnownObjects()?.CritterOf(creature) is { } npc ? AreaAiHostNow()?.HeroSees(npc) : null;
    (long X, long Y)? IViewerPadWorldPort.ActorCell() => _areaSession is null ? null : ActorCell();
    int IViewerPadWorldPort.HeroFacing => _worldActor.State.Facing;
    TerrainRect? IViewerPadWorldPort.HeroBody => _readyActor?.Destination;
    DecodedAreaFrame? IViewerPadWorldPort.PictureOf(AreaDrawCommand body) => body.Identity != TerrainCanvas.ActorSentinel && AreaFrames().TryGetValue(body.Frame, out var frame) ? frame : null;
    bool IViewerPadWorldPort.RingsTarget(AreaObjectKey key, bool hasPlace) => _hoverRing.MarksTarget(key, hasPlace);
    PadHeroMotion IViewerPadWorldPort.HeroMotion => _stickHeld ? PadHeroMotion.Steered : HeroWalking ? PadHeroMotion.Sent : PadHeroMotion.Stands;
    ObjectPressAnswer IViewerPadWorldPort.WouldDo(AreaObjectKey key, ObjectPressKeys keys) => _objectPress.WouldDo(key, keys);
    ObjectPressOutcome IViewerPadWorldPort.PressByKey(AreaObjectKey key, ObjectPressKeys keys) => _objectPress.PressByKey(key, keys);
    bool IViewerPadWorldPort.PressHeld => _worldActor.Session is null || !WorldClickInputOpen || AreaTransferPending || TargetChoiceOpen || _followerPortraits is { MenuShown: true };
    bool IViewerPadWorldPort.AnotherHasTheTurn => HeroCombat.AnotherHasTheTurn;
    bool IViewerPadWorldPort.IsOpenDoor(AreaObjectKey key) => _areaPortals is { } portals && _areaSession is { } session && portals.TryGet(key, out var portal) && portals.Frame(session, portal) != 0;
    bool IViewerPadWorldPort.IsFoe(AreaObjectKey key) => _areaSession is { } session && ((IObjectPressPort)this).Foe(key) is { } target && (AreaHeroAttackerClick.AttacksHero(session, target.Entity) || _aiHost?.HostileToHero(target.Entity) == true);
    bool IViewerPadWorldPort.IsSomebody(AreaObjectKey key) => _objectPress.StrikesSomebody(key);
    AreaObjectPress IViewerPadTargetMenuPort.ObjectPress => _objectPress;
    ViewerFollowerSkills IViewerPadTargetMenuPort.FollowerSkills => _followerSkills;
    AreaHeroCombatHost IViewerPadTargetMenuPort.Combat => HeroCombat;
    bool IViewerPadTargetMenuPort.AlwaysRun => _alwaysRunOption;
    AreaObjectRecord? IViewerPadTargetMenuPort.RowOf(AreaObjectKey key) => _hoverIndex is { } index && index.Contains(key) ? index.Row(key) : null;
    AreaPickPocketStart? IViewerPadTargetMenuPort.PocketStart(AreaObjectKey key) =>
        InventoryActive && KnownObjects()?.CritterOf(key) is { } npc && _areaSession is { } session && AreaAiHostNow() is { } ai && _combatHost is { } combat ? AreaPickPocket.Start(session, ai, combat.Fields(npc), npc) : null;
    void IViewerPadTargetMenuPort.PickPocket(AreaObjectKey key) => PickPocketOn(key);
    string? IViewerPadTargetMenuPort.LockOf(AreaObjectKey key) =>
        (_areaPortals is { } portals && portals.TryGet(key, out var portal) ? portal.Entity : PressedInventoryTarget(key) is { Kind: AreaInventoryTargetKind.Container } container ? InventoryTargetOf(container.Row.Key) : null)
            is { } name && AiPickLockTarget(name) is not null ? name : null;
    bool IViewerPadTargetMenuPort.LockpicksPaid => _areaSession?.QueryActionPointCheck(SessionCombatant.Hero, Arcanum.Simulation.Combat.TurnBasedRules.UseItemCost) == true;
    void IViewerPadTargetMenuPort.PickLock(AreaObjectKey key, string lockpicks, bool myself) => PickLockOn(key, lockpicks, myself);
    AreaObjectRecord? IViewerPadTargetMenuPort.KnownTrapOf(AreaObjectKey key) => KnownTrapOf(key);
    void IViewerPadTargetMenuPort.Disarm(AreaObjectKey key, bool myself) => DisarmOn(key, null, myself);
    PadTurn IViewerPadTurnPort.PlanTurn(Func<IReadOnlyCollection<(AreaObjectKey, CellCoord)>> unseen) { var adapter = HeroAdapter; return new(_heroLive!, adapter, HeroAttackPorts, unseen); }
    void IViewerPadTurnPort.MoveView(Vector2 by) => _camera?.UpdateWorld(WorldAnchor, new(-by.X, -by.Y), actorActive: false, manualActive: true, WorldViewport);
    bool IViewerPadTurnPort.ThrowsWeapon => HeroTakesDefaultThrow();
    Arcanum.Session.Launcher.FightMarksChoice IViewerPadTurnPort.FightMarks => _launcherSettings.FightMarks;
    bool IViewerPadTurnPort.MayWalk => !WorldPressHeld(false) && !TargetChoiceOpen;
    void IViewerPadTurnPort.EndOrders(string why) { CancelPortalApproach(why, keepArmed: true); CancelAreaAttack(why); }
    void IViewerPadTurnPort.Walk(WalkRequest walk) { HeroRequests.Apply(walk); RefreshReadyStatus(); }
    bool IViewerPadWorldPort.Examine(AreaObjectKey key)
    {
        if (_hoverIndex is not { } index || !index.Contains(key) || !ExamineObjectAllows(key, index.Row(key))) return false;
        if (AreaHoverWindow.Kind(index.Row(key).Type) == AreaHoverWindowKind.Scenery && index.Name(key) is { Length: > 0 } name) MarkTownMapByScenery(index.Row(key), name);
        return true;
    }
    (AreaMessageEntry, (AreaLife, bool)?)? IViewerPadWorldPort.ObjectText(AreaObjectKey key) =>
        _hoverIndex is { } index && index.Contains(key) && AreaHoverWindow.Kind(index.Row(key).Type) is not AreaHoverWindowKind.None and var kind && index.Name(key) is { Length: > 0 } name
            && ObjectWindow(key, index.Row(key), kind, name) is { Entry: { } entry } window ? (entry, kind == AreaHoverWindowKind.Critter && !window.Dead ? HoverLife(key) : null) : null;
    void IViewerPadWorldPort.StopHero() { HeroRequests.Apply(new StopRequest(null)); RefreshAreaStatus(); }
    IEnumerable<Rect2> IViewerPadWorldPort.SpeechBoxes() => _floaters is { Bubbles.Count: > 0 } layer ? layer.LayOutBubbles().Select(bubble => bubble.Rect) : [];
    Rect2 IViewerPadWorldPort.WorldView() => GetViewport().GetVisibleRect() is var view && _gameBarPanel is { Visible: true } ? AreaGameBarPanel.FreeRect(view.Size) : view;

    /// <summary>The only place that hides the system's pointer: under the black cover of a rest and over the pad's canvas.</summary>
    private protected void SyncPointer() => Godot.Input.MouseMode = _restHidesCursor || _pad.HidesPointer ? Godot.Input.MouseModeEnum.Hidden : Godot.Input.MouseModeEnum.Visible;

    private protected ControllerFoundation? _controllers { get => _pad._controllers; set => _pad._controllers = value; }
    private protected CanvasLayer? _promptLayer => _pad._promptLayer;
    private protected PanelContainer? _promptPanel => _pad._promptPanel;
    private protected AreaArtTextBlock? _promptArt => _pad._promptArt;
    private protected string _promptShown { get => _pad._promptShown; set => _pad._promptShown = value; }
    private protected AreaTextFonts? _promptFonts { set => _pad._promptFonts = value; }
    private protected Func<double>? _controllerClockForSelfTest { set => _pad._controllerClockForSelfTest = value; }
    private protected Func<int, PadIdentity>? _padIdentityForSelfTest { set => _pad._padIdentityForSelfTest = value; }
    private protected int[]? _hostPadsForSelfTest { get => _pad._hostPadsForSelfTest; set => _pad._hostPadsForSelfTest = value; }
    private protected ControllerFoundation Controllers => _pad.Controllers;
    private protected void ConfigureControllers() => _pad.ConfigureControllers();
    private protected bool PadPauseHeld => _pad.PadPauseHeld;
    private IEnumerable<int> LivePads() => _pad.LivePads();
    private protected bool IgnoredHostPadEvent(InputEvent input) => _pad.IgnoredHostPadEvent(input);
    private void MachinePadConnectionChanged(long id, bool connected) => _pad.MachinePadConnectionChanged(id, connected);
    private protected void ObserveControllerInput(InputEvent input) => _pad.ObserveControllerInput(input);
    private protected void SyncControllerPrompts() => _pad.SyncControllerPrompts();
    private protected void EnsurePromptStrip() => _pad.EnsurePromptStrip();
}
