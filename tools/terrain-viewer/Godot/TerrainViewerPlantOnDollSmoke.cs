using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// A step of <c>pickpocket</c> (ledger R6489-3, R6523-1): a thing of the hero released on a slot of the victim's doll that does not take it goes back without an attempt; on an empty slot that takes it, it is one plant, and the thing lies
    /// in the victim's grid, not on the slot. ARC_AREA_PLANT_DOLL_CAPTURE saves the views under the caller's ignored folder (never committed).
    /// </summary>
    private async Task<string> PlantOnDollStepAsync(AreaInventoryGridArea grid, AreaInventoryPanel panel, GameSessionOwner session, string victim, Action fated, Func<Task> attempted, Func<string, bool> victimHolds)
    {
        void Require(bool value, string why) { if (value) return; GD.Print("ARC-UI-6523 plant on doll FAIL: " + why); throw new InvalidOperationException("ARC-UI-6523 plant on doll"); }
        // frames: a release is a deferred call, which would ask for the skill run
        async Task Frames() { for (var frame = 0; frame < 8; frame++) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); } }
        void Release(string item, EquipmentSlot? worn, EquipmentSlot slot)
        {
            // frames: the skill run of the attempt before ends on the area clock
            for (var frame = 0; frame < 60 && HeroRunsHost() is { SkillRun: not null }; frame++) AreaSmokeFrame();
            Require(HeroRunsHost() is { SkillRun: null }, "the attempt before has ended");
            grid.SetBodyDoll(true);
            grid.SetHeroDoll(worn is not null);
            grid.PressAt(worn is { } from ? CentreOf(AreaHeroDollToggle.SlotRects[from]) : AreaInventoryGridArea.CellCentre(panel.ViewForSelfTest!.Grid.First(entry => entry.Entity == item).Slot));
            Require(grid.Held is { Partner: false } held && held.Entity == item, $"a press lifts {item}");
            _lastPickPocket = null;
            _itemSounds.Clear();
            grid.ReleaseAt(CentreOf(AreaLootArtLayout.BodySlotRects[slot]));
        }
        SessionInventoryItem Lying(string item) => session.QueryNpcHolder(victim)!.Value.Holder.Items.Single(held => held.Entity == item);
        panel.Render(InventoryView(victim), "plant on the doll"); // the steps before may have moved things without the window
        var things = panel.ViewForSelfTest!.Grid.Select(entry => (entry.Entity, Worn: (EquipmentSlot?)null))
            .Concat(session.QueryEquipment().Worn.Where(entry => entry.Entity is not null).Select(entry => (Entity: entry.Entity!, Worn: (EquipmentSlot?)entry.Slot))).ToArray();
        (string Item, EquipmentSlot? Worn, EquipmentSlot Slot)? Find(bool takes) => things.SelectMany(thing => AreaLootArtLayout.BodySlotRects.Keys.Select(slot => (thing.Entity, thing.Worn, slot)))
            .Where(offer => AreaHolderWear.Takes(session, _inventoryHost!, victim, _inventoryHost!.Wearable(session, offer.Entity, _areaKitWear), offer.slot) == takes)
            .OrderByDescending(offer => _inventoryHost!.Wearable(session, offer.Entity, _areaKitWear) is not null)
            .Cast<(string, EquipmentSlot?, EquipmentSlot)?>().FirstOrDefault();
        var driven = 0;
        var parts = new List<string>();
        try
        {
            if (Find(takes: false) is not { } wrong) parts.Add("a refused slot not driven");
            else
            {
                Release(wrong.Item, wrong.Worn, wrong.Slot);
                var version = session.Version;
                await Frames();
                await SavePlantViewAsync("refused");
                Require(_lastPickPocket is null && !_pickPocketTrying && HeroRunsHost() is { SkillRun: null } && session.Version == version && InventoryOpen, $"{wrong.Slot} does not take {wrong.Item}: no attempt, revision {version.Revision} -> {session.Version.Revision}, {_inventoryStatus}");
                RequireHeardItemSounds("a slot of the victim that refuses the thing", $"drop {wrong.Item}");
                parts.Add($"{(AreaHolderWear.Filled(session, victim, wrong.Slot) ? "filled" : "unfit")} {wrong.Slot} refused {wrong.Item}");
                driven++;
            }
            if (Find(takes: true) is not { } fits) parts.Add("a fitting slot not driven (the victim can wear nothing of the hero's on an empty slot)");
            else
            {
                fated();
                Release(fits.Item, fits.Worn, fits.Slot);
                await attempted();
                grid.SetBodyDoll(false);
                await SavePlantViewAsync("planted");
                Require(_lastPickPocket is { Result: { FateUsed: true, Moved: 1 } }, $"a release on {fits.Slot} is one plant: {_inventoryStatus}");
                Require(victimHolds(fits.Item) && !Lying(fits.Item).Facts.Worn, $"{fits.Item} lies in the victim's grid, not on {fits.Slot}");
                parts.Add($"{fits.Slot} planted from {fits.Worn?.ToString() ?? "grid"}, not worn");
                driven++;
            }
        }
        finally { grid.SetBodyDoll(false); grid.SetHeroDoll(false); }
        Require(driven > 0, "neither a refused nor a fitting slot was found: " + string.Join("; ", parts));
        return "PASS " + string.Join("; ", parts);
    }

    private async Task SavePlantViewAsync(string name)
    {
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_PLANT_DOLL_CAPTURE") is not { Length: > 0 } folder) return;
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = GetViewport().GetTexture().GetImage();
        if (image.SavePng(System.IO.Path.Combine(folder, $"plant-doll-{name}.png")) != Error.Ok) throw new InvalidOperationException("ARC_AREA_PLANT_DOLL_CAPTURE");
    }
}
