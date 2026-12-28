using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // Native observation (ARC-DEV-202, bug B03, SM03; ARC_AREA_MAP_SMOKE_ONLY=loot-worn, map mode with --hero): an NPC of the map that
    // wears an item (a dead one if the map data has any, else the first living one in entity order, killed through the session's life
    // domain) is looted item by item through the host, as Take all does: the worn items move to the hero's list unwielded, nothing the
    // hero wears changes, and the body's list loses them. Gold, keys and ammunition stacks are other rules and stay; an unworn item the
    // host refuses is named, not required, and a worn one may be refused only for a script or the insert check. A living NPC that is
    // a follower of the hero is never the body. NONE without a hero, combat values or such an NPC.
    private async Task RunAreaLootWornSmokeAsync()
    {
        if (_areaSession is not { } session || session.QueryHero() is null || _combatHost is not { } combat || _inventoryHost?.Map(CurrentAreaMap) is null)
        { GD.Print($"ARC-DEV-202 native-smoke loot-worn NONE map={_readyMapName} (no hero, combat values or inventory)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-DEV-202 loot-worn smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_LOOT_WORN_SMOKE_FAILED");
        }
        if (InventoryOpen) EndInventory();
        var map = AreaRuntimes()[CurrentAreaMap];
        var mapId = new SessionMapId(map.RuntimeMap);
        static bool Admitted(SessionInventoryItem item) => item.Facts.Kind.Type is not (SessionItemType.Gold or SessionItemType.Key or SessionItemType.KeyRing or SessionItemType.Ammo);
        var wearers = session.QueryMapInventory(mapId)!.Holders.Where(h => h.Kind == SessionHolderKind.Npc && h.Items.Any(item => item.Facts.Worn && Admitted(item)) &&
                (h.Dead || session.QueryCompanion(h.Entity).Standing == CompanionStanding.Free))
            .OrderBy(h => h.Entity, StringComparer.Ordinal).ToArray();
        if (wearers.Length == 0) { GD.Print($"ARC-DEV-202 native-smoke loot-worn NONE map={map.RuntimeMap} (no NPC wears an item)"); return; }
        // ARC-RENDER-4167: a wearer of body armour first, so the loot's redrawn body is observed where the window has one.
        static bool Armoured(SessionHolderInventory h) => h.Items.Any(item => item.Facts.InventoryLocation == (int)Arcanum.Simulation.Equipment.EquipmentSlot.Armor && Admitted(item));
        var body = wearers.FirstOrDefault(h => h.Dead && Armoured(h)) ?? wearers.FirstOrDefault(Armoured) ?? wearers.FirstOrDefault(h => h.Dead) ?? wearers[0];
        if (!body.Dead && !session.QueryNpcKilled(body.Entity))
        {
            var build = combat.Build(session, map.RuntimeMap, body.Entity);
            Require(build.Combat is not null, $"{body.Entity}: no combat values ({build.Failure})");
            var killed = session.ApplyDamage(session.Version, build.Combat!.Target, new LifeDamage { HitPoints = LifeRules.MaxHitPoints(build.Combat.Facts, 0) + 1000, PlainDeath = true });
            Require(killed.Disposition != GameSessionDisposition.Rejected && session.QueryNpcKilled(body.Entity), $"{body.Entity}: killed: {killed.Failure}");
        }
        var listed = session.QueryMapInventory(mapId)!.Holders.Single(h => h.Entity == body.Entity);
        Require(listed.Dead, "the body is a dead NPC to loot");
        var worn = listed.Items.Where(item => item.Facts.Worn && Admitted(item)).Select(item => item.Entity).ToArray();
        var heroWorn = session.QueryEquipment().Worn.Select(item => (item.Slot, item.Entity)).ToArray();
        var taken = new List<string>(); var left = new List<string>();
        // ARC-UI-072 (B30): the window on the body in the game's art offers the doll view: the doll button shows the worn items in their slots,
        // a press on one released on a free cell of the hero's grid takes it, and the bag button brings the grid back.
        // ARC_AREA_LOOT_DOLL_CAPTURE=PATH.png saves a readback of the doll view before the take.
        OpenInventory(body.Entity);
        string? dragged = null;
        if (InventoryOpen && _inventoryPanel is { ArtMode: true } panel && panel._area is { LootLook: true } grid)
        {
            Require(grid.TogglesShown, "the doll and bag buttons are shown on a body");
            Require(!grid.BodyDoll, "the grid view shows first");
            Vector2 Centre((int X, int Y) at, int art) => new(at.X + grid.Look!.Art[art].GetWidth() / 2f, at.Y + grid.Look.Art[art].GetHeight() / 2f);
            var doll = Centre(AreaLootArtLayout.DollButton, AreaLootArtLayout.DollButtonArt);
            Require(grid.ToggleAt(doll) == true, "the point on the doll button hits it");
            grid.PressAt(doll); grid.ReleaseAt(doll);
            Require(grid.BodyDoll && grid.Held is null, "the doll button shows the doll view");
            var shown = panel.ViewForSelfTest!.BodyDoll.Where(slot => slot.Entity is not null).ToArray();
            Require(shown.Length > 0 && worn.Intersect(shown.Select(slot => slot.Entity!)).Any(), "the doll holds the body's worn items");
            // ARC-UI-1121 (B30, IW29, IW41–IW43): the doll view prints the body's damage and armour ratings and fills a too heavy weapon's slot; both come from the combat host.
            var ratings = panel.ViewForSelfTest!.BodyRatings;
            Require(ratings is not null, $"the doll view has the body's ratings ({body.Entity}: the combat host did not read them)");
            Require(ratings!.Damage >= 0 && ratings.Armour >= 0, $"the ratings are not negative (damage {ratings.Damage}, armour {ratings.Armour})");
            GD.Print($"ARC-UI-1121 loot-worn doll ratings body={body.Entity} damage={ratings.Damage} armour={ratings.Armour} weaponTooHeavy={ratings.WeaponTooHeavy} " +
                $"weaponWorn={shown.Any(slot => slot.Slot == Arcanum.Simulation.Equipment.EquipmentSlot.Weapon)}");
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_LOOT_DOLL_CAPTURE") is { Length: > 0 } capture)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var shot = GetViewport().GetTexture().GetImage();
                if (shot.SavePng(capture) != Error.Ok) throw new InvalidOperationException("AREA_LOOT_DOLL_CAPTURE_FAILED");
            }
            var wornSlot = shown.First(slot => worn.Contains(slot.Entity!));
            var rect = AreaLootArtLayout.BodySlotRects[wornSlot.Slot];
            var from = new Vector2(rect.X + rect.Width / 2f, rect.Y + rect.Height / 2f);
            var free = Enumerable.Range(0, SessionHeroGrid.Slots).Cast<int?>().FirstOrDefault(cell => AreaInventoryDrag.ItemAt(panel.ViewForSelfTest!.Grid, cell!.Value) is null);
            Require(free is not null, "a free cell in the hero's grid");
            grid.PressAt(from);
            Require(grid.Held is { Partner: true } held && held.Entity == wornSlot.Entity, "a press on the worn slot lifts its item");
            grid.ReleaseAt(AreaInventoryGridArea.CellCentre(free!.Value));
            // frames: an input event reaches the app within a few frames
            for (var frame = 0; frame < 4 && !session.QueryPcInventory().Any(item => item.Entity == wornSlot.Entity); frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(session.QueryPcInventory().Any(item => item.Entity == wornSlot.Entity), "the drag from the doll took the worn item to the hero");
            Require(session.QueryMapInventory(mapId)!.Holders.Single(h => h.Entity == body.Entity).Items.All(item => item.Entity != wornSlot.Entity), "the body lost it");
            Require(panel.ViewForSelfTest!.BodyDoll.All(slot => slot.Entity != wornSlot.Entity), "the doll shows the slot empty");
            dragged = wornSlot.Entity;
            var bag = Centre(AreaLootArtLayout.BagButton, AreaLootArtLayout.BagButtonArt);
            grid.PressAt(bag); grid.ReleaseAt(bag);
            Require(!grid.BodyDoll, "the bag button shows the grid again");
            // A broken item's picture (ledger R5763-1) in the hero's grid of this window and in the body's, where the body has an item in its shown rows.
            GD.Print($"ARC-UI-5763 loot-worn {await BrokenItemStepAsync(grid, session, "loot-hero", wornSlot.Entity!)}");
            GD.Print("ARC-UI-5763 loot-worn " + (panel.ViewForSelfTest!.LootGrid.FirstOrDefault(item => AreaLootArtLayout.ItemRect(item, 0) == AreaLootArtLayout.FullRect(item, 0)
                    && item.Kind.Type is not (SessionItemType.Gold or SessionItemType.Ammo)) is { } lying
                ? await BrokenItemStepAsync(grid, session, "loot-body", lying.Entity) : "loot-body not driven (no such item in the body's grid)"));
            // ARC-UI-1918 (IW26, IW30): the hero's own doll toggle of the same window (mode 2): its two buttons, the doll view with the hero's slots and no grid, and the bag button back.
            GD.Print($"ARC-UI-1918 loot-worn {await HeroDollWindowStepAsync(grid, panel.ViewForSelfTest!, "loot")} heroWorn={heroWorn.Length}");
            // ARC-UI-1925 (IW35, IW45): the cross-holder moves of the hero's doll slots: the item taken by the drag worn on a free hero slot, given to the body and taken and worn again.
            GD.Print($"ARC-UI-1925 loot-worn {(dragged is null ? "not driven (no item taken by the drag)" : await HeroDollLootMovesStepAsync(grid, panel, session, body.Entity, mapId, dragged))}");
            GD.Print($"ARC-UI-6489 loot-worn {(dragged is null ? "release not driven" : await LootReleaseStepAsync(grid, panel, session, body.Entity, mapId, dragged, wornSlot.Slot))}");
            GD.Print($"ARC-UI-6260 loot-worn {(dragged is null ? "loot swap not driven" : await LootSwapSoundsAsync(grid, panel, session, body.Entity, dragged))}");
            GD.Print($"ARC-UI-6393 loot-worn give coins={await GiveCoinsThroughWindowAsync(Require)}");
            GD.Print($"ARC-UI-6514 loot-worn coins on the hero's doll {await CoinsOnHeroDollStepAsync(grid, panel, session, body.Entity)}");
            // ARC-UI-1924 (IW46): the hero's hot spots of the same window (hidden until its doll toggle is set).
            GD.Print($"ARC-UI-1924 loot-worn {await StatHotSpotsStepAsync(grid, panel.ViewForSelfTest!, "loot")}");
        }
        else GD.Print($"ARC-DEV-202 loot-worn: no original-look window (open={InventoryOpen}); the doll view is not driven (named, the interface art does not read)");
        if (InventoryOpen) EndInventory();
        if (dragged is not null) taken.Add(dragged);
        listed = session.QueryMapInventory(mapId)!.Holders.Single(h => h.Entity == body.Entity);
        // The worn items first, so the hero's weight taken by the unworn ones cannot refuse them.
        foreach (var item in listed.Items.Where(Admitted).OrderByDescending(item => item.Facts.Worn).ToArray())
        {
            var result = _inventoryHost!.Loot(session, body.Entity, item.Entity);
            if (AreaInventoryHost.Moved(result)) taken.Add(item.Entity);
            else { left.Add($"{item.Entity}:{result.Failure}"); Require(!worn.Contains(item.Entity) || result.Failure is GameSessionFailure.ItemScriptUnsupported or GameSessionFailure.InsertRefused,
                $"the worn {item.Entity} of {body.Entity} was refused: {result.Failure}"); }
        }
        Require(worn.Any(taken.Contains), $"a worn item moved (worn {worn.Length}, left {string.Join(",", left)})");
        var pc = session.QueryPcInventory().Select(item => item.Entity).ToHashSet();
        Require(taken.All(pc.Contains), "every moved item is in the hero's list");
        var after = session.QueryMapInventory(mapId)!.Holders.Single(h => h.Entity == body.Entity).Items.Select(item => item.Entity).ToHashSet();
        Require(!taken.Any(after.Contains), "the body's list lost the moved items");
        Require(heroWorn.SequenceEqual(session.QueryEquipment().Worn.Select(item => (item.Slot, item.Entity))), "nothing the hero wears changed");
        GD.Print($"ARC-DEV-202 loot-worn body={body.Entity} doll={(dragged is null ? "not-driven" : "driven")} dragged={dragged ?? "-"} items={listed.Items.Count} worn={worn.Length} moved={taken.Count} wornMoved={worn.Count(taken.Contains)} left=[{string.Join(" ", left)}]");
        GD.Print($"ARC-RENDER-4167 loot-worn {await LootedBodyArtStepAsync(session, body.Entity, Require)}");
        GD.Print("ARC-DEV-202 native-smoke loot-worn PASS");
    }

    // ARC-RENDER-4167: the looted body is drawn with the art its NPC wears now (the fallen pose read from it), also after a quick save and load.
    private async Task<string> LootedBodyArtStepAsync(GameSessionOwner session, string entity, Action<bool, string> require)
    {
        if (_readyArea is not { } area || NpcRowOf(area, entity) is not { } found) return "worn-body not driven (no row of the body)";
        var row = found.Row;
        uint? Wanted(GameSessionOwner now) => AreaNpcWornArt.Changed(row, entity, now, item => _combatHost!.HeldItemFields(now, found.Map.RuntimeMap, entity, item)?.Item?.UseArtFragment);
        if (Wanted(session) is not { } aid) return "worn-body not driven (the body's armour or art did not change)";
        // A corpse of the map data lies in the stored art's own dead pose (the redressed body itself); only a body the session killed is drawn from a fallen pose.
        var mapDead = found.Map.Seed.Holders.Any(holder => holder.Entity == entity && holder.Dead);
        async Task<uint> DrawnAsync()
        {
            for (var frame = 0; frame < 4; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            require(NpcT0Body(row.Key) is { } stand && TryBodyVisual(stand.Visual, out var visual) && visual.RawArt == aid, $"the body's art is 0x{aid:X8}");
            require(AreaMovingCommands()?.FirstOrDefault(command => command.Identity == row.Key) is { } drawn && TryBodyVisual(drawn.Visual, out var shown) && shown.RawArt == aid, "the body drawn is of that art");
            require(mapDead || _fallenBodies.ContainsKey(row.Key), "a body the session killed lies in its fallen pose");
            return aid;
        }
        await DrawnAsync();
        var heldAtSave = HoldForPutBackSounds(session);
        require(heldAtSave is not null, "the hero holds something that can be lifted");
        QuickSave();
        require(_gameCursorItem is null, "the quick save puts the held item back");
        RequireHeardItemSounds("a quick save with an item on the game cursor", $"drop {heldAtSave}");
        GD.Print($"ARC-UI-6502 put back at the quick save: {heldAtSave}");
        var heldAtLoad = HoldForPutBackSounds(session);
        QuickLoad();
        for (var frame = 0; frame < 4; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        require(_gameCursorItem is null, "a loaded game has an empty cursor");
        RequireItemSounds("a quick load with an item on the game cursor");
        GD.Print($"ARC-UI-6493 quick load over a held item: {heldAtLoad ?? "not driven (nothing to lift)"}");
        require(_areaSession is { } loaded && !ReferenceEquals(loaded, session), "the quick load gave a new session");
        require(Wanted(_areaSession!) == aid, "the loaded session derives the same art");
        await DrawnAsync();
        return $"worn-body entity={entity} art=0x{aid:X8} drawn, also after a quick save and load";
    }
}
