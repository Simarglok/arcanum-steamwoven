using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// ARC-UI-5414: the open window's hero toggle over the kit background: on the bag none of the hero's doll parts is drawn, on the doll the four stand at the places art 341 paints them (or their stand-ins do, for a set without them).
    /// Both are saved as steamwoven-TAG-WINDOW-hero-bag and -hero-doll; the toggle goes back to where it was.
    /// </summary>
    private async Task CheckKitHeroDollAsync(string window, string tag, AreaInventoryGridArea area, Func<int, Task> frames, Action<bool, string> require)
    {
        require(area.HeroTogglesShown, $"[{tag}] the {window} window shows the hero's doll and bag buttons");
        var before = area.HeroDoll;
        foreach (var doll in new[] { false, true })
        {
            area.SetHeroDoll(doll);
            AreaKitFixturesProbes.ResetForSelfTest();
            area.QueueRedraw();
            await frames(2);
            foreach (var (id, x, y) in SteamwovenKitTable.HeroDollParts(true))
            {
                var (width, height) = SteamwovenKitTable.FixtureUnits[id];
                var places = AreaKitFixturesProbes.PlacesForSelfTest(id);
                require(doll ? places.SequenceEqual([new Rect2(x, y, width, height)]) : places.Count == 0,
                    $"[{tag}] the {window} window with the hero's {(doll ? "doll" : "bag")} shown draws {id} {(doll ? $"once at ({x}, {y})" : "nowhere")} (drew it at {string.Join(" ", places)})");
            }
            await CaptureHudAsync($"steamwoven-{tag}-{window}-hero-{(doll ? "doll" : "bag")}", frames);
        }
        area.SetHeroDoll(before);
        area.QueueRedraw();
        await frames(2);
        GD.Print($"ARC-UI-5414 {tag} {window}: the hero's doll frames are drawn with the doll shown and not with the bag");
    }

    /// <summary>ARC-UI-5414: the Original look's loot and barter windows (the HD option off) with the hero's bag and doll shown, saved under the same names for the composite's first column.</summary>
    private async Task CaptureLegacyHeroDollAsync(string tag, Func<int, Task> frames)
    {
        async Task Both(string window, AreaInventoryGridArea area)
        {
            foreach (var doll in new[] { false, true })
            {
                area.SetHeroDoll(doll);
                area.QueueRedraw();
                await frames(2);
                await CaptureHudAsync($"steamwoven-{tag}-{window}-hero-{(doll ? "doll" : "bag")}", frames);
            }
            area.SetHeroDoll(false);
        }
        var (pile, _, skip) = DropGoldPile();
        if (pile is null) GD.Print($"ARC-UI-5414 legacy loot window {tag} SKIP {skip}");
        else
        {
            OpenInventory(pile);
            await frames(4);
            if (_inventoryPanel?._area is { LootLook: true } loot) await Both("loot", loot);
            EndInventory();
            await frames(3);
            ReturnGoldPile(pile);
        }
        for (long until = 0; _barterData is null && SmokeWaiting(ref until);) { AdoptBarterData(); await frames(1); }
        if (SteamwovenBarter() is not { } model) { GD.Print($"ARC-UI-5414 legacy barter window {tag} SKIP the map has no trading NPC"); return; }
        OpenBarterWindow(model);
        await frames(6);
        if (_barterPanel?._area is { BarterLook: true } barter) await Both("barter", barter);
        CloseBarterByPlayer();
        await frames(3);
    }
}
