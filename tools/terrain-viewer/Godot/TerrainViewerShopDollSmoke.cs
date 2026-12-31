using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// The hero's doll of the opening shop in the stage menu, by the window's own press and release: refused things go back with line 103 in the menu's message window, the hero's own clothes are worn, a ware is bought and worn.
// ARC_SHOP_DOLL_CAPTURE: a folder for the pictures (never in git).
public partial class ViewerToolsApp
{
    private async Task ShopDollSmokeAsync(AreaShopSession shop)
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("native-smoke shop doll FAIL: " + why);
            throw new InvalidOperationException("AREA_SHOP_DOLL_FAILED");
        }
        // frames: a release reaches the app by a deferred call, within a few frames
        async Task Frames(int count) { for (var i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        async Task Save(string name)
        {
            if (System.Environment.GetEnvironmentVariable("ARC_SHOP_DOLL_CAPTURE") is not { Length: > 0 } folder) return;
            await Frames(120); // frames: the pictures are decoded off the main thread
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            Require(image.SavePng(System.IO.Path.Combine(folder, name + ".png")) == Error.Ok, "the capture is saved");
        }
        var (panel, menu, owner) = (_barterPanel!, _mainMenuPanel!, shop.Owner!);
        var area = panel._area;
        Require(_barterInShop && panel is { IsOpen: true, ArtMode: true } && area.HeroTogglesShown, "the shop shows the original look with the doll button");
        var line = LevelTexts(TimeSpan.FromSeconds(30))?.Text(AreaLevelTexts.ItemPath, 103);
        Require(line is not null, "line 103 reads");
        string State() => $"{owner.Version} {owner.QueryGold()} {string.Join(' ', owner.QueryHeroGrid().Items)} {string.Join(' ', panel.ArtView!.LootGrid.Select(item => $"{item.Entity}@{item.Location}"))}";
        async Task Release(string entity, Vector2 at, bool partner, EquipmentSlot slot)
        {
            area.SetHeroDoll(partner);
            area.PressAt(at);
            Require(area.Held is { } held && held.Entity == entity && held.Partner == partner, $"a press lifts {entity}");
            area.SetHeroDoll(true);
            area.ReleaseAt(CentreOf(AreaHeroDollToggle.SlotRects[slot]));
            await Frames(8);
        }
        async Task Refused(string what, string entity, Vector2 at, bool partner)
        {
            var (state, posts) = (State(), menu.MessageLog.Posts);
            await Release(entity, at, partner, EquipmentSlot.Helmet);
            Require(State() == state && area.Held is null, $"{what} {entity} goes back to its place");
            Require(menu.MessageLog.Posts == posts + 1 && menu.MessageLog.Shown == AreaMessageEntry.Text(AreaMessageKind.Message, line!), $"{what} {entity}: the menu's message window has line 103 once, not {menu.MessageLog.Posts - posts} times");
        }
        AreaGridItem Own(string entity) => panel.ArtView!.Grid.Single(item => item.Entity == entity);
        Vector2 Ware(string entity) => CentreOf(AreaBarterArtLayout.ItemRect(panel.ArtView!.LootGrid.Single(item => item.Entity == entity), area.LootScroll)!.Value);
        bool Shown(string entity) => panel.ArtView!.LootGrid.FirstOrDefault(item => item.Entity == entity) is { } item && AreaBarterArtLayout.ItemRect(item, area.LootScroll) is not null;

        await Refused("coins", SessionHeroGrid.GoldEntity, AreaInventoryGridArea.CellCentre(Own(SessionHeroGrid.GoldEntity).Slot), partner: false);
        var slotless = panel.ArtView!.LootGrid.FirstOrDefault(item => item.Kind.Type is not (SessionItemType.Weapon or SessionItemType.Armor or SessionItemType.Generic or SessionItemType.Gold) && Shown(item.Entity));
        if (slotless is not null) await Refused("ware", slotless.Entity, Ware(slotless.Entity), partner: true);

        var doll = ShopHeroDoll(owner)!;
        var clothes = panel.ArtView!.Grid.FirstOrDefault(item => doll.Host.Wearable(owner, item.Entity, doll.KitWear) is { } facts && AreaInventoryHost.WearSlots(facts).Contains(EquipmentSlot.Armor));
        Require(clothes is not null && !doll.Taken(owner, EquipmentSlot.Armor), "the kit's clothes are in the pack");
        area.SetHeroDoll(true);
        await Save("before");
        var gold = owner.QueryGold();
        await Release(clothes!.Entity, AreaInventoryGridArea.CellCentre(clothes.Slot), partner: false, EquipmentSlot.Armor);
        Require(owner.QueryEquipment().Worn.Any(worn => worn.Slot == EquipmentSlot.Armor && worn.Entity == clothes.Entity) && owner.QueryGold() == gold && panel.ArtView!.Doll.Any(worn => worn.Entity == clothes.Entity), "the clothes are worn and drawn on the doll");
        await Save("after");

        var view = _barter!.View();
        var choice = view.Wares.Where(ware => Shown(ware.Entity) && ware.Quote.Refusal == Arcanum.Simulation.Items.TradeRefusal.None && ware.Quote.Price <= view.HeroGold && !ware.Stack).OrderBy(ware => ware.Quote.Price)
            .Select(ware => (Ware: ware, Slot: ((IShopItemsPort)this).WearSlotsInShop(ware.Entity).Cast<EquipmentSlot?>().FirstOrDefault(slot => !doll.Taken(owner, slot!.Value) && doll.Refusal(owner, ware.Entity, ware.Kind, slot.Value) == EquipmentRefusal.None)))
            .FirstOrDefault(pair => pair.Slot is not null);
        owner.TakeItemRefusalReceipts();
        if (choice.Slot is { } free)
        {
            await Release(choice.Ware!.Entity, Ware(choice.Ware.Entity), partner: true, free);
            Require(owner.QueryEquipment().Worn.Any(worn => worn.Slot == free && worn.Entity == choice.Ware.Entity) && owner.QueryGold() == view.HeroGold - choice.Ware.Quote.Price, $"{choice.Ware.Text} is bought and worn on {free}: {_barterText.Message}");
            await Save("bought");
        }
        await ShopMerchantDollSmokeAsync(shop, Require, Save);
        area.SetHeroDoll(false);
        GD.Print($"native-smoke shop doll PASS coins ware={slotless?.Entity ?? "not driven (none without a slot is shown)"} worn={clothes.Entity} bought={(choice.Slot is { } on ? $"{choice.Ware!.Text} on {on}" : "not driven (none she can pay fits an empty slot)")}");
    }
}
