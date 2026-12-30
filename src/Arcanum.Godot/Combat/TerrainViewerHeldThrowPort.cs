using Arcanum.Data.Area;
using Arcanum.Data.Messages;
using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// The client's side of the item on the game cursor and of the hero's throw: what ViewerCursorItem, ViewerHeroThrow and ViewerHeroItems ask back, and the old names, which only pass on to them. New code goes into those classes.
public partial class TerrainViewerApp : ICursorItemPort, IHeroThrowPort, IHeroItemsPort
{
    bool IInventoryWindowPort.InventoryOpen => InventoryOpen;
    bool IInventoryWindowPort.InventoryActive => InventoryActive;
    string? IInventoryWindowPort.InventoryHolder => _inventoryPanel?.Holder;
    AreaInventoryHost? IInventoryWindowPort.InventoryHost => _inventoryHost;
    ObjectDescriptionCatalog? IInventoryWindowPort.Names => _hoverNames?.Catalog;
    AreaInventoryView IInventoryWindowPort.InventoryView(string? holder) => InventoryView(holder);
    void ICursorItemPort.ShowInventoryStatus(string text) { _inventoryStatus = text; _inventoryPanel!.Render(InventoryView(null), text); }
    void ICursorItemPort.EndInventory() => EndInventory();
    void ICursorItemPort.AskQuantity(AreaQuantityMove move) => AskQuantity(move);
    SessionItemKind ICursorItemPort.GoldPileKind() => GoldPileKind();
    void ICursorItemPort.CancelTargetModes(string why) => CancelTargetModes(why);
    bool ICursorItemPort.WorldModal => WorldModal;
    bool ICursorItemPort.ConversationOpen => ConversationOpen;
    bool ICursorItemPort.AnotherHasTheTurn => AnotherHasTheTurn;
    bool ICursorItemPort.WorldClickInputOpen => WorldClickInputOpen;
    bool ICursorItemPort.OnMessageScroll(Vector2 at) => GameBarActive && _gameBarPanel!.MessageLog.ScrollAreaAt(at);
    bool ICursorItemPort.OutsideGameViewWindow(Vector2 at) => OutsideGameViewWindow(at);
    AreaHeroRunsHost? ICursorItemPort.HeroRunsHost() => HeroRunsHost();
    bool ICursorItemPort.ThrowPlaying => ThrowPlaying;
    void ICursorItemPort.RefreshAreaStatus() => RefreshAreaStatus();
    void IInventoryWindowPort.RefreshReadyStatus() => RefreshReadyStatus();

    void IHeroItemsPort.ShowStatus(string? holder, string text) { _inventoryStatus = text; _inventoryPanel!.Render(InventoryView(holder), text); }
    ISessionItemTriggers? IHeroItemsPort.ItemTriggersNow() => ItemTriggersNow();
    EquipmentMutationResult IHeroItemsPort.HeroWear(GameSessionOwner session, string item, EquipmentSlot slot, SessionWearableItem wearable, ISessionItemTriggers? triggers) => HeroWear(session, item, slot, wearable, triggers);
    AreaItemDescription? IHeroItemsPort.Describe(GameSessionOwner session, string item, bool examine) => DescriptionOf(session, item, examine);
    SessionItemKind? IHeroItemsPort.KindOf(GameSessionOwner session, string item) => InventoryItemKind(session, item);
    (SessionSpellCaster Caster, int Spell, ulong Mask)? IHeroItemsPort.ChoiceOfThing => SpellCasterNow() is not { } caster ? null
        : _itemAiming is { Spell: { } spell } aim ? (caster, spell, aim.Mask) : _spellTargeting is { } targeting ? (caster, targeting.Spell, targeting.Mask) : null;
    string IHeroItemsPort.ChoiceNotice => _itemAiming is null ? _spellNotice ?? "" : _portalNotice;
    void IHeroItemsPort.ForgetChoiceNotice() { if (_itemAiming is null) ForgetSpellNotice(); else ForgetPortalNotice(); }

