using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-365 (technology audit slice T-g; ledger IA1–IA16): the item aiming cursor. ARC-DEV-4455 (viewer rules slice S1b): its decisions (the mask and begin, the apply, the use at once, the trap devices, the
// healing kit, the use goals' cells) live in Arcanum.World (AreaItemAimHost over the narrow IItemAimLive) and the quest kit runs the same code; what stays here is the pixel pick, the interface mode 16, the
// inventory window and the status line (ViewerItemAimLive below).
public partial class TerrainViewerApp
{
    private AreaItemAimHost? _itemAimHost;
    private AreaItemAimHost ItemAimHost => _itemAimHost ??= new(new ViewerItemAimLive(this));

    /// <summary>The open item cursor, or null.</summary>
    private AreaItemAim? _itemAiming => ItemAimHost.Current;
    // The last aim's refusal, press or apply, for the self-test and the status line.
    private string? _itemAimLast => ItemAimHost.Last;
    internal string? ItemAimLastForSelfTest => _itemAimLast;
    internal (string Item, ulong Mask)? ItemAimingForSelfTest => _itemAiming is { } aim ? (aim.Item, aim.Mask) : null;

    /// <summary>The item cursor or armed lockpicks hold interface mode 16.</summary>
    private bool ItemTargetOpen => _lockpickArmed is not null || _itemAiming is not null;

    private (SessionSpellCaster Caster, SessionItemTileUse Use)? _itemTileUse;

    private SessionItemTileUse? ItemTileUseNow()
    {
        if (SpellCasterNow() is not { } caster || _readyArea is not { } area) return null;
        if (_itemTileUse is { } known && ReferenceEquals(known.Caster, caster)) return known.Use;
        var use = new SessionItemTileUse(caster, new AreaCombatWorld(area.Snapshot.RuntimeMap, AreaScanCritters, AreaCombatantFacts));
        _itemTileUse = (caster, use);
        return use;
    }

    private void OpenItemAiming(string item, AreaItemUseFacts facts) => ItemAimHost.Open(item, facts);

    private void ItemAimNotice(string text) => ItemAimHost.Notice(text);

    /// <summary>The leave step of mode 16: the item cursor's and the armed lockpicks' state goes, and the inventory window stops picking.</summary>
    private void ClearItemTarget()
    {
        _lockpickArmed = null; ItemAimHost.Clear(); _hoverStamp = null;
        if (_inventoryPanel is not null) _inventoryPanel.TargetPicking = false;
    }

    /// <summary>
    /// ARC-MAGIC-1128 (IA6, the mode-16 branch of the inventory window's press, 0x575FA0 → 0x571CB0): an item of the window picked while the item cursor stands over it. The area test of the item's slot-0 spell runs as for a
    /// click in the game view; a target that passes is applied (an item of the hero's pack is at the hero's tile, in range: the use at once).
    /// </summary>
    private void ItemAimInventoryPick(AreaItemAim aim, string item)
    {
        if (HeroLyingDown || AnotherHasTheTurn || AreaTransferPending) { ItemAimNotice("the hero cannot act now"); return; }
        if (SpellCasterNow() is not { } caster || aim.Spell is not { } spell) { ItemAimNotice("not a valid target"); return; }
        var pick = caster.PickTarget(SessionSpellCaster.Hero, spell, aim.Mask, item, null);
        GD.Print($"ARC-MAGIC-1128 inventory-pick item-cursor={aim.Item} item={item} passes={pick.Test.Passes} reason=0x{pick.Test.Reason:X}");
        if (!pick.Test.Passes) { ItemAimRefused(pick); return; }
        ItemAimHost.Apply(aim, pick.Object?.Id, pick.Tile, false, false);
    }

    private void ItemAimRefused(SpellPick pick) => ItemAimHost.Refused(pick);

    /// <summary>The cursor's pick (0x4F2830 → 0x4F28A0, IA6; SU15–SU19): the object under the pointer (seeing through what the mask spares), the objects on the tile under it, the tile; a spell's mask is tested by the spell's
    /// BEGIN area, any other mask passes any object (and a tile only when the mask has the tile bit, IA3). Null when there is no cast host or no pointer target.</summary>
    private SpellPick? ItemAimPick(AreaItemAim aim, Vector2 screen)
    {
        if (SpellCasterNow() is not { } caster || _spellCastMap is null || _canvas is null || _worldActor.Session is not AreaGridSession grid) return null;
        var spared = caster.PickSpared(SessionSpellCaster.Hero, aim.Mask);
        var at = AreaObjectAtScreen(screen, spared: key => SpellPickId(key) is { } id && spared(id)) is { } found ? SpellPickId(found) : null;
        var chart = _canvas.GetGlobalTransformWithCanvas().AffineInverse() * screen;
        SpellLocation? tile = null;
        if (AreaCellPicking.Pick(new(chart.X, chart.Y)) is { } cell)
        {
            var world = grid.Chart.ToWorld(cell);
            tile = new SpellLocation(checked((uint)world.X), checked((uint)world.Y));
        }
        return ItemAimHost.PickAt(aim, at, tile);
    }

    private SpellPick? ItemAimPickAt(AreaItemAim aim, string? at, SpellLocation? tile) => ItemAimHost.PickAt(aim, at, tile);

    /// <summary>A left press while the item cursor is open (the mode-16 branch of 0x54DE50, IA6).</summary>
    private void ItemAimClick(Vector2 screen, bool ctrl, bool shift)
    {
        if (_itemAiming is not { } aim) return;
        ItemAimHost.Press(ItemAimPick(aim, screen), ctrl, shift);
    }

    private void ApplyItemAim(AreaItemAim aim, string? target, SpellLocation tile, bool ctrl, bool shift) => ItemAimHost.Apply(aim, target, tile, ctrl, shift);

    // ---- the item use goals 39 and 41 (the hero's table ports) ----

    private CellCoord? ItemAimObjectCell(string target) => ItemAimHost.ObjectCell(target);
    private CellCoord? ItemAimApproach(string target, int range) => ItemAimHost.Approach(target, range);
    internal CellCoord? ItemTileApproach(CellCoord tile, int range) => ItemAimHost.TileApproach(tile, range);

    /// <summary>The last node of goal 39 (0x428CD0): the use of the item on the object is asked for.</summary>
    internal void HeroUseItem(string item, string target) => ItemAimHost.AskUse(item, target);

    /// <summary>The last node of goal 41 (0x429040): the use of the item on the tile is asked for.</summary>
    internal void HeroUseItemOnTile(string item, CellCoord tile) => ItemAimHost.AskUseOnTile(item, tile);

    /// <summary>The frame's safe point of the item use goals. Also run before a save.</summary>
    private void ProcessItemUsePending() => ItemAimHost.ProcessPending();

    /// <summary>The viewer's side of the item aiming host: the cast host and item facts of the shown map, the interface mode 16, the inventory window and the status line.</summary>
    private sealed class ViewerItemAimLive(TerrainViewerApp app) : IItemAimLive
    {
        public GameSessionOwner? Session => app._areaSession;
        public bool InventoryReady => app._inventoryHost is not null;
        public SessionSpellCaster? Caster => app.SpellCasterNow();
        public AreaSpellCastMap? CastMap => app._spellCastMap;
        public SessionSpellRecord[]? Records => app.SpellRecordsNow();
        public SessionItemSpells? ItemSpells(string item) => app.HeroItemSpells(item);
        public SessionItemTileUse? ItemTileUse => app.ItemTileUseNow();
        public ISessionItemTriggers? ItemTriggers => app.ItemTriggersNow();
        public AreaItemUseFacts? UseFacts(string item) => app._inventoryHost?.UseFacts(app._areaSession!, item, app._areaKitUse);
        public SessionHealingItem? HealingItem(string item) => app._inventoryHost!.HealingItem(app._areaSession!, item, app._areaKitHealing);
        public string ItemName(string item) => app._inventoryHost!.ItemName(app._areaSession!, item, app._hoverNames?.Catalog);
        public HeroRequestHost Requests => app.HeroRequests;
        public AreaHeroRunsHost? Runs => app.HeroRunsHost();

        public bool WindowOpen => app.InventoryOpen && app.InventoryActive;
        public void CloseWindow() => app.EndInventory();
        public void WindowStatus(string text)
        {
            app._inventoryStatus = text;
            app._inventoryPanel!.Render(app.InventoryView(app._inventoryPanel.Holder), text);
        }
        public bool OpenCursor(bool overInventory)
        {
            if (!app.OpenTargetMode(InterfaceMode.ItemTarget, _ => app.ClearItemTarget(), overInventory)) return false;
            if (overInventory) app._inventoryPanel!.TargetPicking = true;
            app._hoverStamp = null;
            return true;
        }
        public void CloseCursor() => app.CloseTargetMode(InterfaceMode.ItemTarget);
        public void CancelOrders(string why) { app.CancelPendingOrder(why); app.CancelSpellTargeting(why); }
        public bool ShiftHeld => Godot.Input.IsKeyPressed(Key.Shift);
        public (bool Dead, bool Unconscious) HeroDown => app.HeroDownState();
        public void Notice(string text) { app._portalNotice = text; app.RefreshAreaStatus(); }
        public string? PostNoTarget(int message)
        {
            var text = AreaSpellCasting.Message(app._spellData?.Data?.Texts, message);
            app.PostSpellMessage(text);
            return text;
        }

        public string? ItemUseScript(string item, bool reading, string? target) => app.ItemUseScript(item, reading, target);
        public void ReadItem(string item, bool scriptRan) => app.ReadItem(item, scriptRan);
        public void ArmLockpick(string item) => app.ArmLockpick(item);
        public AreaItemScriptHost? ItemScripts() => app._inventoryHost?.ItemScripts(app._areaSession!);
        public void PostScriptLines(IEnumerable<SessionScriptMessage> lines) => app.PostScriptLines(lines);
        public bool ChargeAction(int cost, string why) => app.ChargeHeroAction(cost, why);
        public bool InTurnBasedRound => app.InTurnBasedRound;
        public void SyncInventory() => app.SyncAreaInventory();
        public void UsedItem(string item, AiItemUseStep step, string message) => app._lastItemUse = (item, AreaItemUseGate.Use, step, message);
        public ISessionCombatWorld? CombatWorld => app.CombatWorldOrNull();
        public void ResumeLoadedRound() => app.ResumeLoadedRound();
        public void HealShown(string message)
        {
            if (app.InventoryOpen && app.InventoryActive)
            {
                var holder = app._inventoryPanel!.Holder;
                app._inventoryStatus = message;
                app._inventoryPanel.Render(app.InventoryView(holder), message);
            }
            app.RefreshReadyStatus();
        }

        public AreaUseScriptHost? UseHost => app._readyArea is { } area ? app.UseScriptHost(area.Snapshot) : null;
        public AreaTraps? Traps => app.AreaTrapsNow();
        public IReadOnlyList<Arcanum.Data.Area.AreaObjectRecord>? MapRows => app._readyArea?.Snapshot.Objects;
        public IReadOnlyList<string> TrapDeviceAlarm() => app._aiHost?.TrapDeviceAlarm() ?? [];

        public AreaGridSession? Grid => app._worldActor.Session as AreaGridSession;
        public CellCoord? ApproachCell(AreaGridSession grid, long x, long y, int range) => app.ApproachCell(grid, x, y, range);

        public void Log(string line) => GD.Print(line);
    }
}
