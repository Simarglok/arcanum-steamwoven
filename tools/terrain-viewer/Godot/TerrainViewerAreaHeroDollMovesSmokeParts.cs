using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Skills;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerAreaHeroDollMoves.cs; the game names none of them.
public partial class ViewerToolsApp
{
    private static Vector2 CentreOf((float X, float Y, float Width, float Height) rect) => new(rect.X + rect.Width / 2f, rect.Y + rect.Height / 2f);

    /// <summary>
    /// ARC-UI-1925 smoke step of <c>loot-worn</c> (the loot window on a body, mode 2; the original look, the hero's doll shown): <paramref name="item"/>, which the hero holds in its pack, is worn on an empty slot it fits, then the worn
    /// item released on the holder's grid goes into the holder (the hero's slot is empty again), then the holder's grid item pressed and released on the hero's slot is taken and worn again; the run ends with the item taken off into
    /// the pack so the hero is as it was found. A named "not driven" line when the item fits no empty slot of the hero.
    /// </summary>
    private async Task<string> HeroDollLootMovesStepAsync(AreaInventoryGridArea grid, AreaInventoryPanel panel, GameSessionOwner session, string body, SessionMapId mapId, string item)
    {
        void Require(bool value, string why) { if (value) return; GD.Print("ARC-UI-1925 loot hero doll moves FAIL: " + why); throw new InvalidOperationException("ARC-UI-1925 loot hero doll moves"); }
        var heroWorn = session.QueryEquipment().Worn.Select(entry => entry.Slot).ToHashSet();
        var slots = _inventoryHost!.Wearable(session, item, _areaKitWear) is { } wearable ? AreaInventoryHost.WearSlots(wearable) : [];
        if (slots.Cast<EquipmentSlot?>().FirstOrDefault(candidate => !heroWorn.Contains(candidate!.Value)) is not { } slot) return $"not driven ({item} fits no empty slot of the hero)";
        // frames: an input event reaches the app within a few frames
        async Task Frames(Func<bool> done) { for (var frame = 0; frame < 8 && !done(); frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        bool Wears() => session.QueryEquipment().Worn.Any(entry => entry.Slot == slot && entry.Entity == item);
        bool BodyHolds() => session.QueryMapInventory(mapId)!.Holders.Single(h => h.Entity == body).Items.Any(entry => entry.Entity == item);
        var (_, wearText) = WearHeroItem(session, item, slot, item);
        Require(Wears(), $"the hero wears {item} on {slot}: {wearText}");
        panel.Render(InventoryView(body), wearText);
        grid.SetBodyDoll(false); grid.SetHeroDoll(true);
        grid.PressAt(CentreOf(AreaHeroDollToggle.SlotRects[slot]));
        Require(grid.Held is { Partner: false } worn && worn.Entity == item && worn.Worn == slot, "a press on the hero's slot lifts the worn item");
        grid.ReleaseAt(new(AreaLootArtLayout.GridX + AreaLootArtLayout.CellPixels / 2f, AreaLootArtLayout.GridY + AreaLootArtLayout.CellPixels / 2f));
        await Frames(BodyHolds);
        string line;
        if (!BodyHolds())
        {
            // PROJECT: the give was refused (a script the session does not run, the insert check): the item stays worn and goes to the pack again.
            line = $"worn on {slot}; the give to the holder was refused ({_inventoryStatus})";
        }
        else
        {
            Require(!Wears(), "the hero's slot is empty after the give");
            var shown = panel.ViewForSelfTest!.LootGrid.FirstOrDefault(entry => entry.Entity == item);
            Require(shown is not null && AreaLootArtLayout.ItemRect(shown, grid.LootScroll) is not null, "the given item is among the holder's shown rows");
            _itemSounds.Clear();
            grid.PressAt(CentreOf(AreaLootArtLayout.ItemRect(shown!, grid.LootScroll)!.Value));
            Require(grid.Held is { Partner: true } held && held.Entity == item, "a press on the holder's grid item holds it");
            grid.ReleaseAt(CentreOf(AreaHeroDollToggle.SlotRects[slot]));
            await Frames(Wears);
            Require(Wears() && !BodyHolds(), $"the holder's {item} released on the hero's {slot} slot is taken and worn");
            RequireHeardItemSounds("an item taken and worn", $"lift {item}", $"drop {item}");
            // Another item of the kind over the filled slot: a slot that refuses it, then the swap, whose occupant comes onto the cursor.
            if (InventoryItemKind(session, item) is { } kindOf && session.AddItemToNpc(session.Version, body, kindOf, _inventoryHost.InsertCheck) is { Disposition: GameSessionDisposition.Changed, Item: { } twin })
            {
                panel.Render(InventoryView(body), "twin");
                if (panel.ViewForSelfTest!.LootGrid.FirstOrDefault(entry => entry.Entity == twin) is { } laid && AreaLootArtLayout.ItemRect(laid, grid.LootScroll) is { } at)
                {
                    foreach (var target in new[] { slot == EquipmentSlot.Boots ? EquipmentSlot.Helmet : EquipmentSlot.Boots, slot })
                    {
                        _itemSounds.Clear();
                        grid.PressAt(CentreOf(at));
                        grid.ReleaseAt(CentreOf(AreaHeroDollToggle.SlotRects[target]));
                        await Frames(() => target == slot && grid.Held is not null);
                        if (target != slot) RequireHeardItemSounds("a hero's slot that refuses the body's item", $"lift {twin}", $"drop {twin}");
                        else if (grid.Held?.Entity == item) RequireHeardItemSounds("a swap with the body's item", $"lift {twin}", $"drop {twin}", $"lift {item}");
                        else RequireHeardItemSounds("a swap the session refused", $"lift {twin}", $"drop {twin}");
                        GD.Print($"ARC-UI-6260 loot swap target={target} held={grid.Held?.Entity ?? "-"} status={_inventoryStatus}");
                    }
                    grid.Hold(null);
                }
                else GD.Print("ARC-UI-6260 loot swap not driven (the second item is not in the body's shown rows)");
            }
            line = $"worn on {slot}, given to the holder, taken and worn again";
        }
        grid.SetHeroDoll(false);
        if (Wears())
        {
            var off = session.Unequip(session.Version, slot, _inventoryHost.InsertCheck, _inventoryHost.ItemScripts(session), ItemTriggersNow());
            Require(off.Disposition != GameSessionDisposition.Rejected, $"the item is taken off again: {off.Failure}");
            panel.Render(InventoryView(body), "taken off");
        }
        return line;
    }

    /// <summary>
    /// ARC-UI-1925 smoke step of <c>pickpocket</c> (the steal window, mode 3, the original look; a fate point armed by <paramref name="fated"/> before each certain attempt): the hero's worn item released on the victim's grid is one plant
    /// attempt (the plant helper allows a worn item), then stolen back and worn again; the victim's item released on an occupied slot of the hero's doll does nothing (the steal onto an occupied slot is refused). Named lines for what the
    /// hero and the victim do not offer.
    /// </summary>
    private async Task<string> HeroDollStealMovesStepAsync(AreaInventoryGridArea grid, AreaInventoryPanel panel, GameSessionOwner session,
        Action fated, Func<Task> attempted, Func<string, bool> heroHolds, Func<string, bool> victimHolds)
    {
        void Require(bool value, string why) { if (value) return; GD.Print("ARC-UI-1925 steal hero doll moves FAIL: " + why); throw new InvalidOperationException("ARC-UI-1925 steal hero doll moves"); }
        var parts = new List<string>();
        var wornNow = session.QueryEquipment().Worn.FirstOrDefault();
        if (wornNow?.Entity is null) parts.Add("plant of a worn item not driven (the hero wears nothing)");
        else
        {
            var (item, slot) = (wornNow.Entity, wornNow.Slot);
            var spot = Enumerable.Range(grid.LootScroll * AreaLootArtLayout.Columns, AreaLootArtLayout.ShownRows * AreaLootArtLayout.Columns)
                .Cast<int?>().FirstOrDefault(location => AreaLootArtLayout.ItemAt(panel.ViewForSelfTest!.LootGrid, location!.Value) is null);
            Require(spot is not null, "a free place of the victim's shown rows");
            grid.SetHeroDoll(true);
            fated();
            _lastPickPocket = null;
            grid.PressAt(CentreOf(AreaHeroDollToggle.SlotRects[slot]));
            Require(grid.Held is { Partner: false } held && held.Entity == item && held.Worn == slot, "a press on the hero's slot lifts the worn item");
            var location = spot!.Value;
            grid.ReleaseAt(new(AreaLootArtLayout.GridX + (location % AreaLootArtLayout.Columns + .5f) * AreaLootArtLayout.CellPixels,
                AreaLootArtLayout.GridY + (location / AreaLootArtLayout.Columns - grid.LootScroll + .5f) * AreaLootArtLayout.CellPixels));
            await attempted();
            grid.SetHeroDoll(false);
            if (_lastPickPocket is { Result.Moved: 1 })
            {
                Require(victimHolds(item) && session.QueryEquipment().Worn.All(entry => entry.Entity != item), "the planted worn item is the victim's and off the hero");
                // Steal it back (a drag onto the hero's grid) and wear it again.
                fated();
                _lastPickPocket = null;
                var shown = panel.ViewForSelfTest!.LootGrid.Single(entry => entry.Entity == item);
                var free = Enumerable.Range(0, SessionHeroGrid.Slots).Cast<int?>().FirstOrDefault(cell => AreaInventoryDrag.ItemAt(panel.ViewForSelfTest!.Grid, cell!.Value) is null);
                Require(free is not null && AreaLootArtLayout.ItemRect(shown, grid.LootScroll) is not null, "a free cell and the planted item shown");
                grid.PressAt(CentreOf(AreaLootArtLayout.ItemRect(shown, grid.LootScroll)!.Value));
                grid.ReleaseAt(AreaInventoryGridArea.CellCentre(free!.Value));
                await attempted();
                Require(heroHolds(item), "the planted item was stolen back");
                var (_, text) = WearHeroItem(session, item, slot, item);
                Require(session.QueryEquipment().Worn.Any(entry => entry.Slot == slot && entry.Entity == item), "the item is worn again: " + text);
                parts.Add($"worn {slot} planted and stolen back");
            }
            else parts.Add($"worn {slot} plant attempted, not moved ({_lastPickPocket?.Result.Failure.ToString() ?? "no result"})");
        }
        // A victim's item on an occupied slot of the hero's doll: nothing happens.
        var occupied = session.QueryEquipment().Worn.Select(entry => entry.Slot).ToHashSet();
        var offer = panel.ViewForSelfTest!.LootGrid.Where(entry => entry.Kind.Type is not (SessionItemType.Gold or SessionItemType.Ammo))
            .Select(entry => (Entry: entry, Slot: _inventoryHost!.HolderItemWearable(session, entry.Entity, entry.Kind) is { } wearable
                ? AreaInventoryHost.WearSlots(wearable).Cast<EquipmentSlot?>().FirstOrDefault(slot => occupied.Contains(slot!.Value)) : null))
            .FirstOrDefault(entry => entry.Slot is not null && AreaLootArtLayout.ItemRect(entry.Entry, grid.LootScroll) is not null);
        if (offer.Entry is null) parts.Add("steal onto an occupied slot not driven (no shown victim item fits an occupied slot)");
        else
        {
            grid.SetHeroDoll(true);
            _lastPickPocket = null;
            grid.PressAt(CentreOf(AreaLootArtLayout.ItemRect(offer.Entry, grid.LootScroll)!.Value));
            Require(grid.Held is { Partner: true }, "a press on the victim's item holds it");
            grid.ReleaseAt(CentreOf(AreaHeroDollToggle.SlotRects[offer.Slot!.Value]));
            for (var frame = 0; frame < 8; frame++) { AreaSmokeFrame(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
            grid.SetHeroDoll(false);
            Require(_lastPickPocket is null && !heroHolds(offer.Entry.Entity) && victimHolds(offer.Entry.Entity), "a steal onto an occupied slot did nothing");
            parts.Add($"steal onto occupied {offer.Slot} refused");
        }
        return string.Join("; ", parts);
    }

    /// <summary>
    /// ARC-UI-1925 smoke step of <c>barter</c> (the live window, the original look, the hero's doll shown): a ware that fits an empty slot of the hero is pressed on the merchant's grid and released on that
    /// slot: it is bought and worn at once (the buy path with a slot); the worn item right-released on the doll is sold (the executor unwears it), so the hero ends without it. A named "not driven" line when no ware fits.
    /// </summary>
    private async Task<string> BarterHeroDollMovesStepAsync(GameSessionOwner session)
    {
        void Require(bool value, string why) { if (value) return; GD.Print("ARC-UI-1925 barter hero doll moves FAIL: " + why); throw new InvalidOperationException("ARC-UI-1925 barter hero doll moves"); }
        var panel = _barterPanel!;
        var area = panel._area;
        if (!area.HeroTogglesShown || panel.ArtView is not { } view) return "not driven (the original look or the toggle art does not read)";
        var worn = session.QueryEquipment().Worn.Select(entry => entry.Slot).ToHashSet();
        var gold = session.QueryGold();
        var pick = view.LootGrid.Where(ware => AreaBarterArtLayout.ItemRect(ware, area.LootScroll) is not null && ware.Kind.Type is not (SessionItemType.Gold or SessionItemType.Ammo))
            .Select(ware => (Ware: ware, Price: panel.View!.Wares.FirstOrDefault(line => line.Entity == ware.Entity)?.Quote.Price ?? int.MaxValue,
                Slot: _inventoryHost!.HolderItemWearable(session, ware.Entity, ware.Kind) is { } wearable
                    ? AreaInventoryHost.WearSlots(wearable).Cast<EquipmentSlot?>().FirstOrDefault(slot => !worn.Contains(slot!.Value)) : null))
            .FirstOrDefault(entry => entry.Slot is not null && entry.Price is > 0 and < int.MaxValue);
        if (pick.Slot is not { } target)
        {
            var detail = string.Join(", ", view.LootGrid.Select(ware => $"{ware.Kind.Type} shown={AreaBarterArtLayout.ItemRect(ware, area.LootScroll) is not null} " +
                $"price={panel.View!.Wares.FirstOrDefault(line => line.Entity == ware.Entity)?.Quote.Price.ToString() ?? "-"} " +
                $"slots={(_inventoryHost!.HolderItemWearable(session, ware.Entity, ware.Kind) is { } wearable ? string.Join("/", AreaInventoryHost.WearSlots(wearable)) : "no facts")}"));
            return $"not driven (no shown ware fits an empty slot of the hero; gold {gold}, worn {string.Join("/", worn)}; wares {detail})";
        }
        var item = pick.Ware.Entity;
        // The smoke hero may be poor: it is given what the ware costs (one revision), then the window reads it.
        if (pick.Price > gold)
        {
            Require(session.GiveGoldToHero(session.Version, pick.Price - gold).Disposition == GameSessionDisposition.Changed, "the gold for the ware");
            SyncAreaBarter(force: true);
            gold = session.QueryGold();
        }
        var slotPoint = CentreOf(AreaHeroDollToggle.SlotRects[target]);
        BarterPointerStill(item);
        var quote = area.BarterFrame!.Quote;
        Require(quote.Length > 0, "the resting pointer quotes the ware");
        area.SetHeroDoll(true);
        area.PressAt(CentreOf(AreaBarterArtLayout.ItemRect(pick.Ware, area.LootScroll)!.Value));
        Require(area.Held is { Partner: true } held && held.Entity == item, "a press on the ware holds it");
        area.ReleaseAt(slotPoint);
        // frames: an input event reaches the app within a few frames
        for (var frame = 0; frame < 8 && !session.QueryEquipment().Worn.Any(entry => entry.Slot == target); frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Require(session.QueryEquipment().Worn.Any(entry => entry.Slot == target && entry.Entity == item) && session.QueryGold() == gold - pick.Price,
            $"the ware released on the empty {target} slot was bought for {pick.Price} and worn: {_barterText.Message}");
        // ARC_AREA_BARTER_TRADE_CAPTURE saves an in-app readback of the window after the trade to the caller's ignored path (a graphics report, never committed).
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_BARTER_TRADE_CAPTURE") is { Length: > 0 } capture)
        {
            for (var i = 0; i < 2; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            Require(image.SavePng(capture) == Error.Ok, "the capture saved to " + capture);
        }
        Require(area.BarterFrame!.Quote == quote && _barterText.Message.StartsWith("bought ", StringComparison.Ordinal), $"the finished trade left the merchant's quote '{quote}': '{area.BarterFrame.Quote}'");
        RequireBarterScriptLine(quote);
        GD.Print("ARC-SCRIPT-6258 native-smoke barter quote kept after a trade PASS");
        // The worn item released on a slot it does not fit stays where it is and plays its drop sound once; so it does on its own slot.
        var wrong = target == EquipmentSlot.Boots ? EquipmentSlot.Helmet : EquipmentSlot.Boots;
        foreach (var place in new[] { wrong, target })
        {
            var dropSounds = _dropSounds;
            area.PressAt(slotPoint);
            Require(area.Held is { Partner: false } own && own.Entity == item, "a press on the worn item holds it");
            area.ReleaseAt(CentreOf(AreaHeroDollToggle.SlotRects[place]));
            for (var frame = 0; frame < 3; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(session.QueryEquipment().Worn.Any(entry => entry.Slot == target && entry.Entity == item) && (_audio is null || _dropSounds == dropSounds + 1),
                $"{item} released on {place} stays on {target} with one drop sound ({_dropSounds - dropSounds}): {_barterText.Message}");
        }
        // Sell it back: a right release on the worn item.
        area.RightReleaseAt(slotPoint);
        // frames: an input event reaches the app within a few frames
        for (var frame = 0; frame < 8 && session.QueryEquipment().Worn.Any(entry => entry.Entity == item); frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var sold = session.QueryEquipment().Worn.All(entry => entry.Entity != item);
        area.SetHeroDoll(false);
        if (!sold)
        {
            // PROJECT: the sale was refused (no price, the merchant's coins); the smoke takes it off so the hero keeps its slots.
            var off = session.Unequip(session.Version, target, _inventoryHost!.InsertCheck, _inventoryHost.ItemScripts(session), ItemTriggersNow());
            Require(off.Disposition != GameSessionDisposition.Rejected, "the unsold item is taken off: " + off.Failure);
        }
        return $"{item} bought for {pick.Price} and worn on {target}; {(sold ? "sold back by a right release on the worn item" : "the sale was refused, taken off")}";
    }
}