    AreaInventoryHost? IHeroThrowPort.InventoryHost => _inventoryHost;
    AreaCombatHost? IHeroThrowPort.CombatHost => _combatHost;
    ObjectDescriptionCatalog? IHeroThrowPort.Names => _hoverNames?.Catalog;
    AreaPrototypeItems? IHeroThrowPort.PrototypeItems() => PrototypeItems();
    Arcanum.Data.Combat.CombatFields? IHeroThrowPort.InventoryItemRow(string item) => InventoryItemRow(item);
    uint? IHeroThrowPort.ArtNow(AreaObjectRecord row) => Number(row, CurrentArtSlot);
    AreaProjectileFlights IHeroThrowPort.Flights => Flights;
    IHeroStrikeLive IHeroThrowPort.HeroAttackPorts => HeroAttackPorts;
    AreaHeroRunsHost? IHeroThrowPort.HeroRunsHost() => HeroRunsHost();
    HeroRequestHost IHeroThrowPort.HeroRequests => HeroRequests;
    void IHeroThrowPort.DropWorkForThrow()
    {
        CancelAreaAttack("a throw replaced it");
        CancelTalkApproach("a throw replaced it"); CancelAreaUseApproach("a throw replaced it"); CancelInventoryApproach("a throw replaced it");
        // The throw goal replaces the walk (the hero throws from the cell it stands on).
        StopWorldRoute("ROUTE_REPLACED_BY_THROW");
    }
    void IHeroThrowPort.EndThrowRun(string reason) => _heroRunsHost.Last?.EndThrow(reason);
    int? IHeroThrowPort.HeroDefaultThrowWeight() => HeroDefaultThrowWeight();
    Func<string, IReadOnlyList<int>?>? IHeroThrowPort.HeroSpareScripts() => HeroSpareScripts();
    bool IHeroThrowPort.ChargeHeroAction(int cost, string what) => ChargeHeroAction(cost, what);
    string IHeroThrowPort.TurnBasedNotice => _turnBasedNotice;
    void IHeroThrowPort.HeroThrowOutOfAmmunition(SessionHeroThrowResult result, AreaObjectRecord? aimed) => HeroThrowOutOfAmmunition(result, aimed);
    TerrainCanvas? IHeroThrowPort.Canvas => _canvas;
    AreaObjectKey? IHeroThrowPort.AreaObjectAtScreen(Vector2 screen) => AreaObjectAtScreen(screen);
    CellCoord? IHeroThrowPort.PressedCell(Vector2 screen) => PressedCell(screen);
    bool IHeroThrowPort.IsAreaCompanion(AreaObjectKey key) => IsAreaCompanion(key);
    CellCoord IHeroThrowPort.NpcCell(AreaObjectRecord row) => NpcCell(row);
    CellCoord? IHeroThrowPort.LiveCell(GameSessionOwner owner, AreaObjectRecord row) => LiveCell(owner, row);
    CellCoord IHeroThrowPort.HeroCellNow(AreaGridSession session) => HeroCellNow(session);
    (long X, long Y)? IHeroThrowPort.ActorCell() => ActorCell();
    bool IHeroThrowPort.WorldModal => WorldModal;
    bool IHeroThrowPort.ConversationOpen => ConversationOpen;
    long IHeroThrowPort.WorldMilliseconds() => WorldMilliseconds();
    void IHeroThrowPort.PublishWorldSelection() => PublishWorldSelection();
    SessionSpellCaster? IHeroThrowPort.SpellCasterNow() => SpellCasterNow();
    void IHeroThrowPort.PostScriptLines(IEnumerable<SessionScriptMessage> lines) => PostScriptLines(lines);
    void IHeroThrowPort.QueueScriptEyeCandies(IEnumerable<ScrEyeCandy> candies) => QueueScriptEyeCandies(candies);
    void IHeroThrowPort.SyncAreaInventory() => SyncAreaInventory();
    void IHeroThrowPort.RefreshAreaStatus() => RefreshAreaStatus();

