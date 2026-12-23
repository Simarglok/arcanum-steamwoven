using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// ARC-UI-5414: the open window's hero toggle over the kit background: on the bag none of the hero's doll parts is drawn, on the doll the four stand at the places art 341 paints them.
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
            // ARC-UI-5442: the kit's plain cover ends where art 341's opaque columns do; the frame's curl goes on to 702 by its own part.
            var cover = area.CoversForSelfTest.TryGetValue(AreaHeroDollToggle.CoverArt, out var laid) ? laid : (Rect2?)null;
            require(doll ? cover is { } at && at.Position == new Vector2(AreaHeroDollToggle.Cover.X, AreaHeroDollToggle.Cover.Y) && Math.Abs(at.End.X - SteamwovenKitTable.HeroDollCoverRight) < 0.01f : cover is null,
                $"[{tag}] the {window} window with the hero's {(doll ? "doll" : "bag")} shown lays the kit's doll cover {(doll ? $"up to x {SteamwovenKitTable.HeroDollCoverRight}" : "nowhere")} (laid {cover?.ToString() ?? "none"})");
            await CaptureHudAsync($"steamwoven-{tag}-{window}-hero-{(doll ? "doll" : "bag")}", frames);
        }
        area.SetHeroDoll(before);
        area.QueueRedraw();
        await frames(2);
        GD.Print($"ARC-UI-5414 {tag} {window}: the hero's doll frames are drawn with the doll shown and not with the bag");
    }

    /// <summary>
    /// ARC-UI-5444: the open window's other party over the kit background: on the bag none of its doll parts is drawn, on the doll the frame and its two corners stand at the original's places at 0.66, with the sword and the shield in the barter window only.
    /// Both are saved as steamwoven-TAG-WINDOW-partner-bag and -partner-doll; the toggle goes back to where it was.
    /// </summary>
    private async Task CheckKitPartnerDollAsync(string window, bool barter, string tag, AreaInventoryGridArea area, Func<int, Task> frames, Action<bool, string> require)
    {
        require(area.TogglesShown, $"[{tag}] the {window} window shows the other party's doll and bag buttons");
        var (before, hero) = (area.BodyDoll, area.HeroDoll);
        area.SetHeroDoll(false);
        foreach (var doll in new[] { false, true })
        {
            area.SetBodyDoll(doll);
            AreaKitFixturesProbes.ResetForSelfTest();
            area.QueueRedraw();
            await frames(2);
            foreach (var (id, x, y, width, height) in SteamwovenKitTable.PartnerDollParts(true))
            {
                var places = AreaKitFixturesProbes.PlacesForSelfTest(id);
                require(doll ? places.SequenceEqual([new Rect2(x, y, width, height)]) : places.Count == 0,
                    $"[{tag}] the {window} window with the other party's {(doll ? "doll" : "bag")} shown draws {id} {(doll ? $"once at ({x}, {y})" : "nowhere")} (drew it at {string.Join(" ", places)})");
            }
            foreach (var (art, x, y) in SteamwovenKitTable.PartnerDollPictures(true, true))
            {
                var places = AreaKitFixturesProbes.PlacesForSelfTest(SteamwovenKitTable.FlatFaces[art].Part);
                var held = AreaKitFlatFaces.Face(art, SteamwovenKitTable.PartnerDollPictureFrame, area.GetViewportRect().Size) is not null;
                require(doll && barter && held ? places.Count == 1 && places.Single().Position == new Vector2(x, y) : places.Count == 0,
                    $"[{tag}] the {window} window with the other party's {(doll ? "doll" : "bag")} shown draws the corner picture of art {art} only in the barter window's doll view (drew it at {string.Join(" ", places)})");
            }
            // ARC-UI-5452: the merchant's plain cover begins below the quote field's rim, where art 337's opaque rows do; the loot and steal windows' one (art 349) at its own top.
            var (coverArt, top) = barter ? (AreaBarterArtLayout.DollViewArt, SteamwovenKitTable.BarterDollCoverTop) : (AreaLootArtLayout.DollViewArt, AreaLootArtLayout.DollView.Y);
            var cover = area.CoversForSelfTest.TryGetValue(coverArt, out var laid) ? laid : (Rect2?)null;
            require(doll ? cover is { } at && at.Position == new Vector2(0, top) && at.End.Y >= 400 : cover is null,
                $"[{tag}] the {window} window with the other party's {(doll ? "doll" : "bag")} shown lays the kit's doll cover {(doll ? $"from y {top} to the window's foot" : "nowhere")} (laid {cover?.ToString() ?? "none"})");
            await CaptureHudAsync($"steamwoven-{tag}-{window}-partner-{(doll ? "doll" : "bag")}", frames);
        }
        area.SetBodyDoll(before); area.SetHeroDoll(hero);
        area.QueueRedraw();
        await frames(2);
        GD.Print($"ARC-UI-5444 {tag} {window}: the other party's doll frames are drawn with the doll shown and not with the bag");
    }

    /// <summary>ARC-UI-5444: an NPC of the map that wears something and does not follow the hero: the other party of the loot and steal windows here (the smoke's gold pile has no doll).</summary>
    private string? PartnerDollNpc() => _areaSession is not { } session ? null
        : session.QueryMapInventory(new SessionMapId(AreaRuntimes()[CurrentAreaMap].RuntimeMap))?.Holders
            .Where(holder => holder.Kind == SessionHolderKind.Npc && holder.Items.Any(item => item.Facts.Worn) && session.QueryCompanion(holder.Entity).Standing == CompanionStanding.Free)
            .OrderByDescending(holder => holder.Items.Count(item => item.Facts.Worn)).ThenBy(holder => holder.Entity, StringComparer.Ordinal).FirstOrDefault()?.Entity;

    /// <summary>ARC-UI-5444: opens the loot window, then the steal window, on <see cref="PartnerDollNpc"/> and hands each to <paramref name="look"/>; false when the map has no such NPC.</summary>
    private async Task<bool> WithPartnerWindowsAsync(Func<int, Task> frames, Action<bool, string> require, Func<string, AreaInventoryGridArea, Task> look)
    {
        if (PartnerDollNpc() is not { } npc) return false;
        foreach (var steal in new[] { false, true })
        {
            _pickPocketVictim = steal ? npc : null;
            OpenInventory(npc);
            await frames(4);
            require(_inventoryPanel?._area is { LootLook: true } area && area.Mode == (steal ? AreaInventoryMode.Steal : AreaInventoryMode.Loot), $"the {(steal ? "steal" : "loot")} window opens on {npc} (mode {_inventoryPanel?._area?.Mode})");
            await look(steal ? "steal" : "loot", _inventoryPanel!._area!);
            EndInventory();
            await frames(3);
            _pickPocketVictim = null;
        }
        return true;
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
        async Task Partner(string window, AreaInventoryGridArea area)
        {
            foreach (var doll in new[] { false, true })
            {
                area.SetBodyDoll(doll);
                area.QueueRedraw();
                await frames(2);
                await CaptureHudAsync($"steamwoven-{tag}-{window}-partner-{(doll ? "doll" : "bag")}", frames);
            }
            area.SetBodyDoll(false);
        }
        if (!await WithPartnerWindowsAsync(frames, (_, _) => { }, async (window, area) =>
        {
            await Partner(window, area);
            if (window == "steal") await Both(window, area); // ARC-UI-5442
        })) GD.Print($"ARC-UI-5444 legacy loot and steal windows {tag} SKIP no NPC of the map wears an item");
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
        if (_barterPanel?._area is { BarterLook: true } barter) { await Both("barter", barter); await Partner("barter", barter); }
        CloseBarterByPlayer();
        await frames(3);
    }
}
