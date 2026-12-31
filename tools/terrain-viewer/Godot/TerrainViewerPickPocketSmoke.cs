using Arcanum.Data.Area;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Skills;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // Native observation (ARC-SKILLS-010, ARC_AREA_MAP_SMOKE_ONLY=pickpocket, map mode with --hero): the AI turns on (the start reads the
    // hero's sight and the victim's view through its host), the hero stands next to a living free NPC that holds a plain item, the palette's
    // Pick pocket arms the skill and the start opens the window in steal mode. A fated theft moves the item to the hero, a fated plant moves
    // it back, then plain thefts run until one is noticed or ten are done; each started attempt closes the window (GT144) and the stage opens it again, one that cannot start leaves it open. A critter
    // the flags refuse floats the refusal. NONE without a living NPC with such an item that the hero sees from a cell next to it.
    // ARC-UI-065: with the game's art the steal window shows the loot frame without Take all (IW30), the theft is a press on the victim's
    // grid released on the hero's, the plant the reverse (IW35), and the first plain theft a right release on the victim's item (IW36);
    // ARC_AREA_STEAL_CAPTURE=PATH.png saves a readback of the window.
    private async Task RunAreaPickPocketSmokeAsync()
    {
        if (_areaSession is not { } session || session.QueryHero() is null || _combatHost is not { } combat || _readyArea is not { } area ||
            _inventoryHost?.Map(CurrentAreaMap) is not { } inventory)
        { GD.Print($"ARC-SKILLS-010 native-smoke pickpocket NONE map={_readyMapName} (no hero, combat values or inventory)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-SKILLS-010 pickpocket smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_PICK_POCKET_SMOKE_FAILED");
        }
        if (InventoryOpen) EndInventory();
        var map = AreaRuntimes()[CurrentAreaMap];
        var mapId = new SessionMapId(map.RuntimeMap);
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime; var bars = _gameBarForSelfTest;
        _worldFocusSimulationForSelfTest = true;
        _aiForSmoke = true;
        try
        {
            _worldFocused = true;
            Require(AreaAiHostNow() is not null, "the AI host is up");
            await PreparePocketLineViewAsync();
            // ARC-DEV-1338: a worn item is stolen too (PP3, PP12: the move takes it off its slot), so weapons, armour and generic items qualify again (ARC-DEV-1330 had left them out while the session refused a worn item).
            bool Plain(SessionInventoryItem item) => item.Facts.Kind.Type is not (SessionItemType.Gold or SessionItemType.Ammo or SessionItemType.Key or SessionItemType.KeyRing)
                && item.Facts.ScriptPoints.Count == 0 && !item.Facts.NoDrop;
            var holders = session.QueryMapInventory(mapId)!.Holders
                .Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && session.QueryCompanion(h.Entity).Standing == CompanionStanding.Free && inventory.TryGetRow(h.Entity, out var row) &&
                    row.Scope == AreaScope.Core && row.WorldX is not null && combat.Fields(map.RuntimeMap, h.Entity) is { Critter: not null }
                    // ARC-WORLD-114: an NPC a script switched off is not drawn and cannot be pressed.
                    && !AreaRemovedObjects().Contains(row.Key))
                .OrderBy(h => h.Entity, StringComparer.Ordinal).ToArray();
            var refused = holders.FirstOrDefault(h => combat.Fields(map.RuntimeMap, h.Entity) is { Critter: { } c } && PickPocketRules.NotAllowed(c.Flags, c.Flags2));
            var candidates = holders.Where(h => h.Items.Any(Plain) && combat.Fields(map.RuntimeMap, h.Entity) is { Critter: { } c } && !PickPocketRules.NotAllowed(c.Flags, c.Flags2)).ToArray();
            string? victim = null; var openedFar = false; var tried = new List<string>();
            foreach (var holder in candidates.Take(12))
            {
                var row = inventory.Row(holder.Entity);
                var npcCell = map.Chart.ToChart(new(row.WorldX!.Value, row.WorldY!.Value));
                CellCoord? next = null;
                // ARC-DEV-186: a cell three away first (the window opens at sight distance, without a walk), else one beside the NPC.
                var wantFar = true;
                foreach (var (dx, dy) in new[] { (3, 0), (-3, 0), (0, 3), (0, -3), (3, 3), (-3, -3), (3, -3), (-3, 3), (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1) })
                {
                    var near = new CellCoord(npcCell.X + dx, npcCell.Y + dy);
                    if (!map.Chart.Contains(near)) continue;
                    CellCoord cell;
                    try { cell = AreaSmokeStandable(map, near, 1); } catch (InvalidOperationException) { continue; }
                    var apart = Math.Max(Math.Abs(cell.X - npcCell.X), Math.Abs(cell.Y - npcCell.Y));
                    if (apart is 1 or >= 2 and <= 4) { next = cell; wantFar = apart >= 2; break; }
                }
                if (next is not { } stand) { tried.Add($"{holder.Entity[^6..]}:no-cell"); continue; }
                AreaSmokePlace(map, stand);
                for (var i = 0; i < 3; i++) AreaSmokeFrame();
                ArmPickPocket();
                Require(PickPocketArmed && TargetsMatchStack, "the palette's Pick pocket arms the skill: " + _inventoryStatus);
                // ARC-DEV-110 (MIG16 S3): the armed skill is interface mode 2 (skill target) over the base, with the skill cursor (SA41).
                Require(_interfaceWindows.Stack.Current == InterfaceMode.SkillTarget && _interfaceWindows.Stack.Depth == 2 && CursorMode == AreaCursorMode.SkillTarget,
                    "the armed skill is mode 2 on the stack: " + StackText());
                // The press that starts the skill leaves mode 2 before it opens the window; the smoke starts the attempt itself, so the
                // steal window opens over the armed skill and replaces it (SA40: a window replaces the top mode).
                StartPickPocket(holder.Entity);
                if (InventoryOpen)
                    Require(!PickPocketArmed && TargetsMatchStack && _interfaceWindows.Stack.Depth == 2 && WindowPanelsMatchStack,
                        "the steal window replaced the armed skill's mode: " + StackText());
                else CancelPickPocket("the start opened no window");
                if (InventoryOpen && _inventoryPanel!.Holder == holder.Entity) { victim = holder.Entity; openedFar = wantFar; break; }
                tried.Add($"{holder.Entity[^6..]}:{_lastPickPocketStart?.Open?.ToString() ?? "none"}/{_lastPickPocketStart?.Detail}");
            }
            if (victim is null)
            {
                GD.Print($"ARC-SKILLS-010 native-smoke pickpocket NONE map={_readyMapName} (candidates={candidates.Length}; {string.Join("; ", tried)})");
                return;
            }
            var view = _inventoryPanel!.ViewForSelfTest!;
            Require(view.Steal && view.Holder == victim, "the window is in steal mode on the victim");
            var current = session.QueryMapInventory(mapId)!.Holders.Single(h => h.Entity == victim).Items;
            var item = view.Loot.Select(line => line.Entity).First(entity => current.Any(i => i.Entity == entity && Plain(i)));
            bool HeroHolds(string entity) => session.QueryPcInventory().Any(i => i.Entity == entity) || session.QueryMadeItems().Any(i => i.Entity == entity) ||
                session.QueryHeroKit().Any(i => i.Entity == entity);
            bool VictimHolds(string entity) => session.QueryMapInventory(mapId)!.Holders.Single(h => h.Entity == victim).Items.Any(i => i.Entity == entity);
            void Fated()
            {
                Require(session.GrantHeroFatePoint(session.Version).Disposition == GameSessionDisposition.Changed, "a fate point");
                Require(session.ArmHeroFate(session.Version, FateKind.PickPocket).Disposition == GameSessionDisposition.Changed, "the pick-pocket fate armed");
            }
            var panel = _inventoryPanel;
            var grid = panel._area;
            var art = panel.ArtMode && grid.LootLook;
            Vector2? VictimPoint(string entity) =>
                panel.ViewForSelfTest!.LootGrid.FirstOrDefault(i => i.Entity == entity) is { } shown && AreaLootArtLayout.ItemRect(shown, grid.LootScroll) is { } r
                    ? new Vector2(r.X + r.Width / 2, r.Y + r.Height / 2) : null;
            if (art)
            {
                Require(grid.Mode == AreaInventoryMode.Steal && grid.LookMode == AreaInventoryMode.Steal, "the frame draws the steal window (mode 3)");
                Require(!AreaLootArtLayout.HitTest(AreaLootArtLayout.TakeAll.X + 1, AreaLootArtLayout.TakeAll.Y + 1, 0, (0, 0)).TakeAll &&
                    !panel._takeAll.Visible, "no Take all in the steal window");
                Require(view.HolderImage is { } image && grid.Look!.Art.ContainsKey(image), $"the victim's image {view.HolderImage?.ToString() ?? "none"} reads");
                Require(panel.RoundViewShown, "the steal window's round view shows the game view");
                await RequireRestedFillAsync("steal", grid, Require);
                if (System.Environment.GetEnvironmentVariable("ARC_AREA_STEAL_CAPTURE") is { Length: > 0 } capture)
                {
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    using var shot = GetViewport().GetTexture().GetImage();
                    if (shot.SavePng(capture) != Error.Ok) throw new InvalidOperationException("AREA_STEAL_CAPTURE_FAILED");
                }
                // ARC-UI-1918 (IW26, IW30): the hero's own doll toggle of the steal window (mode 3).
                GD.Print($"ARC-UI-1918 pickpocket {await HeroDollWindowStepAsync(grid, panel.ViewForSelfTest!, "steal")}");
            }
            // The fated theft: a drag from the victim's grid to a free cell of the hero's in the original look, else the Steal button's take.
            var dragged = "-";
            // A drop is queued deferred: wait a few frames for its attempt (a capture's post-draw await can skip one flush).
            var attemptDistance = int.MaxValue;
            string? released = null; // the item a release of the original look started the attempt with
            async Task Made()
            {
                // frames: a release is a deferred call
                for (var frame = 0; frame < 8 && _lastPickPocket is null && !_pickPocketTrying && InventoryOpen; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                if (dragged == "-" && System.Environment.GetEnvironmentVariable("ARC_AREA_STEAL_STARTED_CAPTURE") is { Length: > 0 } started)
                {
                    for (var i = 0; i < 2; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    using var shot = GetViewport().GetTexture().GetImage();
                    Require(shot.SavePng(started) == Error.Ok, "the view after the start was not saved");
                }
                Require(!InventoryOpen && _pickPocketVictim is null, "the started attempt closed the steal window: " + _inventoryStatus);
                // The item is put back with its drop sound before the attempt starts (0x575770), and a right release lifts it first (0x5754C0): one lift and one drop sound either way.
                if (released is { } sounding) RequireHeardItemSounds("a started attempt", $"lift {sounding}", $"drop {sounding}");
                var measured = released is not null;
                released = null;
                var before = WatchPocketLine();
                // ARC-DEV-184/186: the attempt is goal 86's node on the table (after the walk of goal 33 in the open map), asked for at the frame's safe point: the frames tick the area clock until it ran.
                // frames: each iteration steps the synthetic world clock
                for (var frame = 0; frame < 600 && _lastPickPocket is null; frame++) { AreaSmokeFrame(); ProcessPickPocketPending(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
                attemptDistance = HeroDistance() ?? int.MaxValue;
                Require(!InventoryOpen, "the attempt opened no window: " + _inventoryStatus);
                Require(!measured || _itemSounds.Count == 0, "the attempt itself moves its item silently");
                RequirePocketLine(before, Require);
                if (ReferenceEquals(_messageLog.Shown, _messageLog.LastPosted)) await SavePocketLineViewAsync(_lastPickPocket is { Result.Moved: > 0 } ? "success" : "failure", Require);
            }
            // The next attempt needs the window again: the skill is used on the victim anew, once the run of the last one is over.
            void Reopen()
            {
                // frames: the skill run ends on the area clock
                for (var frame = 0; frame < 60 && HeroRunsHost() is { SkillRun: not null }; frame++) AreaSmokeFrame();
                StartPickPocket(victim);
                Require(InventoryOpen && _pickPocketVictim == victim, "the steal window opens again: " + _inventoryStatus);
            }
            async Task Attempted() { await Made(); if (_lastPickPocket is { Result.Noticed: false }) Reopen(); }
            async Task Steal(string entity)
            {
                if (art && VictimPoint(entity) is { } from)
                {
                    var free = Enumerable.Range(0, SessionHeroGrid.Slots).Cast<int?>().FirstOrDefault(cell => AreaInventoryDrag.ItemAt(panel.ViewForSelfTest!.Grid, cell!.Value) is null);
                    Require(free is not null, "a free cell of the hero's grid for the theft");
                    await QuietItemSoundsAsync(); released = entity;
                    grid.PressAt(from);
                    Require(grid.Held is { Partner: true } held && held.Entity == entity, "the press on the victim's grid holds its item");
                    grid.ReleaseAt(AreaInventoryGridArea.CellCentre(free!.Value));
                    await Attempted();
                    dragged = "steal";
                }
                else { TakeFromBody(entity); await Attempted(); }
            }

            // ARC-DEV-186: when the window opened with the hero out of reach, the first fated theft is the skill goal 33 that walks
            // within reach 1 (goal 8, the window closed) before goal 86 makes the attempt.
            int? HeroDistance() => inventory.Row(victim) is { } row && HeroWorldCell() is { } hero && LiveWorldCell(row) is var (vx, vy)
                ? (int)Math.Max(Math.Abs(vx - hero.X), Math.Abs(vy - hero.Y)) : null;
            var far = openedFar;
            Require(far == (HeroDistance() > AreaInventoryHost.Reach), "the window opened where the hero stands: " + HeroDistance());
            Fated();
            var alignment = session.QueryHero()!.Alignment;
            _lastPickPocket = null;
            RefusedStartKeepsWindow(session, victim, item, Require);
            await Steal(item);
            // The victim may step on in the frame after the attempt (the world runs): one cell of slack, the attempt itself needs reach 1.
            Require(!far || attemptDistance <= AreaInventoryHost.Reach + 1, $"the attempt walked the hero within reach 1 of the victim: {attemptDistance}, {_inventoryStatus}");
            Require(_lastPickPocket is { Result: { Disposition: GameSessionDisposition.Changed, Moved: 1, FateUsed: true, Noticed: false } }, "a fated theft: " + _inventoryStatus);
            Require(HeroHolds(item) && !VictimHolds(item) && InventoryOpen, "the item moved to the hero: " + _inventoryStatus);
            var stolenAlignment = _lastPickPocket!.Value.Result.Alignment;
            if (art) await StealWithoutRoomStepAsync(session, victim, item, plant: true, null, Require);
            Fated();
            _lastPickPocket = null;
            // The fated plant: a drag from the hero's grid to a free place of the victim's shown rows in the original look, else Plant.
            async Task Plant(string entity, string step)
            {
                var placed = panel.ViewForSelfTest!.Grid.FirstOrDefault(i => i.Entity == entity);
                var spot = Enumerable.Range(grid.LootScroll * AreaLootArtLayout.Columns, AreaLootArtLayout.ShownRows * AreaLootArtLayout.Columns)
                    .Cast<int?>().FirstOrDefault(location => AreaLootArtLayout.ItemAt(panel.ViewForSelfTest!.LootGrid, location!.Value) is null);
                if (art && placed is not null && spot is { } location)
                {
                    await QuietItemSoundsAsync(); released = entity;
                    grid.StillAt(AreaInventoryGridArea.CellCentre(placed.Slot));
                    grid.PressAt(AreaInventoryGridArea.CellCentre(placed.Slot));
                    Require(grid.Held is { Partner: false } held && held.Entity == entity, "the press on the hero's grid holds " + entity);
                    grid.ReleaseAt(new(AreaLootArtLayout.GridX + (location % AreaLootArtLayout.Columns + .5f) * AreaLootArtLayout.CellPixels,
                        AreaLootArtLayout.GridY + (location / AreaLootArtLayout.Columns - grid.LootScroll + .5f) * AreaLootArtLayout.CellPixels));
                    Require(grid.Remembered == entity, "an attempt is no placement, so the item under the pointer stays remembered (R6396-3)");
                    await Attempted();
                    dragged += step;
                }
                else { _inventoryPanel.EmitPlantForSelfTest(entity); await Attempted(); }
            }
            await Plant(item, "+plant");
            Require(_lastPickPocket is { Result: { Moved: 1, FateUsed: true, Alignment: null } }, "a fated plant: " + _inventoryStatus);
            Require(!HeroHolds(item) && VictimHolds(item), "the item moved back to the victim: " + _inventoryStatus);
            if (art && VictimPoint(item) is not null)
                await StealWithoutRoomStepAsync(session, victim, item, plant: false, async () => { Fated(); _lastPickPocket = null; await Steal(item); }, Require);
            // The hero's coins go the same way, at most 100 of them and with no quantity window (ARC-SKILLS-5776, PP10, R5776-1).
            if (InventoryOpen && session.QueryGold() is > 0 and var coins)
            {
                var victimCoins = session.QueryNpcGold(victim) ?? 0;
                var planted = Math.Min(coins, 100);
                Fated();
                _lastPickPocket = null;
                await Plant(SessionHeroGrid.GoldEntity, "+coins");
                Require(_lastPickPocket is { Result: { FateUsed: true, Alignment: null } coin } && coin.Moved == planted, "a fated plant of coins: " + _inventoryStatus);
                Require(session.QueryGold() == coins - planted && session.QueryNpcGold(victim) == victimCoins + planted, "the coins moved to the victim: " + _inventoryStatus);
                GD.Print($"ARC-SKILLS-5776 native-smoke plant-coins PASS moved={planted} hero={coins}->{session.QueryGold()} victim={victimCoins}->{session.QueryNpcGold(victim)} status=\"{_inventoryStatus}\"");
            }
            // ARC-UI-1925 (IW35, IW45): the hero's doll slots: a worn item planted and stolen back by drag, a steal onto an occupied slot refused.
            if (art && InventoryOpen && grid.HeroTogglesShown) GD.Print($"ARC-UI-1925 pickpocket {await HeroDollStealMovesStepAsync(grid, panel, session, Fated, Attempted, HeroHolds, VictimHolds)}");

            if (art && InventoryOpen) GD.Print($"ARC-UI-6523 native-smoke plant-on-doll {await PlantOnDollStepAsync(grid, panel, session, victim, Fated, Attempted, VictimHolds)}");

            RefusedChargeTellsNothing(session, victim, item, Require);
            Reopen();

            int attempts = 0, successes = 0;
            SessionPickPocketResult? failed = null;
            AreaPickPocketCaught? caught = null;
            var clips = new List<string>();
            // frames: counts theft attempts
            while (attempts < 10 && InventoryOpen)
            {
                var steal = session.QueryMapInventory(mapId)!.Holders.Single(h => h.Entity == victim).Items.FirstOrDefault(Plain)?.Entity;
                if (steal is null) break;
                _lastPickPocket = null;
                // ARC-UI-065: the first plain theft is a right release on the victim's item in the original look (IW36).
                if (art && attempts == 0 && VictimPoint(steal) is { } point)
                {
                    await QuietItemSoundsAsync(); released = steal;
                    grid.RightReleaseAt(point);
                    await Made();
                    dragged += "+right";
                }
                else { TakeFromBody(steal); await Made(); }
                Require(_lastPickPocket is not null, "the attempt ran: " + _inventoryStatus);
                attempts++;
                var (result, consequences, _, _) = _lastPickPocket!.Value;
                Require(result.Disposition == GameSessionDisposition.Changed, $"an attempt runs: {result.Failure}");
                if (result.Moved > 0) { successes++; Require(HeroHolds(steal), "a successful theft moved the item"); Reopen(); continue; }
                failed = result; caught = consequences;
                Require(VictimHolds(steal), "a failure moves nothing");
                Require(result.Noticed == (consequences is not null), "a noticed failure ran its consequences");
                clips.Add(await FailedTheftClipAsync(session, Require));
                if (result.Noticed) break;
                Reopen();
            }
            if (InventoryOpen) EndInventory();
            Require(_pickPocketVictim is null, "closing the window ends steal mode");

            string refusal;
            {
                var told = WatchSkillLine();
                var flagged = refused?.Entity ?? victim;
                // A window without one gets the flag written on the victim, as a summoning writes it.
                if (refused is null) Require(session.WriteObjectFlag(session.Version, flagged, SessionObjectFlagField.Critter2, unchecked((int)PickPocketRules.NoPickpocketFlag2), on: true).Disposition == GameSessionDisposition.Changed, "the flag is written");
                StartPickPocket(flagged);
                if (refused is null) session.WriteObjectFlag(session.Version, flagged, SessionObjectFlagField.Critter2, unchecked((int)PickPocketRules.NoPickpocketFlag2), on: false, dataHas: false);
                RequireSkillLine(told, PickPocketRules.NotAllowedLine, "refused pocket", Require, window: false);
                Require(_lastPickPocketStart?.Open == PickPocketOpen.NotAllowed && !InventoryOpen, "a critter the flags refuse floats the refusal: " + _inventoryStatus);
                refusal = _inventoryStatus;
            }
            var training = session.QueryHeroSkills()![Skill.PickPocket].Training;
            GD.Print("ARC-SKILLS-010 native-smoke pickpocket PASS " + System.Text.Json.JsonSerializer.Serialize(new
            {
                Map = _readyMapName, Candidates = candidates.Length, Victim = victim[^6..], Training = training.ToString(),
                Look = art ? "original" : "diagnostic", Dragged = dragged, SightWalk = far ? "walked" : "none",
                Alignment = $"{alignment}->{stolenAlignment?.ToString() ?? "same"}", Attempts = attempts, Successes = successes,
                Clips = string.Join("; ", clips),
                Failure = failed is null ? "none" : $"critical={failed.Check!.Critical} die={failed.PerceptionRoll?.ToString() ?? "-"} noticed={failed.Noticed}",
                Caught = caught?.Detail ?? "-", HitBy = session.QueryDanger(victim).HitBy?.IsHero, Refusal = refusal,
                Lines = _gameBarContent?.Texts.GameSkillLineCount ?? 0,
                Parity = "NOT_VERIFIED (rules read in the original executable; no original-runtime run)",
            }));
            // A victim that caught the hero is hostile now: the saved step takes another candidate (the one victim or none: NONE).
            await SavedPickPocketAsync(map, caught is null ? victim : candidates.Select(c => c.Entity).FirstOrDefault(e => e != victim), Plain, Require);
        }
        catch (Exception exception) when (exception is not InvalidOperationException { Message: "AREA_PICK_POCKET_SMOKE_FAILED" })
        {
            GD.Print("ARC-SKILLS-010 pickpocket smoke FAIL: " + exception);
            throw;
        }
        finally
        {
            if (InventoryOpen) EndInventory();
            CancelPickPocket("the smoke ends");
            _aiForSmoke = false; RetireAiHost(); _aiHostStamp = null; _gameBarForSelfTest = bars;
            _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused; RestoreWorldTestTime(testTime);
            PublishWorldSelection();
        }
    }

    // The item, sized by the art hook above any grid, is right-released: no skill run, no attempt, no sound, nothing moved; the hero reads the line about its own item in both rule modes and about the victim's
    // under Steamwoven only (R6503-1). A drag of the same item, where the caller gives one, still makes its attempt, which moves nothing.
    private async Task StealWithoutRoomStepAsync(GameSessionOwner session, string victim, string item, bool plant, Func<Task>? drag, Action<bool, string> require)
    {
        var what = plant ? "a plant the victim has no room for" : "a theft the hero has no room for";
        var (panel, grid) = (_inventoryPanel!, _inventoryPanel!._area);
        session.AttachItemArtSizes((entity, kind) => entity == item ? (320u, 200u * 32u) : InventoryItemArtSize(session, entity, kind));
        try
        {
            // frames: the skill run of the attempt before ends on the area clock
            for (var frame = 0; frame < 60 && HeroRunsHost() is { SkillRun: not null }; frame++) AreaSmokeFrame();
            require(HeroRunsHost() is { SkillRun: null }, "the attempt before has ended");
            var shown = panel.ViewForSelfTest!;
            var at = plant ? AreaInventoryGridArea.CellCentre(shown.Grid.First(entry => entry.Entity == item).Slot)
                : CentreOf(AreaLootArtLayout.ItemRect(shown.LootGrid.First(entry => entry.Entity == item), grid.LootScroll)!.Value);
            var (revision, posted) = (session.Version, _itemRefusalMessagesPosted);
            _lastPickPocket = null;
            _itemSounds.Clear();
            grid.RightReleaseAt(at);
            // frames: the release is a deferred call and the message is posted by the frame after it
            for (var frame = 0; frame < 4; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await SaveLootViewAsync(plant ? "ARC_AREA_PLANT_ROOM_CAPTURE" : "ARC_AREA_STEAL_ROOM_CAPTURE", require);
            require(_lastPickPocket is null && !_pickPocketTrying && HeroRunsHost() is { SkillRun: null }, $"{what} starts no attempt: {_inventoryStatus}");
            require(session.Version == revision, $"{what} changes nothing: revision {revision.Revision} -> {session.Version.Revision}");
            require(InventoryOpen && _pickPocketVictim == victim && _inventoryStatus!.Contains("no free room", StringComparison.Ordinal), $"{what}: the window stays and says why: {_inventoryStatus}");
            RequireHeardItemSounds(what);
            var lines = plant || !session.Rules.Items.RefusedRightReleaseStealIsSilent ? 1 : 0;
            require(_itemRefusalMessagesPosted == posted + lines, $"{what} posts {lines} line(s) ({_itemRefusalMessagesPosted - posted})");
            if (drag is not null)
            {
                await drag();
                require(_lastPickPocket is { Result: { Disposition: GameSessionDisposition.Changed, Moved: 0, FateUsed: true } }, $"a drag of the same item makes its attempt: {_inventoryStatus}");
            }
            GD.Print($"ARC-UI-6503 native-smoke steal-room {(plant ? "plant" : "steal")} PASS item={item} lines={lines} drag={(drag is null ? "-" : "attempted")}");
        }
        finally { session.AttachItemArtSizes((entity, kind) => InventoryItemArtSize(session, entity, kind)); }
    }

    // A hero who cannot act starts no attempt: the steal window stays open (0x4C7010 and 0x4C6FD0 queue nothing, GT144).
    private void RefusedStartKeepsWindow(GameSessionOwner session, string victim, string item, Action<bool, string> require)
    {
        var fatigue = session.QueryHeroLife()!.Status.Fatigue + 1;
        require(session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new LifeDamage { Fatigue = fatigue }).Disposition == GameSessionDisposition.Changed && !HeroActing(session), "the hero is out cold");
        TakeFromBody(item);
        require(InventoryOpen && _pickPocketVictim == victim && !_pickPocketTrying && _lastPickPocket is null && HeroRunsHost() is { SkillRun: null }, "an attempt that cannot start leaves the window open: " + _inventoryStatus);
        require(session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Fatigue = fatigue }).Disposition == GameSessionDisposition.Changed && HeroActing(session), "the hero can act again");
        GD.Print($"ARC-UI-6645 native-smoke refused-start PASS status=\"{_inventoryStatus}\"");
    }

    // A failed theft plays the skill clip on the hero's body once the attempt is made, in the order of its frames, and leaves it standing; a round that started with it ends the run and shows none.
    private async Task<string> FailedTheftClipAsync(GameSessionOwner session, Action<bool, string> require)
    {
        var capture = System.Environment.GetEnvironmentVariable("ARC_SKILL_CLIP_CAPTURE");
        async Task Shot(string name)
        {
            if (capture is not { Length: > 0 }) return;
            _camera!.ResetWorld(new(WorldAnchor.X, WorldAnchor.Y - 60), WorldViewport, 2); // below the diagnostic palette
            for (var i = 0; i < 2; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            require(image is not null && image.SavePng($"{capture}-{name}.png") == Error.Ok, "the view was not saved: " + name);
        }
        if (session.QueryCombatRound() is not null)
        {
            AreaSmokeFrame();
            require(_worldActor.AttackPose is not { Action: ActorDiagnosticAction.Skill }, "a round's start leaves no skill clip");
            return "cut by a round";
        }
        require(_worldActor.AttackPose is null, "the hero stands while the attempt is made");
        await Shot("stand");
        var shown = new List<int>();
        var (start, frame) = (_areaSmokeTime * 10L, 0);
        // frames: each iteration is a tenth of a second of the goal's clock and of the body's (the common smoke frame gives the body a whole second)
        for (; frame < 60 && HeroRunsHost() is { SkillRun: not null }; frame++)
        {
            SmokeTickHeroRuns(100);
            WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .1, true, SimulationTime.At(start + frame + 1, 10));
            if (_worldActor.AttackPose is not { Action: ActorDiagnosticAction.Skill } pose || shown.Contains(pose.Frame)) continue;
            shown.Add(pose.Frame);
            require(_worldActor.State.Action == ActorDiagnosticAction.Skill && _worldActor.CurrentFrame == pose.Frame, "the body is drawn with the clip");
            await Shot("frame" + pose.Frame);
        }
        _areaSmokeTime += frame / 10 + 1;
        AreaSmokeFrame();
        require(shown.Count > 5 && shown[0] == 1 && shown.SequenceEqual(shown.Order()), "a failed theft plays the skill clip: " + string.Join(",", shown));
        require(HeroRunsHost() is { SkillRun: null } && _worldActor.AttackPose is null, "the hero stands after the clip");
        return "frames " + string.Join(",", shown);
    }

    // ARC-WORLD-5730 native observation (inside the follower-home stage, before the stun): the companion carried to this map, which the shown map does not list, is pressed with the armed pick pocket; the steal window opens on it with
    // its own list, names and portrait, and a fated theft walks the hero to it and moves an item, whose origin stays its home map. ARC_VISITOR_STEAL_CAPTURE (a path prefix) saves the views before and after the press; they stay local.
    private async Task CheckVisitorPickPocketSmokeAsync(AreaCompanion companion, GameSessionOwner session, Action<bool, string> require)
    {
        if (!InventoryActive || _inventoryHost is not { } inventory || _canvas is null || _worldActor.Session is not AreaGridSession)
        { GD.Print("ARC-WORLD-5730 native-smoke visitor-steal NONE (no inventory)"); return; }
        var (entity, key) = (companion.Entity, companion.Key);
        var (aiBefore, focused, simulated, barBefore) = (_aiForSmoke, _worldFocused, _worldFocusSimulationForSelfTest, _gameBarForSelfTest);
        var capture = System.Environment.GetEnvironmentVariable("ARC_VISITOR_STEAL_CAPTURE");
        async Task Shot(string name)
        {
            if (capture is not { Length: > 0 }) return;
            for (var i = 0; i < 2; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            require(image is not null && image.SavePng($"{capture}-{name}.png") == Error.Ok, "the view was not saved: " + name);
        }
        try
        {
            _worldFocusSimulationForSelfTest = true; _worldFocused = true; _aiForSmoke = true;
            for (long until = 0; AreaAiHostNow() is null && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            require(AreaAiHostNow() is not null, "the AI host is built");
            var listed = session.QueryNpcHolder(entity);
            require(listed is { } at && at.Map.RuntimeMap != CurrentAreaMap && inventory.Map(CurrentAreaMap) is { } shown && !shown.TryGetRow(entity, out _), "the visitor lists on its home map, and the shown map has no row for it");
            SyncAreaCombatBodies();
            _canvas.SetAreaMovingBodies(AreaMovingCommands());
            var body = AreaMovingCommands()?.FirstOrDefault(c => c.Identity == key);
            require(body is not null, "the visitor is drawn");
            var point = await HoverPointAsync(this, body!);
            require(point is not null, "the visitor is picked where it is drawn");
            await Shot("before");
            ArmPickPocket();
            require(PickPocketArmed, "the skill is armed: " + _inventoryStatus);
            _UnhandledInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = point!.Value, GlobalPosition = point.Value });
            require(InventoryOpen && _inventoryPanel!.Holder == entity, $"the press on the visitor opens its steal window: {_inventoryStatus} {_lastPickPocketStart?.Open} {_lastPickPocketStart?.Detail}");
            var items = listed!.Value.Holder.Items;
            var view = _inventoryPanel!.ViewForSelfTest!;
            require(view.Steal && view.Loot.Count == items.Count && view.HolderPortrait is not null, $"the window shows the visitor's own list and portrait: {view.Loot.Count} of {items.Count}, portrait {view.HolderPortrait?.ToString() ?? "none"}");
            require(view.HolderTitle != "[unknown object]" && view.Loot.All(line => !line.Text.Contains("[unknown object]", StringComparison.Ordinal)), "the visitor and its items have their names");
            await Shot("after");
            var item = items.First(i => i.Facts.Kind.Type is not (SessionItemType.Gold or SessionItemType.Ammo or SessionItemType.Key or SessionItemType.KeyRing) && i.Facts.ScriptPoints.Count == 0 && !i.Facts.NoDrop).Entity;
            require(session.GrantHeroFatePoint(session.Version).Disposition == GameSessionDisposition.Changed && session.ArmHeroFate(session.Version, FateKind.PickPocket).Disposition == GameSessionDisposition.Changed, "the pick-pocket fate armed");
            _lastPickPocket = null;
            TakeFromBody(item);
            require(!InventoryOpen, "the started theft closed the window: " + _inventoryStatus);
            // frames: each iteration steps the synthetic world clock
            for (var frame = 0; frame < 600 && _lastPickPocket is null; frame++) { AreaSmokeFrame(); ProcessPickPocketPending(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
            require(_lastPickPocket is { Result: { Disposition: GameSessionDisposition.Changed, Moved: 1, Noticed: false } }, "the fated theft from the visitor: " + _inventoryStatus);
            require(session.QueryPcInventory().Any(i => i.Entity == item && i.Origin == listed.Value.Map) && session.QueryNpcHolder(entity)!.Value.Holder.Items.All(i => i.Entity != item), "the item left the visitor and keeps its home map as its origin");
            OpenInventory(null);
            require(InventoryOpen && _inventoryPanel.ViewForSelfTest!.Pc.Single(line => line.Entity == item).Text.Contains("[unknown object]", StringComparison.Ordinal) == false, "the hero's window names the stolen item");
            // ARC-WORLD-5810: the stolen item has its own row, icon and, laid down here, its own ground art and name.
            require(ItemMapRow(item) is { } stolen && stolen.Key.RuntimeMap == listed.Value.Map.RuntimeMap && Number(stolen, CurrentArtSlot) is not null, "the stolen item reads its home row");
            require(inventory.GridMoveItem(session, item, _areaKitGridMove) is { } facts && session.DropHeroItem(session.Version, item, facts, inventory.ItemScripts(session), ItemTriggersNow()).Disposition == GameSessionDisposition.Changed, "the stolen item is laid down");
            EndInventory();
            SyncAreaGroundBodies();
            await Shot("ground");
            var lying = PlacedKey(CurrentAreaMap, item);
            require(_groundBodies.TryGetValue(lying, out var lyingBody) && lyingBody.Frame == ExtraArt()!.Load(Number(ItemMapRow(item)!, CurrentArtSlot)!.Value).Frame!.Key, "the item on the ground is drawn from its own art");
            require(_hoverIndex is not { } names || names.Name(lying) == inventory.Name(session, item, _hoverNames?.Catalog), "the item on the ground has its name");
            require(await HoverPointAsync(this, lyingBody!) is not null, "the item on the ground is picked where it is drawn");
            require(session.PickUpItem(session.Version, item, inventory.InsertCheck, inventory.ItemScripts(session), ItemTriggersNow()).Disposition == GameSessionDisposition.Changed, "the item is taken again");
            // The hotkey icons are read when the bars show.
            _gameBarForSelfTest = true;
            // frames: the bar's content loads on its first frame
            for (var frame = 0; frame < 120 && HotkeyItemIcon(item).Icon is null; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            require(HotkeyItemIcon(item).Icon is { Length: > 0 }, "the stolen item has a hotkey icon: " + HotkeyItemIcon(item).Detail);
            GD.Print($"ARC-WORLD-5810 native-smoke visitor-item PASS item={item} icon={HotkeyItemIcon(item).Detail}");
            require(session.GiveItemToNpc(session.Version, entity, item, inventory.InsertCheck, ItemTriggersNow(), inventory.ItemScripts(session)).Disposition == GameSessionDisposition.Changed, "the item goes back");
            GD.Print($"ARC-WORLD-5730 native-smoke visitor-steal PASS visitor={entity} map={CurrentAreaMap} home={listed.Value.Map.RuntimeMap} items={items.Count}");
        }
        finally
        {
            if (InventoryOpen) EndInventory();
            _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
            (_worldFocusSimulationForSelfTest, _worldFocused, _aiForSmoke, _gameBarForSelfTest) = (simulated, focused, aiBefore, barBefore);
            if (!aiBefore) { RetireAiHost(); _aiHostStamp = null; }
        }
    }

    // ARC-DEV-321 (MIG14 S9e): the pick pocket saved on its walk. The steal window opens three cells from the victim, a fated theft is pressed (the skill goal 33 walks within reach 1), which closes the window (GT144), and the F7 save comes while it walks; the live attempt moves the item without a window; F8 loads the save, which shows none (the interface is not saved): the restored run walks on and makes its attempt without the window, as
    // the original's goal 86 does (GT204), with the same outcome (the fate point and the random stream are the saved ones). Last in the stage, since the load replaces the session.
    private async Task SavedPickPocketAsync(AreaMapRuntime map, string? victim, Func<SessionInventoryItem, bool> plain, Action<bool, string> require)
    {
        var session = _areaSession!;
        if (victim is null) { GD.Print("ARC-DEV-321 native-smoke saved-pickpocket NONE (the one candidate caught the hero)"); return; }
        var mapId = new SessionMapId(map.RuntimeMap);
        if (session.QueryMapInventory(mapId)?.Holders.SingleOrDefault(h => h.Entity == victim) is not { } holder || holder.Dead || holder.Items.FirstOrDefault(plain)?.Entity is not { } item)
        { GD.Print("ARC-DEV-321 native-smoke saved-pickpocket NONE (the victim holds no plain item or was caught)"); return; }
        var row = _inventoryHost!.Map(CurrentAreaMap)!.Row(victim);
        var (vx, vy) = LiveWorldCell(row);
        var npcCell = map.Chart.ToChart(new(vx, vy));
        CellCoord? far = null;
        foreach (var (dx, dy) in new[] { (3, 0), (-3, 0), (0, 3), (0, -3), (3, 3), (-3, -3), (3, -3), (-3, 3) })
        {
            var near = new CellCoord(npcCell.X + dx, npcCell.Y + dy);
            if (!map.Chart.Contains(near)) continue;
            try { far = AreaSmokeStandable(map, near, 1); } catch (InvalidOperationException) { continue; }
            if (Math.Max(Math.Abs(far.Value.X - npcCell.X), Math.Abs(far.Value.Y - npcCell.Y)) >= 2) break;
            far = null;
        }
        if (far is not { } stand) { GD.Print("ARC-DEV-321 native-smoke saved-pickpocket NONE (no cell two to four away from the victim)"); return; }
        var saves = ViewerAutomatedStorage.TempFolder("arc-dev-321-");
        _saveLibraryForSelfTest = new(saves);
        try
        {
            AreaSmokePlace(map, stand);
            for (var i = 0; i < 3; i++) AreaSmokeFrame();
            StartPickPocket(victim);
            if (!InventoryOpen || _inventoryPanel!.Holder != victim || session.QueryCombatRound() is not null)
            { GD.Print($"ARC-DEV-321 native-smoke saved-pickpocket NONE (no steal window on the other candidate or a round runs: {_inventoryStatus})"); return; }
            // ARC-DEV-323 (SL12): F7 over the open steal window goes through the production key route: the original's double pop closes the window (0x573440) and saves.
            require(InterfaceModes.QuickSaveClosesWindow(_interfaceWindows.Stack.Current), "the steal window is the top mode before F7: " + StackText());
            QuickKey(Key.F7);
            require(_quickSaveStatus?.StartsWith("F7 quick saved", StringComparison.Ordinal) == true && !InventoryOpen && _pickPocketVictim is null && StackText() == "Game", $"F7 closed the steal window and saved: {_quickSaveStatus} (stack {StackText()})");
            _quickSaveStatus = null;
            StartPickPocket(victim);
            require(InventoryOpen && _pickPocketVictim == victim, "the steal window opens again: " + _inventoryStatus);
            require(session.GrantHeroFatePoint(session.Version).Disposition == GameSessionDisposition.Changed
                && session.ArmHeroFate(session.Version, FateKind.PickPocket).Disposition == GameSessionDisposition.Changed, "a fate point armed for the theft");
            _lastPickPocket = null;
            TakeFromBody(item);
            bool Stealing(GameSessionOwner owner) => owner.QueryGoals().RunsOf(AreaHeroRunsHost.Hero).Any(r => r.Bottom.Goal is Arcanum.Simulation.Goals.GoalType.UseSkill or Arcanum.Simulation.Goals.GoalType.AttemptPickpocket);
            require(Stealing(session), "the theft is the skill goal on the table: " + _inventoryStatus);
            AreaSmokeFrame();
            require(Stealing(session) && _lastPickPocket is null, "the theft still walks");
            require(!InventoryOpen && _pickPocketVictim is null && !AnyWindowOpen && StackText() == "Game", "the started theft closed the steal window (stack " + StackText() + ")");
            QuickKey(Key.F7);
            require(_quickSaveStatus?.StartsWith("F7 quick saved", StringComparison.Ordinal) == true, "F7 saved the hero walking to steal: " + _quickSaveStatus);
            require(Stealing(session) && _lastPickPocket is null, "the save ended no goal: the theft still walks");
            require(session.Capture().Goals.Runs.Any(r => r.Owner == AreaHeroRunsHost.Hero && r.Bottom.Goal == Arcanum.Simulation.Goals.GoalType.UseSkill && r.Bottom.Item == item), "the save holds the theft with its item");
            // frames: each iteration steps the synthetic world clock
            for (var frame = 0; frame < 600 && _lastPickPocket is null; frame++) { AreaSmokeFrame(); ProcessPickPocketPending(); if (frame % 50 == 49) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
            require(_lastPickPocket is { } liveAttempt && liveAttempt.Result.Disposition == GameSessionDisposition.Changed, "the live attempt ran without the closed window: " + _inventoryStatus);
            require(!InventoryOpen, "the attempt opened no window");
            var live = _lastPickPocket!.Value.Result;
            if (InventoryOpen) EndInventory();
            var running = session;
            QuickKey(Key.F8);
            require(_mapHandoff is not null || _quickSaveStatus?.StartsWith("F8 quick loaded", StringComparison.Ordinal) == true, "F8 loaded the hero walking to steal: " + _quickSaveStatus);
            if (_mapHandoff is not null) await (_lastLoad ?? Task.CompletedTask);
            session = _areaSession!;
            require(!ReferenceEquals(running, session) && Stealing(session) && !InventoryOpen, "the loaded session holds the theft and shows no window: " + _quickSaveStatus);
            _lastPickPocket = null;
            // frames: each iteration steps the synthetic world clock
            for (var frame = 0; frame < 600 && _lastPickPocket is null; frame++) { AreaSmokeFrame(); ProcessPickPocketPending(); if (frame % 50 == 49) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
            require(_lastPickPocket is not null, "the restored theft made its attempt without the window: " + _inventoryStatus);
            var loaded = _lastPickPocket!.Value.Result;
            require((loaded.Disposition, loaded.Moved, loaded.FateUsed, loaded.Noticed) == (live.Disposition, live.Moved, live.FateUsed, live.Noticed),
                $"the restored attempt ends as the live one: moved {loaded.Moved}/{live.Moved}, fate {loaded.FateUsed}/{live.FateUsed}, noticed {loaded.Noticed}/{live.Noticed}");
            // The run asks for the attempt's answer in its next step and pops: a won theft plays no clip.
            for (var frame = 0; frame < 5 && Stealing(session); frame++) AreaSmokeFrame();
            require(!Stealing(session) && _worldActor.AttackPose is null, "the restored theft ended and left no clip");
            var holds = (session.QueryPcInventory().Any(i => i.Entity == item) || session.QueryMadeItems().Any(i => i.Entity == item) || session.QueryHeroKit().Any(i => i.Entity == item)) && session.QueryMapInventory(new SessionMapId(map.RuntimeMap))?.Holders.Single(h => h.Entity == victim).Items.Any(i => i.Entity == item) == false;
            require(holds == (loaded.Moved > 0), "the loaded session's hero holds the item exactly when it moved");
            var after = _lastPickPocket;
            for (var frame = 0; frame < 30; frame++) { AreaSmokeFrame(); ProcessPickPocketPending(); }
            require(_lastPickPocket.Equals(after), "no second attempt follows the restored one");
            GD.Print($"ARC-DEV-321 native-smoke saved-pickpocket PASS item={item} moved={live.Moved} fate={live.FateUsed} noticed={live.Noticed}");
        }
        finally
        {
            _saveLibraryForSelfTest = null; _quickKeys.Reset();
            try { System.IO.Directory.Delete(saves, recursive: true); } catch (Exception exception) when (exception is System.IO.IOException or UnauthorizedAccessException) { }
        }
    }
}