    private protected ViewerCursorItem.GameCursorItem? _gameCursorItem { get => _cursorItem._gameCursorItem; set => _cursorItem._gameCursorItem = value; }
    private protected string? _heldThrowNotice => _cursorItem._heldThrowNotice;
    private AreaDefaultThrow _defaultThrow => _cursorItem._defaultThrow;
    private protected void LiftToGameCursor(string item, string source) => _cursorItem.LiftToGameCursor(item, source);
    internal string? HoldItemOnGameCursor(string item, string source) => _cursorItem.HoldItemOnGameCursor(item, source);
    private void FinishStackLift(AreaQuantityMove move, int count) => _cursorItem.FinishStackLift(move, count);
    private protected void PutBackGameCursorItem(string why) => _cursorItem.PutBackGameCursorItem(why);
    private protected void ProcessGameCursorItem() => _cursorItem.ProcessGameCursorItem();
    private protected void GameCursorRightRelease() => _cursorItem.GameCursorRightRelease();
    private bool GameCursorThrowPending => _cursorItem.GameCursorThrowPending;
    private string HeldThrowStatus() => _cursorItem.HeldThrowStatus();

    private protected SessionHeroThrowResult? _lastHeldThrowForSelfTest { get => _heroThrow._lastHeldThrowForSelfTest; set => _heroThrow._lastHeldThrowForSelfTest = value; }
    internal List<(int Prototype, bool Played)> HeroThrowSwingsForSelfTest => _heroThrow.HeroThrowSwingsForSelfTest;
    internal List<int> ProjectileStepsForSelfTest => _heroThrow.ProjectileStepsForSelfTest;
    private bool ThrowPlaying => _heroThrow.ThrowPlaying;
    private void GameCursorPress(Vector2 screen) => _heroThrow.GameCursorPress(screen);
    private protected (CellCoord Tile, AreaObjectKey? Pressed)? HeldThrowPressAt(Vector2 screen, AreaGridSession grid) => _heroThrow.HeldThrowPressAt(screen, grid);
    internal bool ThrowGameCursorItem(CellCoord tile, AreaObjectKey? pressed = null) => _heroThrow.ThrowGameCursorItem(tile, pressed);
    private bool TryDefaultThrowClick(AreaCombatTarget target) => _heroThrow.TryDefaultThrowClick(target);
    private bool TryDefaultThrowObjectClick(AreaObjectRecord row, string entity) => _heroThrow.TryDefaultThrowObjectClick(row, entity);
    private bool TryDefaultThrowStart(AttackGoal goal) => _heroThrow.TryDefaultThrowStart(goal.Target, goal.Row, goal.Entity);
    internal Arcanum.Simulation.Ai.AiAttackSwing? HeroBeginThrow(string item, CellCoord tile) => _heroThrow.HeroBeginThrow(item, tile);
    internal bool HeroThrowItem(string item, CellCoord tile) => _heroThrow.HeroThrowItem(item, tile);
    internal void HeroThrowEnds(string item, Arcanum.Simulation.Ai.AiExecutorReason reason) => _heroThrow.HeroThrowEnds(item, reason);
    private void ProcessHeroThrow() => _heroThrow.ProcessHeroThrow();
    private void EndHeroThrow(string why) => _heroThrow.EndHeroThrow(why);
    private protected SessionHeroThrowResult? PerformHeroThrow(ViewerCursorItem.GameCursorItem held, CellCoord tile, AreaObjectKey? pressed = null) => _heroThrow.PerformHeroThrow(held, tile, pressed);

    // An NPC's cell now (one the AI walked stands on its own cell, ARC-WORLD-092).
    private CellCoord NpcCell(AreaObjectRecord row) => LiveWorldCell(row) is var (x, y) ? new(checked((int)x), checked((int)y)) : default;

    private protected SessionRepairResult? _lastRepair => _heroItems.LastRepair;
    private protected void RepairItem(string item) => _heroItems.Repair(item);
    private protected void WearItem(string item, EquipmentSlot slot) => _heroItems.Wear(item, slot);
    private protected void TakeOffItem(EquipmentSlot slot) => _heroItems.TakeOff(slot);
}
