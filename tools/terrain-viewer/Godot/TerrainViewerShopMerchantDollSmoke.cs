using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// The merchant's figure of the opening shop in the stage menu, by the window's own press and release: a thing it cannot wear and a taken slot go back without a word, one that fits an empty slot is sold and worn.
public partial class ViewerToolsApp
{
    private async Task ShopMerchantDollSmokeAsync(AreaShopSession shop, Action<bool, string> require, Func<string, Task> save)
    {
        var (panel, menu, owner, merchant) = (_barterPanel!, _mainMenuPanel!, shop.Owner!, shop.Map.Merchant);
        var (area, doll) = (panel._area, ShopHeroDoll(owner)!);
        string State() => $"{owner.Version} {owner.QueryGold()} {owner.QueryNpcGold(merchant)} {string.Join(' ', panel.ArtView!.BodyDoll.Select(worn => $"{worn.Slot}:{worn.Entity}"))}";
        async Task Release(string entity, EquipmentSlot slot)
        {
            var worn = owner.QueryEquipment().Worn.FirstOrDefault(entry => entry.Entity == entity);
            area.SetHeroDoll(worn is not null);
            area.SetBodyDoll(true);
            area.PressAt(worn is not null ? CentreOf(AreaHeroDollToggle.SlotRects[worn.Slot]) : AreaInventoryGridArea.CellCentre(panel.ArtView!.Grid.Single(item => item.Entity == entity).Slot));
            require(area.Held is { Partner: false } held && held.Entity == entity, $"a press lifts {entity}");
            var rect = Arcanum.Presentation.AreaBarterArtLayout.BodySlotRects[slot];
            area.ReleaseAt(CentreOf((rect.X, rect.Y, rect.Width, rect.Height)));
            for (var i = 0; i < 8; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); // frames: a release reaches the app by a deferred call
        }
        async Task Back(string what, string entity, EquipmentSlot slot)
        {
            var (state, posts) = (State(), menu.MessageLog.Posts);
            await Release(entity, slot);
            require(State() == state && area.Held is null && menu.MessageLog.Posts == posts, $"{what}: {entity} goes back from {slot} without a word: {_barterText.Message}");
        }
        // The hero's things the merchant pays for and can wear, each with its slot; a ware she can pay for joins them when she has none.
        (AreaBarterLine Line, EquipmentSlot Slot)[] Fitting() => [.. _barter!.View().Hero.Where(line => line.Quote.Price > 0 && !line.Stack)
            .SelectMany(line => doll.Host.Wearable(owner, line.Entity, doll.KitWear) is { } facts
                ? AreaInventoryHost.WearSlots(facts).Where(slot => _barter!.MerchantWearRefusal(facts, slot) == EquipmentRefusal.None).Take(1).Select(slot => (line, slot)) : [])];
        async Task BuyUntil(Func<bool> enough, SessionItemType? only = null)
        {
            foreach (var ware in _barter!.View().Wares.Where(ware => ware.Quote.Refusal == TradeRefusal.None && !ware.Stack
                && (only is { } type ? ware.Kind.Type == type : ware.Kind.Type is SessionItemType.Weapon or SessionItemType.Armor or SessionItemType.Generic)).OrderBy(ware => ware.Quote.Price))
            {
                if (enough() || ware.Quote.Price > owner.QueryGold()) break;
                BuyFromMerchant(ware.Entity);
            }
            owner.TakeItemRefusalReceipts();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        await BuyUntil(() => Fitting().Length > 0);
        if (Fitting() is not [var (thing, slot), ..]) { GD.Print("native-smoke shop merchant doll not driven (nothing she has or can pay fits the merchant)"); return; }
        await Back("the wrong slot", thing.Entity, slot == EquipmentSlot.Helmet ? EquipmentSlot.Boots : EquipmentSlot.Helmet);
        area.SetBodyDoll(true);
        await save("merchant-before");
        var before = _barter!.View();
        var paid = TradeRules.SalePayment(thing.Quote.Price, before.MerchantGold);
        await Release(thing.Entity, slot);
        var after = _barter!.View();
        require(after.HeroGold == before.HeroGold + paid && after.MerchantGold == before.MerchantGold - paid && after.Hero.All(line => line.Entity != thing.Entity), $"{thing.Text} is sold for {paid}: {_barterText.Message}");
        // The pad's page of the shop lists what the merchant wears from this same view and this same trade.
        require(panel.ArtView!.BodyDoll.Any(worn => worn.Entity == thing.Entity && worn.Slot == slot) && after.WornWares.Any(line => line.Entity == thing.Entity), $"the merchant wears {thing.Text} on {slot}");
        await save("merchant-after");
        await BuyUntil(() => Fitting().Any(pair => pair.Slot == slot), thing.Kind.Type);
        var second = Fitting().FirstOrDefault(pair => pair.Slot == slot).Line;
        if (second is not null) await Back("the taken slot", second.Entity, slot);
        area.SetBodyDoll(false);
        GD.Print($"native-smoke shop merchant doll PASS sold={thing.Text} on {slot} for {paid} taken={second?.Text ?? "not driven (she has no second thing for it)"}");
    }
}
