using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // Native observation (ARC-DEV-333, bug B48, triage F2; ARC_AREA_MAP_SMOKE_ONLY=loot-room, map mode with --hero): a take that has no free place in the hero's
    // grid is refused and the item stays where it was (the insert check's room, code 2, ledger WE4). A dead body of the map with at least two plain items (no
    // script, no gold, key or ammunition; a living NPC that is not a follower is killed through the session's life domain when no dead one has them) is looted
    // with the window's Take all. Its items are sized through the session's art hook (a 10-wide frame as high as the hero's free rows allow, so that some but not all
    // fit); the take moves the items that fit and leaves the rest in the body, no item of the hero is held outside the grid, a second Take all changes nothing, and
    // once the hook gives the items one cell each the next Take all takes the rest. The viewer's own art hook is attached again at the end. NONE without a hero,
    // combat values or such a body.
    private async Task RunAreaLootRoomSmokeAsync()
    {
        if (_areaSession is not { } session || session.QueryHero() is null || _combatHost is not { } combat || _inventoryHost?.Map(CurrentAreaMap) is null)
        { GD.Print($"ARC-DEV-333 native-smoke loot-room NONE map={_readyMapName} (no hero, combat values or inventory)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-DEV-333 loot-room smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_LOOT_ROOM_SMOKE_FAILED");
        }
        if (InventoryOpen) EndInventory();
        var map = AreaRuntimes()[CurrentAreaMap];
        var mapId = new SessionMapId(map.RuntimeMap);
        static bool Plain(SessionInventoryItem item) =>
            item.Facts.Kind.Type is not (SessionItemType.Gold or SessionItemType.Key or SessionItemType.KeyRing or SessionItemType.Ammo) &&
            !item.Facts.HasScript(SessionScriptPoint.Get) && !item.Facts.HasScript(SessionScriptPoint.RemoveItem) &&
            !item.Facts.HasScript(SessionScriptPoint.InsertItem) && !item.Facts.HasScript(SessionScriptPoint.WieldOff);
        var bodies = session.QueryMapInventory(mapId)!.Holders.Where(h => h.Kind == SessionHolderKind.Npc && h.Items.Count(Plain) >= 2 &&
                (h.Dead || session.QueryCompanion(h.Entity).Standing == CompanionStanding.Free))
            .OrderBy(h => h.Entity, StringComparer.Ordinal).ToArray();
        if (bodies.Length == 0) { GD.Print($"ARC-DEV-333 native-smoke loot-room NONE map={map.RuntimeMap} (no NPC holds two plain items)"); return; }
        var body = bodies.FirstOrDefault(h => h.Dead) ?? bodies[0];
        if (!body.Dead && !session.QueryNpcKilled(body.Entity))
        {
            var build = combat.Build(session, map.RuntimeMap, body.Entity);
            Require(build.Combat is not null, $"{body.Entity}: no combat values ({build.Failure})");
            var killed = session.ApplyDamage(session.Version, build.Combat!.Target, new LifeDamage { HitPoints = LifeRules.MaxHitPoints(build.Combat.Facts, 0) + 1000, PlainDeath = true });
            Require(killed.Disposition != GameSessionDisposition.Rejected && session.QueryNpcKilled(body.Entity), $"{body.Entity}: killed: {killed.Failure}");
        }
        IReadOnlyList<SessionInventoryItem> Listed() => session.QueryMapInventory(mapId)!.Holders.Single(h => h.Entity == body.Entity).Items;
        var plain = Listed().Where(Plain).Select(item => item.Entity).ToArray();
        Require(plain.Length >= 2, $"{body.Entity} holds two plain items ({plain.Length})");
        var plainSet = plain.ToHashSet(StringComparer.Ordinal);

        // The height of a 10-wide frame such that the hero's free places take some of the plain items but not all (the first free place for the size, item by item, 0x4675A0).
        // The hero's gold pile may wait for a cell like before (the coins are another rule): it does not count.
        int Waiting() => session.QueryHeroGrid().Unplaced.Count(entity => entity != SessionHeroGrid.GoldEntity);
        var baselineUnplaced = Waiting();
        int Fits(int rows)
        {
            var occupied = InventoryGridRules.Occupied(session.QueryHeroGrid().Items.Select(item => new InventoryGridItem(item.Slot, item.Width, item.Height)), SessionHeroGrid.Rows);
            var count = 0;
            foreach (var _ in plain)
            {
                var slot = InventoryGridRules.FindSlot(occupied, SessionHeroGrid.Columns, rows);
                if (slot < 0) break;
                for (var row = 0; row < rows; row++)
                    for (var column = 0; column < SessionHeroGrid.Columns; column++) occupied[slot + row * SessionHeroGrid.Columns + column] = true;
                count++;
            }
            return count;
        }
        var height = Enumerable.Range(1, SessionHeroGrid.Rows).FirstOrDefault(rows => Fits(rows) is var fits && fits >= 1 && fits < plain.Length);
        if (height == 0) { GD.Print($"ARC-DEV-333 native-smoke loot-room NONE map={map.RuntimeMap} (the hero's free rows cannot take some of {plain.Length} items and not all)"); return; }
        var predicted = Fits(height);

        // The items are sized through the session's art hook; the viewer's own hook is attached again at the end.
        void Hook(uint frameHeight) => session.AttachItemArtSizes((item, kind) => plainSet.Contains(item) ? (320u, frameHeight) : InventoryItemArtSize(session, item, kind));
        Hook((uint)height * 32);
        Require(session.QueryItemCells(plain[0]) == (SessionHeroGrid.Columns, height), $"the hook sizes {plain[0]} as {SessionHeroGrid.Columns} x {height}");
        try
        {
            OpenInventory(body.Entity);
            Require(InventoryOpen && InventoryActive, "the window on the body opens");
            // ARC-UI-3370: with the game's art the body window's Take all (three frames) and arrange (two) buttons show the frame of their state; the walk releases away, so nothing is taken.
            if (_inventoryPanel is { ArtMode: true } lootPanel && lootPanel._area is { LootLook: true } lootArea)
            {
                var frames = await ButtonFrameStatesAsync(lootArea, AreaWindowButton.TakeAll, AreaWindowButton.Arrange);
                Require(frames == "PASS arts=808:3,340:2", "the frame counts of the body window's buttons: " + frames);
                GD.Print($"ARC-UI-3370 native-smoke button-frames loot {frames}");
            }
            // ARC-UI-1194: with ARC_AREA_WINDOW_ART the body window's doll view (the loot doll 349 over the loot art) is checked in the window-art mode under test and captured.
            if (WindowArtSmokeRequested)
            {
                Require(_inventoryPanel is { ArtMode: true } && _inventoryPanel._area is { TogglesShown: true }, "the body window shows the original's look with its doll toggles");
                var bodyArea = _inventoryPanel!._area;
                bodyArea.SetBodyDoll(true);
                // ARC-UI-1751: the body window's own buttons are drawn in both views: Take all and the doll and bag toggles.
                await WindowArtSmokeAsync("loot-doll", bodyArea, [AreaLootArtLayout.LootArt, AreaLootArtLayout.DollViewArt, AreaInventoryHole.LootArt, AreaLootArtLayout.TakeAllArt, AreaLootArtLayout.DollButtonArt, AreaLootArtLayout.BagButtonArt]);
                bodyArea.SetBodyDoll(false);
            }
            var before = session.QueryPcInventory().Count;
            var refusalsBefore = _itemRefusalMessagesPosted;
            // ARC-UI-5614, ARC-UI-5667: with the game's art one of the body's items is dragged onto Take all and held there. By the game's own rules (Steamwoven) the button does not answer and the item goes back; under the Original rules
            // the repeat presses it: the item goes back first and the take runs once; what does not fit stays in the body.
            if (_inventoryPanel is { ArtMode: true } handPanel && handPanel._area is { LootLook: true } handArea && handPanel.ViewForSelfTest!.LootGrid.FirstOrDefault(item => AreaLootArtLayout.ItemRect(item, handArea.LootScroll) is not null) is { } inHand)
            {
                var all = session.QueryPcInventory().Select(item => item.Entity).Concat(Listed().Select(item => item.Entity)).Order(StringComparer.Ordinal).ToArray();
                var asked = 0;
                void Asked() => asked++;
                var inPlay = handArea.InterfaceRules;
                Require(ReferenceEquals(inPlay?.Invoke(), session.Rules.Interface), "the window asks the game's rules");
                handArea.TakeAllRequested += Asked;
                try
                {
                    foreach (var rules in InterfaceRuleProfile.All)
                    {
                        handArea.InterfaceRules = rules == session.Rules.Interface ? inPlay : () => rules;
                        var rect = AreaLootArtLayout.ItemRect(inHand, handArea.LootScroll)!.Value;
                        var button = handArea.ButtonCentreForSelfTest(AreaWindowButton.TakeAll);
                        handArea.PressAt(new(rect.X + rect.Width / 2f, rect.Y + rect.Height / 2f));
                        Require(handArea.Held?.Entity == inHand.Entity, "the press lifts the body's item");
                        handArea.MoveAt(button); handArea.PollHeld((long)Time.GetTicksMsec() + 1000); handArea.ReleaseAt(button);
                        // frames: the deferred action runs at the end of the frame
                        for (var frame = 0; frame < 3; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                        Require(asked == (rules.HeldListPressRepeats ? 1 : 0) && handArea.Held is null, $"{rules.Name}: Take all asked {asked} times, nothing in hand");
                    }
                }
                finally { handArea.TakeAllRequested -= Asked; handArea.InterfaceRules = inPlay; }
                Require(session.QueryPcInventory().Select(item => item.Entity).Concat(Listed().Select(item => item.Entity)).Order(StringComparer.Ordinal).SequenceEqual(all), "no item is lost or doubled");
                GD.Print($"ARC-UI-5614 native-smoke take-all-in-hand PASS item={inHand.Entity}");
            }
            else TakeAllFromBody();
            var movedFirst = plain.Where(entity => session.QueryPcInventory().Any(item => item.Entity == entity)).ToArray();
            var leftFirst = Listed().Where(Plain).Select(item => item.Entity).ToArray();
            var grid = session.QueryHeroGrid();
            Require(movedFirst.Length >= 1, $"Take all moved some of {plain.Length} items (predicted {predicted}): {_inventoryStatus}");
            Require(movedFirst.Length <= predicted, $"no more items moved than the free places allow ({movedFirst.Length} > {predicted})");
            Require(leftFirst.Length >= 1 && movedFirst.Length + leftFirst.Length == plain.Length, $"what did not fit stays in the body ({movedFirst.Length} moved, {leftFirst.Length} left of {plain.Length})");
            Require(_inventoryStatus.Contains("no free room", StringComparison.Ordinal), $"the status names the refusal: {_inventoryStatus}");
            Require(Waiting() == baselineUnplaced, $"no item is held outside the grid ({Waiting()} vs {baselineUnplaced})");
            Require(movedFirst.All(entity => grid.Items.Any(item => item.Entity == entity)), "every moved item has its place in the grid");

            // Every plain item left in the body was refused for room (not for weight): asked once more, each answers the room.
            foreach (var entity in leftFirst)
            {
                var again = _inventoryHost!.Loot(session, body.Entity, entity);
                Require(!AreaInventoryHost.Moved(again) && again.Verdict == SessionInsertVerdict.NoRoom, $"{entity} stayed for lack of room ({again.Failure}, {again.Verdict})");
            }

            // A right release on an item that finds no room is silent.
            if (_inventoryPanel!._area is { LootLook: true } loot && _inventoryPanel.ViewForSelfTest!.LootGrid.FirstOrDefault(item => leftFirst.Contains(item.Entity) && AreaLootArtLayout.ItemRect(item, loot.LootScroll) is not null) is { } full)
            {
                var spot = AreaLootArtLayout.ItemRect(full, loot.LootScroll)!.Value;
                // The message is posted by the frame after the move.
                async Task Frames() { for (var frame = 0; frame < 4; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
                var refusals = _itemRefusalMessagesPosted;
                Require(refusals == refusalsBefore, $"Take all says nothing about the room ({refusals - refusalsBefore})");
                _itemSounds.Clear();
                loot.RightReleaseAt(new(spot.X + spot.Width / 2f, spot.Y + spot.Height / 2f));
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                RequireHeardItemSounds($"a right release on {full.Entity} without room");
                // The right release has its line only under Steamwoven (R6490-2), a drag onto the hero's grid in both modes (R6490-1).
                var silent = session.Rules.Items.RefusedRightReleaseTakeIsSilent;
                await Frames();
                Require(_itemRefusalMessagesPosted == refusals + (silent ? 0 : 1), $"a right release posts {(silent ? "nothing" : "one line")} ({_itemRefusalMessagesPosted - refusals})");
                refusals = _itemRefusalMessagesPosted;
                TakeFromBody(full.Entity);
                await Frames();
                Require(_itemRefusalMessagesPosted == refusals + 1, $"a drag posts one line ({_itemRefusalMessagesPosted - refusals})");
                await SaveLootViewAsync("ARC_AREA_LOOT_TAKE_CAPTURE", Require);
                GD.Print($"ARC-UI-6490 loot-room take refused item={full.Entity} body={body.Entity}");
            }

            // A second Take all changes nothing for the plain items: the room did not grow.
            var pcAfterFirst = session.QueryPcInventory().Count;
            TakeAllFromBody();
            Require(plain.Count(entity => session.QueryPcInventory().Any(item => item.Entity == entity)) == movedFirst.Length, "a second Take all moves no further plain item");
            Require(Waiting() == baselineUnplaced, "still no item outside the grid");

            // The room grows (the hook gives every item one cell): the next Take all takes what stayed.
            Hook(32);
            _itemSounds.Clear();
            TakeAllFromBody();
            Require(_itemSounds.Count == 1 && _itemSounds.Peek().Action == Arcanum.Simulation.Sound.ItemSoundAction.Drop, $"Take all plays one drop sound ({string.Join(", ", _itemSounds)})");
            var leftLast = Listed().Where(Plain).Select(item => item.Entity).ToArray();
            Require(leftLast.Length < leftFirst.Length, $"with room the next Take all takes more ({leftLast.Length} left of {leftFirst.Length})");
            Require(Waiting() == baselineUnplaced, "no item outside the grid at the end");
            await GiveWithoutRoomStepAsync(session, body.Entity, plain.Where(entity => session.QueryPcInventory().Any(item => item.Entity == entity)).ToArray(), () => Listed().Count, Require);
            // ARC-UI-1194: with ARC_AREA_WINDOW_ART the hero's own inventory window (the pack, the doll and the lens 233) is checked and captured too.
            if (WindowArtSmokeRequested)
            {
                if (InventoryOpen) EndInventory();
                OpenInventory();
                Require(_inventoryPanel is { ArtMode: true }, "the own window shows the original's look");
                await WindowArtSmokeAsync("inventory", _inventoryPanel!._area, [AreaInventoryArtLayout.PackArt, AreaInventoryArtLayout.DollArt, AreaInventoryHole.InventoryArt, AreaInventoryArtLayout.ArrangeArt]);
                // ARC-UI-1196: and the logbook (the opt-in bar smoke does not reach it: issue #1759).
                await LogbookArtSmokeAsync();
            }
            GD.Print($"ARC-DEV-333 loot-room body={body.Entity} plain={plain.Length} frameRows={height} predicted={predicted} moved={movedFirst.Length} left={leftFirst.Length} later={leftLast.Length} pc={before}->{pcAfterFirst}");
        }
        finally
        {
            if (InventoryOpen) EndInventory();
            session.AttachItemArtSizes((item, kind) => InventoryItemArtSize(session, item, kind));
        }
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GD.Print("ARC-DEV-333 native-smoke loot-room PASS");
    }

    // One of the hero's items, sized by the art hook as the body's whole grid, is given and fills it. The next is released on that grid and then right-released: both times it stays in its place in the hero's grid
    // and the player reads line 102 of mes\item.mes (0x4673F0, R5773-4). ARC_AREA_LOOT_GIVE_CAPTURE saves the view with the bars after the first release to the caller's ignored path (never committed).
    private async Task GiveWithoutRoomStepAsync(GameSessionOwner session, string body, string[] own, Func<int> listed, Action<bool, string> require)
    {
        if (own.Length < 2 || listed() != 0) { GD.Print($"ARC-UI-6252 loot-room give not driven (the hero has {own.Length} plain items, the body {listed()})"); return; }
        var (slab, item) = (own[0], own[1]);
        session.AttachItemArtSizes((entity, kind) => entity == slab ? (320u, InventoryGridRules.CritterRows * 32u) : InventoryItemArtSize(session, entity, kind));
        GiveToHolder(new(AreaInventoryDropKind.Give, new(slab, null, 0), GridSlot: 0));
        int? Place() => session.QueryHeroGrid().Items.FirstOrDefault(placed => placed.Entity == item)?.Slot;
        var (place, revision) = (Place(), session.Version);
        require(listed() == 1 && place is not null, $"{slab} fills the body and {item} has its place: {_inventoryStatus}");
        foreach (var slot in new int?[] { 0, null })
        {
            var posted = _itemRefusalMessagesPosted;
            _itemSounds.Clear();
            if (slot is not null) GiveToHolder(new(AreaInventoryDropKind.Give, new(item, null, 0), GridSlot: slot));
            else
            {
                // Through the grid, as the player's button goes: the release's sounds are the window's, not the move's.
                var grid = _inventoryPanel!._area;
                require(grid.LootLook, "the loot window shows the original's look");
                grid.SetHeroDoll(false);
                grid.RightReleaseAt(AreaInventoryGridArea.CellCentre(_inventoryPanel.ViewForSelfTest!.Grid.First(entry => entry.Entity == item).Slot));
            }
            // frames: the message is posted by the frame after the move
            for (var frame = 0; frame < 8 && _itemRefusalMessagesPosted == posted; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (slot is not null) await SaveLootViewAsync("ARC_AREA_LOOT_GIVE_CAPTURE", require);
            var how = slot is null ? "right release" : "drag";
            require(Place() == place && listed() == 1 && session.Version == revision, $"{how}: {item} stays in its place with the hero: {_inventoryStatus}");
            require(_itemRefusalMessagesPosted == posted + 1 && _inventoryStatus.Contains("the holder has no free room", StringComparison.Ordinal), $"{how}: one message ({_itemRefusalMessagesPosted - posted}): {_inventoryStatus}");
            if (slot is null) RequireHeardItemSounds("a right release of the hero's item the holder has no room for");
        }
        GD.Print($"ARC-UI-6252 loot-room give refused item={item} body={body}, the right release silent");
    }

    // The view with the bars goes to the path the variable names, the caller's ignored one (never committed); nothing without it.
    private async Task SaveLootViewAsync(string variable, Action<bool, string> require)
    {
        if (System.Environment.GetEnvironmentVariable(variable) is not { Length: > 0 } capture) return;
        var bar = _gameBarForSelfTest;
        _gameBarForSelfTest = true;
        for (var frame = 0; frame < 6; frame++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = GetViewport().GetTexture().GetImage();
        require(image.SavePng(capture) == Error.Ok, "the capture saved to " + capture);
        _gameBarForSelfTest = bar;
    }
}
