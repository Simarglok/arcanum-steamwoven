using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// The refused slot step of the stages inv-arrange and barter: things without a slot of their own released on the hero's doll, by the window's own press and release.
public partial class ViewerToolsApp
{
    /// <summary>
    /// The hero's coins and one more of its things without a slot, and in the barter window a ware of that kind too, are released on a slot of the hero's doll: each goes back to its place with its count,
    /// nothing is bought, and line 103 of <c>mes\item.mes</c> is posted once (ledger R6514-1). ARC_SLOTLESS_ON_DOLL_CAPTURE=FOLDER saves the view after each release.
    /// </summary>
    private async Task<string> SlotlessOnHeroDollStepAsync(AreaInventoryGridArea grid, GameSessionOwner session, string window, Func<(IReadOnlyList<AreaGridItem> Own, IReadOnlyList<AreaLootGridItem> Theirs)> shown, Action refresh)
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-UI-6543 slotless on the hero's doll smoke: " + why); }
        static bool Slotless(SessionItemKind? kind) => kind is { Type: not (SessionItemType.Weapon or SessionItemType.Armor or SessionItemType.Generic) };
        // frames: a release reaches the app by a deferred call, and the line is posted at the next frame
        async Task Frames(int count) { for (var frame = 0; frame < count; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        if (session.QueryGold() < 5) Require(session.GiveGoldToHero(session.Version, 5).Disposition == GameSessionDisposition.Changed, "the hero got coins");
        refresh();
        await Frames(2);
        var line = LevelTexts(TimeSpan.FromSeconds(30))?.Text(AreaLevelTexts.ItemPath, 103);
        Require(line is not null, "line 103 reads");
        string Things() => string.Join(' ', shown().Own.Select(entry => $"{entry.Entity}@{entry.Slot}x{session.QueryAmmo(entry.Entity)}")) + " | " + string.Join(' ', shown().Theirs.Select(entry => $"{entry.Entity}@{entry.Location}"));
        var parts = new List<string>();
        async Task Release(string what, string entity, Vector2 at, bool partner)
        {
            grid.SetHeroDoll(false);
            ClearLevelMessages();
            var (version, gold, things, posted) = (session.Version, session.QueryGold(), Things(), _itemRefusalMessagesPosted);
            if (partner) grid.SetHeroDoll(true);
            grid.PressAt(at);
            Require(grid.Held is { } held && held.Entity == entity && held.Partner == partner, $"a press lifts {entity}");
            grid.SetHeroDoll(true);
            grid.ReleaseAt(CentreOf((grid.BarterLook ? AreaHeroDollToggle.SlotRects : AreaInventoryDrag.SlotRects)[EquipmentSlot.Helmet]));
            await Frames(8);
            if (System.Environment.GetEnvironmentVariable("ARC_SLOTLESS_ON_DOLL_CAPTURE") is { Length: > 0 } folder)
            {
                // The stage hides the interface bars; the message window is in them.
                var bars = _gameBarForSelfTest;
                _gameBarForSelfTest = true;
                await Frames(4);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var shot = GetViewport().GetTexture().GetImage();
                Require(shot.SavePng(System.IO.Path.Combine(folder, $"{window}-{what}.png")) == Error.Ok, "the capture is saved");
                _gameBarForSelfTest = bars;
            }
            Require(_itemRefusalMessagesPosted == posted + 1, $"{window} {what} {entity}: the line is posted once, not {_itemRefusalMessagesPosted - posted} times");
            Require(_messageLog.Shown == AreaMessageEntry.Text(AreaMessageKind.Message, line!), $"{window} {what} {entity}: the message window shows line 103");
            Require((session.Version, session.QueryGold(), Things()) == (version, gold, things) && grid.Held is null, $"{window} {what} {entity} goes back to its place: {things} -> {Things()}");
            parts.Add($"{what} {entity}");
        }
        AreaGridItem? OwnOne(Func<AreaGridItem, bool> wanted) => shown().Own.FirstOrDefault(wanted);
        if (OwnOne(entry => entry.Entity == SessionHeroGrid.GoldEntity) is { } coins) await Release("coins", coins.Entity, AreaInventoryGridArea.CellCentre(coins.Slot), partner: false);
        else parts.Add("coins not driven (no place in the grid)");
        if (OwnOne(entry => entry.Entity != SessionHeroGrid.GoldEntity && Slotless(InventoryItemKind(session, entry.Entity))) is { } thing) await Release("thing", thing.Entity, AreaInventoryGridArea.CellCentre(thing.Slot), partner: false);
        else parts.Add("thing not driven (the hero holds none)");
        if (shown().Theirs.FirstOrDefault(entry => Slotless(entry.Kind) && AreaBarterArtLayout.ItemRect(entry, grid.LootScroll) is not null) is { } ware)
            await Release("ware", ware.Entity, CentreOf(AreaBarterArtLayout.ItemRect(ware, grid.LootScroll)!.Value), partner: true);
        else if (window == "barter") parts.Add("ware not driven (none without a slot is shown)");
        grid.SetHeroDoll(false);
        ClearLevelMessages();
        return "PASS " + window + ": " + string.Join(", ", parts);
    }
}
