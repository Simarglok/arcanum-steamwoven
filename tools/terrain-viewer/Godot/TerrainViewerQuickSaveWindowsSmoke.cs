using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Items;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// F7 over the inventory family (R6914-1 to R6914-6), the last part of the stage inv-ui, since each case loads its save: the windows and what stands over them close, the save is written, and the
// loaded game holds the items, the coins and the container's goods as they were. A refused F7 leaves the window and the cursor open. The steal window is in the pick pocket stage.
public partial class ViewerToolsApp
{
    private async Task RunQuickSaveWindowStepsAsync(List<string> steps)
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-UI-6914 inv-ui quick save FAIL: " + why);
            throw new InvalidOperationException("AREA_INV_UI_QUICK_SAVE_FAILED");
        }
        async Task Frames(int count = 2) { for (var i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        string State() => $"stack {StackText()} status={_quickSaveStatus} notice={_inventoryStatus}";
        if (AnyWindowOpen) CloseOtherInterfaceWindows();
        CancelTargetModes("the quick save steps");
        await Frames();
        var crate = QuantityStillCrate(_areaSession!).Entity;
        var ammo = _areaSession!.QueryHeroGrid().Items.Select(held => held.Entity).FirstOrDefault(item => _areaSession!.QueryAmmo(item) is { Units: > 1 }) ?? QuantityStillAmmo(_areaSession!);
        string Holdings(GameSessionOwner session) => $"gold={session.QueryGold()} grid={string.Join(",", session.QueryHeroGrid().Items.Select(held => $"{held.Entity}@{held.Slot}x{session.QueryAmmo(held.Entity)?.Units}"))} "
            + $"worn={string.Join(",", session.QueryEquipment().Worn.Select(worn => $"{worn.Slot}:{worn.Entity}"))} "
            + $"crate={string.Join(",", session.QueryMapInventory(new SessionMapId(CurrentAreaMap))!.Holders.Single(holder => holder.Entity == crate).Items.Select(item => item.Entity).Order(StringComparer.Ordinal))}";

        // ARC_AREA_QUICK_SAVE_CAPTURE=<prefix> also saves each case's screen before and after the key as <prefix>-<case>-<step>.png, and keeps the save's own preview, for the graphics report.
        async Task Capture(string name, string step)
        {
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_QUICK_SAVE_CAPTURE") is not { Length: > 0 } prefix) return;
            await Frames(3);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            var file = $"{prefix}-{name.Replace(' ', '-')}-{step}";
            Require(image.SavePng(file + ".png") == Error.Ok, "the picture was written");
            if (SaveLibrary.ReadThumbnail(GameSaveLibrary.AutoName) is { } preview) System.IO.File.WriteAllBytes(file + "-preview.png", preview);
        }

        async Task Saves(string name, Action open, string stack)
        {
            open();
            await Frames();
            Require(StackText() == stack, $"{name}: the window is open: {State()}");
            var before = Holdings(_areaSession!);
            // A refusal: the window, the cursor and the slot stay.
            var slot = SaveLibrary.AutoSlot;
            if (slot.Exists) System.IO.File.Delete(slot.Path);
            _worldReloadPending = true;
            try { QuickKey(Key.F7); } finally { _worldReloadPending = false; }
            Require(StackText() == stack && !slot.Exists && _quickSaveStatus?.StartsWith("F7 save refused", StringComparison.Ordinal) == true, $"{name}: a refused F7 closes nothing: {State()}");
            await Capture(name, "1-before-key");
            QuickKey(Key.F7);
            await Capture(name, "2-after-key");
            Require(StackText() == "Game" && !AnyWindowOpen && !TargetCursorOpen && _inventoryPanel is not { TargetPicking: true } && AskingQuantityHost is null && WindowPanelsMatchStack && TargetsMatchStack
                && slot.Exists && _quickSaveStatus?.StartsWith("F7 quick saved", StringComparison.Ordinal) == true, $"{name}: F7 closed it and saved: {State()}");
            Require(_gameCursorItem is null && Holdings(_areaSession!) == before, $"{name}: the save moved nothing: {before} -> {Holdings(_areaSession!)}");
            var running = _areaSession;
            QuickKey(Key.F8);
            Require(_mapHandoff is not null || _quickSaveStatus?.StartsWith("F8 quick loaded", StringComparison.Ordinal) == true, $"{name}: F8 loaded: {State()}");
            if (_mapHandoff is not null) await (_lastLoad ?? Task.CompletedTask);
            await Frames();
            Require(!ReferenceEquals(running, _areaSession) && StackText() == "Game" && Holdings(_areaSession!) == before, $"{name}: the loaded game holds the same: {before} -> {Holdings(_areaSession!)}");
        }

        await Saves("inventory", () => OpenInventory(), "Game>Inventory");
        await Saves("inventory with an item in the hand", () => { OpenInventory(); _inventoryPanel!.Hold(new(ammo, null, 0)); }, "Game>Inventory");
        await Saves("inventory under an item cursor", () => { OpenInventory(); Require(OpenTargetMode(InterfaceMode.ItemTarget, overInventory: true), "the item cursor opened"); }, "Game>Inventory>ItemTarget");
        // Spell 9 identifies an item, so its cursor stands over the inventory or a loot window.
        var identify = SpellRecordsNow()?.FirstOrDefault(record => record.Data.Number == 9 && record.Areas.Length > 0);
        Require(identify is not null, "the game data has spell 9");
        void Aim(string? holder)
        {
            OpenInventory(holder);
            Require(OpenSpellTargeting(new(9, identify!, identify!.Areas[0].Targets), overInventory: true) && _spellTargeting is not null && _inventoryPanel!.TargetPicking, "the spell cursor opened: " + _spellNotice);
        }
        await Saves("inventory under a spell cursor", () => Aim(null), "Game>Inventory>SpellTarget");
        await Saves("loot under a spell cursor", () => Aim(crate), "Game>Loot>SpellTarget");
        await Saves("loot", () => OpenInventory(crate), "Game>Loot");
        await Saves("barter", () => { AdoptBarterData(); OpenBarterWindow(QuantityStillBarter()); }, "Game>Barter");
        await Saves("barter with a question", () =>
        {
            AdoptBarterData(); OpenBarterWindow(QuantityStillBarter());
            BarterDrop(new(AreaInventoryDropKind.Sell, new(ammo, null, 0)));
        }, "Game>Barter>QuantityPicker");
        foreach (var kind in new[] { ItemServiceKind.Identify, ItemServiceKind.Repair })
            await Saves(kind.ToString().ToLowerInvariant(), () => { AdoptBarterData(); OpenItemServiceWindow(new(QuantityStillBarter(), kind, () => null)); },
                "Game>" + (kind == ItemServiceKind.Identify ? InterfaceMode.InventoryKind5 : InterfaceMode.InventoryKind6));
        steps.Add("F7 closes the inventory, loot, barter and item service windows with what stands over them and saves");
    }
}
