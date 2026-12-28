using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Sound;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>The item sounds asked for since the last call, in order ("lift" the pickup sound, "drop" the drop sound), are exactly <paramref name="expected"/>; they count without a sound output too (ledger ARC-UI-6260).</summary>
    private void RequireItemSounds(string what, params string[] expected) => CompareItemSounds(what, false, expected);

    /// <summary>The same, over the player's data: each of them also names a sound that plays.</summary>
    private void RequireHeardItemSounds(string what, params string[] expected) => CompareItemSounds(what, true, expected);

    private void CompareItemSounds(string what, bool heard, string[] expected)
    {
        var mute = heard ? _itemSounds.Where(sound => sound.Id is null).Select(sound => sound.Item).ToArray() : [];
        var asked = _itemSounds.Select(sound => $"{(sound.Action == ItemSoundAction.Pickup ? "lift" : "drop")} {sound.Item}").ToArray();
        _itemSounds.Clear();
        if (mute.Length > 0) throw new InvalidOperationException($"ARC-UI-6260 item sounds, {what}: no sound id for {string.Join(", ", mute)}");
        if (!asked.SequenceEqual(expected)) throw new InvalidOperationException($"ARC-UI-6260 item sounds, {what}: [{string.Join(", ", asked)}], expected [{string.Join(", ", expected)}]");
    }

    /// <summary>An item of the hero's on the game cursor, the sounds asked for so far forgotten; null when the hero holds none that can be lifted (ledger ARC-UI-6493).</summary>
    private string? HoldForPutBackSounds(GameSessionOwner session)
    {
        var held = session.QueryHeroKit().Select(item => item.Entity).Concat(session.QueryPcInventory().Select(item => item.Entity)).FirstOrDefault(item => HoldItemOnGameCursor(item, "smoke") is null);
        _itemSounds.Clear();
        return held;
    }

    /// <summary>
    /// The holder's item over the hero's doll in the loot window: <paramref name="item"/>, taken from the body before, is laid back, goes back from a slot it does not fit with one drop sound, and over a filled slot of its own
    /// swaps, the occupant coming onto the cursor with its pickup sound. The hero wears its old item again at the end and holds <paramref name="item"/>.
    /// </summary>
    private async Task<string> LootSwapSoundsAsync(AreaInventoryGridArea grid, AreaInventoryPanel panel, GameSessionOwner session, string body, string item)
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-UI-6260 loot swap: " + why); }
        // frames: a release reaches the app by a deferred call, within a few frames
        async Task Frames() { for (var frame = 0; frame < 4; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        var slots = _inventoryHost!.Wearable(session, item, _areaKitWear) is { } wearable ? AreaInventoryHost.WearSlots(wearable) : [];
        var worn = session.QueryEquipment().Worn.FirstOrDefault(entry => slots.Contains(entry.Slot));
        if (worn?.Entity is not { } old) return $"not driven ({item} meets no worn item)";
        var given = AreaLootMoves.Give(session, _inventoryHost, body, item, _areaKitGridMove, ItemTriggersNow());
        Require(AreaInventoryHost.Moved(given), "the item is laid back: " + given.Failure);
        panel.Render(InventoryView(body), "laid back");
        var laid = panel.ViewForSelfTest!.LootGrid.FirstOrDefault(entry => entry.Entity == item);
        Require(laid is not null && AreaLootArtLayout.ItemRect(laid, grid.LootScroll) is not null, "the item is in the body's shown rows");
        var at = CentreOf(AreaLootArtLayout.ItemRect(laid!, grid.LootScroll)!.Value);
        await Frames();
        grid.SetBodyDoll(false); grid.SetHeroDoll(true);
        Require(grid.HeroDoll, "the hero's doll shows");
        _itemSounds.Clear();
        var wrong = slots.Contains(EquipmentSlot.Boots) ? EquipmentSlot.Helmet : EquipmentSlot.Boots;
        grid.PressAt(at); grid.ReleaseAt(CentreOf(AreaHeroDollToggle.SlotRects[wrong]));
        await Frames();
        Require(grid.Held is null && session.QueryPcInventory().All(entry => entry.Entity != item), $"{wrong} refuses it: {_inventoryStatus}");
        RequireHeardItemSounds("a slot of the hero that refuses the body's item", $"lift {item}", $"drop {item}");
        grid.PressAt(at); grid.ReleaseAt(CentreOf(AreaHeroDollToggle.SlotRects[worn.Slot]));
        await Frames();
        Require(grid.Held?.Entity == old, $"the occupant of {worn.Slot} is on the cursor: {_inventoryStatus}");
        RequireHeardItemSounds("a swap with the body's item", $"lift {item}", $"drop {item}", $"lift {old}");
        grid.ReleaseAt(CentreOf(AreaHeroDollToggle.SlotRects[worn.Slot]));
        await Frames();
        Require(session.QueryEquipment().Worn.Any(entry => entry.Entity == old), "the old item is worn again: " + _inventoryStatus);
        grid.PutBack(); grid.SetHeroDoll(false);
        return $"swapped {worn.Slot}, {wrong} refused";
    }
}
