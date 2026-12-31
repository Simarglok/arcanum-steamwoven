using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Locks;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    internal const string ItemAimCode = "ARC-DEV-365";

    // ARC-DEV-365 (technology audit slice T-g) native observation (stage "item-aim", only when named, with --hero, on a map with a living NPC): the item cursor on the player's screen.
    // ARC-DEV-4455 (viewer rules S1b): the game state of the stage (the use goals 39 and 41 on a tile and an NPC, the script trap and its refusals, the timed bomb, the healing kit and the lockpicks on a container)
    // runs headless in QuestScenarioItemAimRealDataTests over the same AreaItemAimHost; what stays here needs the window:
    //  1. The use icon with no Shift opens the item cursor (interface mode 16, mask object or tile, IA3, IA6) and the window closes; a right press cancels it (IA5).
    //  2. A pixel press on a tile (the viewer's own pick): the cursor closes and goal 41 (or 39 when an object stands there) starts.
    //  8b. (ARC-DEV-4556, #4545) The viewer's own PickContainer composition on a locked container (the light read at its cell, the session's pick, the status line, the guards' witnesses).
    //  8. (ARC-UI-1127) The cast host's Identify answer for an NPC opens the NPC's read-only sheet; the steps after it (the container's contents window in mode 4, the item windows) are drawing.
    private async Task RunAreaItemAimSmokeAsync()
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print($"{ItemAimCode} item-aim smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_ITEM_AIM_SMOKE_FAILED");
        }
        if (_areaSession is not { } session || session.QueryHero() is null || _inventoryHost is null || _readyArea is not { } area
            || _worldActor.Session is not AreaGridSession grid)
        { GD.Print($"{ItemAimCode} native-smoke item-aim NONE map={_readyMapName} (needs --hero and an area session with its inventory)"); return; }
        var data = await TechSmokeDataAsync();
        for (long until = 0; SpellRecordsNow() is null && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var caster = SpellCasterNow();
        Require(SpellRecordsNow() is not null && caster is not null && ItemTileUseNow() is not null, "the spell data and the cast host of the map");
        var map = new AreaMapRuntime(area.Snapshot, grid.Snapshot, grid.Chart);
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime;
        _worldFocusSimulationForSelfTest = true;
        var scaled = false;
        try
        {
            _worldFocused = true; SelectSimulatedPadForSelfTest();
            if (InventoryOpen) EndInventory();
            AreaSmokePlace(map, grid.State.CommittedCell);
            scaled = true; _areaSmokeTime *= 20; _worldTestTime = SimulationTime.At(_areaSmokeTime, 20);
            PublishWorldSelection();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            void Frame()
            {
                _areaSmokeTime++;
                SpellSmokeTick(); SmokeTickHeroRuns();
                WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .05, true, SimulationTime.At(_areaSmokeTime, 20));
            }
            Vector2 Screen(CellCoord world)
            {
                var chart = map.Chart.ToChart(new(world.X, world.Y));
                var centre = AreaCellPicking.Center(chart);
                return _canvas!.GetGlobalTransformWithCanvas() * new Vector2((float)centre.X, (float)centre.Y);
            }
            CellCoord? HeroCell() => caster!.Facts(SessionSpellCaster.Hero)?.Location is { } at && at != SpellLocation.None ? new(checked((int)at.X), checked((int)at.Y)) : null;

            var trap = TechSmokeGive(data, 15100);
            Require(_inventoryHost.UseFacts(session, trap, _areaKitUse) is { NeedsTarget: true, TrapDevice: true, NoRangedUse: true }, "prototype 15100 reads as a trap device that needs a target and has no ranged use");

            // 1. The cursor opens from the use icon and a right press cancels it.
            void OpenCursor()
            {
                OpenInventory();
                Require(InventoryOpen, "the inventory window opens for the use");
                UseHeroItem(trap, AreaItemUseSource.UseIcon, shift: false);
                Require(!InventoryOpen && _itemAiming is { } aim && aim.Item == trap, $"the use icon opened the item cursor and closed the window: {_itemAimLast} {_inventoryStatus}");
                Require(ItemAimingForSelfTest is { } open && open.Mask == (SpellUiRules.ObjectBit | SpellUiRules.TileBit), "the mask is object or tile (IA3)");
                Require(TargetModeOpen(InterfaceMode.ItemTarget) && TargetsMatchStack && WindowPanelsMatchStack && ItemTargetOpen, $"mode 16 is on the stack: {StackText()}");
            }
            OpenCursor();
            for (var frame = 0; frame < 20 && !WorldClickInputOpen; frame++) AreaSmokeFrame();
            session.SetCombatMode(session.Version, SessionCombatant.Hero, true, new());
            InventoryKey(Key.J);
            Require(ItemTargetOpen, "a key that opens nothing leaves the item cursor open");
            SmokeRightClick(Screen(HeroCell()!.Value));
            Require(HeroInCombatMode, "the right click that closes the cursor leaves combat mode on");
            session.SetCombatMode(session.Version, SessionCombatant.Hero, false, new());
            Require(!ItemTargetOpen && !TargetModeOpen(InterfaceMode.ItemTarget) && TargetsMatchStack && _itemAiming is null, $"the cancel closed mode 16: {StackText()}");
            Require(TechSmokeHeld(session).Contains(trap), "the cancelled use keeps the device");

            // 2. A pixel press on a tile (the viewer's own pick, ARC-DEV-4455: the walk and the use run in QuestScenarioItemAimRealDataTests): the cursor closes and goal 41 (or 39 when an object stands there) is started.
            var hero = HeroCell();
            Require(hero is not null, "the hero's cell");
            CellCoord? tile = null;
            for (var d = 3; d <= 8 && tile is null; d++)
            for (var dx = -d; dx <= d && tile is null; dx++)
            for (var dy = -d; dy <= d && tile is null; dy++)
            {
                if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != d) continue;
                var candidate = new CellCoord(hero!.Value.X + dx, hero.Value.Y + dy);
                var chart = map.Chart.ToChart(new(candidate.X, candidate.Y));
                if (map.Chart.Contains(chart) && ItemTileApproach(candidate, 1) is { } approach && approach != hero) tile = candidate;
            }
            Require(tile is not null, "a standable tile three to eight cells from the hero");
            OpenCursor();
            ItemAimHost.ForgetLast();
            ItemAimClick(Screen(tile!.Value), ctrl: false, shift: false);
            Require(!ItemTargetOpen && TargetsMatchStack, "the press closed the cursor (IA5)");
            var pressNotice = _itemAimLast;
            Require(pressNotice is not null && (pressNotice.Contains("goal 41", StringComparison.Ordinal) || pressNotice.Contains("goal 39", StringComparison.Ordinal)), $"the press started an item use goal: {pressNotice}");
            var tileGoal = pressNotice!.Contains("goal 41", StringComparison.Ordinal);
            Require(HeroRunsHost()?.ItemUseRun is { } run && run.Bottom.Goal == (tileGoal ? Arcanum.Simulation.Goals.GoalType.UseItemOnTile : Arcanum.Simulation.Goals.GoalType.UseItem), "the hero holds the item-use run");
            HeroRunsHost()!.LoseAll("SMOKE_ITEM_AIM_PRESS");
            GD.Print($"{ItemAimCode} item-aim press goal={(tileGoal ? 41 : 39)} notice={_itemAimLast}");

            // The NPC of the sheet and the held-item window below (the walk to it and its refusal are headless: QuestScenarioItemAimRealDataTests).
            static CellCoord World(AreaObjectRecord row) => new(checked((int)row.WorldX!.Value), checked((int)row.WorldY!.Value));
            var here = HeroCell()!.Value;
            var npc = area.Snapshot.Objects.Where(row => row.Type == 16 && row.Scope == AreaScope.Core && row.WorldX is not null && row.WorldY is not null && !IsAreaCompanion(row.Key))
                .Select(row => (Row: row, Id: SpellPickId(row.Key)))
                .Where(o => o.Id is not null && caster!.Facts(o.Id)?.Location is { } there && there != SpellLocation.None)
                .OrderBy(o => Math.Max(Math.Abs(World(o.Row).X - here.X), Math.Abs(World(o.Row).Y - here.Y))).FirstOrDefault();
            Require(npc.Id is not null, "an NPC with a cell to walk to");
            // The patient: the nearest living NPC the heal can change (a dead or invulnerable one keeps its hit points).
            var patientNpc = area.Snapshot.Objects.Where(row => row.Type == 16 && row.Scope == AreaScope.Core && row.WorldX is not null && row.WorldY is not null && !IsAreaCompanion(row.Key))
                .Select(row => (Row: row, Id: SpellPickId(row.Key)))
                .Where(o => o.Id is not null && caster!.Facts(o.Id) is { } facts && facts.Location != SpellLocation.None && (facts.ObjectFlags & SpellTargetObject.Invulnerable) == 0
                    && caster.LifeTarget(o.Id) is { } lt && session.QueryLife(lt).View is { Status: { IsDead: false, MaxHitPoints: > 10 } })
                .OrderBy(o => Math.Max(Math.Abs(World(o.Row).X - here.X), Math.Abs(World(o.Row).Y - here.Y))).FirstOrDefault();
            Require(patientNpc.Id is not null, "a living NPC that the heal can change");
            // 8. ARC-UI-1127 (E8-g, ledger XR2): the cast host's Identify answer for an NPC (the event Read Aura, spell 7, logs for the hero as caster: SessionSpellCasterIdentifyTests) opens the read-only sheet of the NPC, the window
            //    the original opens. The hero's own Read Aura is refused by the spell's intelligence check on this smoke's hero (message 602), so the event is the cast host's entry as it would log it.
            var sheet = "NONE";
            PostSpellLog(null, [new SpellCastEvent(SpellCastEventKind.IdentifyCritter, 0, SpellTargetObject.Npc, patientNpc.Id!)]);
            for (var i = 0; i < 1200 && !(SheetOpen && _sheetNpc is not null); i++) { Frame(); TakeDialogNpcSheet(); }
            Require(SheetOpen && _sheetNpc is not null && LastIdentifySheetForSelfTest is { Opened: true } identified && identified.Entity == patientNpc.Id, $"the Identify answer opened the NPC's sheet: {_sheetNpcStatus}");
            Require(_sheetPanel!.ReadOnly, "the NPC's sheet is read only (no + or - buttons)");
            // ARC-UI-1742 (ledger ALP7): the scheme page of the NPC's sheet lists the schemes read-only and names the NPC's own scheme.
            Require(!_sheetPanel.ArtMode || (_sheetPanel._schemesReady && _sheetPanel._artView!.Schemes.ReadOnly && NpcSchemes() is { } npcSchemes
                && npcSchemes.Scheme == _sheetNpc!.AutoLevelScheme && npcSchemes.Entries.Count > 0), "the NPC's scheme page is read only and names the NPC's own scheme");
            sheet = _sheetNpc!.View.Name;
            GD.Print($"ARC-UI-1127 item-aim identify sheet entity={patientNpc.Id} name={sheet} level={_sheetNpc.View.Level}");
            EndSheet();
            // 8a. The checks on a door or window read the light it is drawn with, not its own tile's (ledger R6385-1): the row's reader (traps) and the lock's target agree with the drawn light.
            if (_areaPortals is { } lightPortals && _readyArea is { } lightArea)
            {
                var rows = lightArea.Snapshot.Objects.Where(row => row.Type == 1).ToDictionary(row => row.Key);
                var read = lightPortals.All.Where(portal => rows.ContainsKey(portal.Key)).ToArray();
                foreach (var portal in read)
                    Require(AreaRowLightLevel(rows[portal.Key]) == AreaPortalLightLevel(portal), $"the row of {portal.Entity} reads the portal's own light");
                var apart = read.Where(portal => AreaPortalLightLevel(portal) != AreaCellLightLevel(portal.Cell.X, portal.Cell.Y)).ToArray();
                Require(apart.Length > 0, "the town has doors whose light is not their tile's");
                var other = apart[0];
                Require(AiPickLockTarget(other.Entity)?.Light == AreaPortalLightLevel(other), $"the pick of {other.Entity} reads the portal's own light");
                GD.Print($"ARC-WORLD-6392 item-aim portal-light portals={read.Length} other-than-their-tile={apart.Length}");
            }

            // 8b. ARC-DEV-4556 (#4545): the viewer's PickContainer composition, run on the nearest locked container with no unlock script (the headless QuestScenarioItemAimRealDataTests pick on the kit's full light): the pick reads
            //     the light at the container's cell, the session decides it, the status line says so, and the guards around the container are asked for their witnesses (silent: mode 0 when the lock opened, mode 1 when it failed).
            //     No walk (the old step walked 20 s): the pick is asked directly, the walk and turn are the hero runs' own.
            var pickResult = "NONE";
            if (_inventoryHost.Map(CurrentAreaMap) is { } pickMap && _readyArea is { } pickArea)
            {
                var pickId = new SessionMapId(CurrentAreaMap);
                var lockedBox = pickArea.Snapshot.Objects.Where(row => row.Scope == AreaScope.Core && row.Type == 2 && pickMap.TryGetEntity(row.Key, out _))
                    .Select(row => _inventoryHost.Target(session, CurrentAreaMap, row.Key)).OfType<AreaInventoryTarget>().Where(t => t.Kind == AreaInventoryTargetKind.Container
                        && Arcanum.Data.Combat.CombatFieldReader.ReadBreakable(t.Row).Fields is { } fields && !Arcanum.Data.Traversal.AreaStepInspector.HasUnlockScript(t.Row) && t.Row.WorldX is not null && t.Row.WorldY is not null
                        && session.AttemptOpen(new(pickId, t.Entity), AreaObjectTargets.ContainerBaseline(t.Row, fields), false) == OpenAttempt.Locked)
                    .FirstOrDefault();
                if (lockedBox is null) GD.Print($"{ItemAimCode} item-aim container-pick step NONE (no locked container without an unlock script on map {_readyMapName})");
                else
                {
                    var picks = TechSmokeGive(data, 15101);
                    Require(_inventoryHost.Lockpick(session, picks, _areaKitLockpicks) is not null, "prototype 15101 reads as lockpicks");
                    _lastContainerPick = null; _lastContainerPickLight = null; _lastGuardWitnessesForSelfTest = null;
                    // The witnesses are the AI host's rule: a native smoke has the host off, so it is lent for the one pick (the next ask with it off retires it).
                    var aiBefore = _aiForSmoke; _aiForSmoke = true;
                    var guardsAsked = AreaAiHostNow() is not null;
                    var toldBefore = WatchSkillLine();
                    try { PickContainer(lockedBox, picks); } finally { _aiForSmoke = aiBefore; }
                    var pick = _lastContainerPick;
                    RequireSkillLine(toldBefore, pick?.Outcome?.Result == Arcanum.Simulation.Skills.PickLockResult.Unlocked ? Arcanum.Simulation.Skills.SkillResultLines.LockSuccess : Arcanum.Simulation.Skills.SkillResultLines.LockFailure, "lock pick", Require);
                    Require(pick is not null && pick.Disposition != GameSessionDisposition.Rejected && pick.Outcome is not null, $"PickContainer ran the session's pick: {pick?.Disposition} {pick?.Failure} {_portalNotice}");
                    var (cx, cy) = LiveWorldCell(lockedBox.Row);
                    Require(LastContainerPickLightForSelfTest == AreaCellLightLevel(checked((int)cx), checked((int)cy)), $"the pick read the light at the container's cell ({LastContainerPickLightForSelfTest})");
                    Require(pick!.Check is not null && (_portalNotice ?? "").StartsWith("container: ", StringComparison.Ordinal), $"the status line gives the answer: {_portalNotice}");
                    var opens = pick.Outcome!.Value.Result == Arcanum.Simulation.Skills.PickLockResult.Unlocked;
                    // The witnesses are asked exactly when the outcome calls them (WitnessesCalled), silent, with the pick's own mode; the AI host of the map answers (a map without one asks nobody).
                    if (guardsAsked && pick.Outcome.Value.WitnessesCalled)
                        Require(LastGuardWitnessesForSelfTest is { Why: "lock pick", Loudness: Arcanum.Simulation.Ai.Loudness.Silent } asked && asked.Entity == lockedBox.Entity && asked.Actor == Arcanum.Simulation.Ai.AiSchedulerRules.Pc
                            && asked.Mode == (pick.Outcome.Value.WitnessFailure ? Arcanum.Simulation.Ai.GuardWitnessMode.Attempt : Arcanum.Simulation.Ai.GuardWitnessMode.Done), $"the guards were asked for their witnesses of the pick: {LastGuardWitnessesForSelfTest}");
                    else if (!pick.Outcome.Value.WitnessesCalled) Require(LastGuardWitnessesForSelfTest is null, "no witnesses are asked when the outcome calls none");
                    Require(opens == (session.AttemptOpen(new(pickId, lockedBox.Entity), AreaObjectTargets.ContainerBaseline(lockedBox.Row, Arcanum.Data.Combat.CombatFieldReader.ReadBreakable(lockedBox.Row).Fields!), false) == OpenAttempt.Opens),
                        $"the container's open attempt follows the pick ({pick.Outcome.Value.Result})");
                    pickResult = pick.Outcome.Value.Result.ToString();
                    FollowerPickTold(session, lockedBox.Row, Require);
                    GD.Print($"ARC-DEV-4556 item-aim container-pick entity={lockedBox.Entity} result={pickResult} light={LastContainerPickLightForSelfTest} witnesses-called={pick.Outcome.Value.WitnessesCalled} host={guardsAsked} asked={LastGuardWitnessesForSelfTest?.Witnesses}");
                }
            }
            // 9. ARC-RES-1327 (E8-g, ledger XR3, XR16): the Identify answer for a container opens the inventory window in mode 4 with no lock test. A locked container of the map is preferred (its items show anyway);
            //    the window moves nothing (a press on the hero's grid or the container's grid lifts nothing), has no Take all, and its close closes no lid.
            var contents = "NONE";
            if (_inventoryHost.Map(CurrentAreaMap) is { } contentsMap && _readyArea is { } contentsArea && _spellCastMap is { } castMap)
            {
                var contentsId = new SessionMapId(CurrentAreaMap);
                var boxes = contentsArea.Snapshot.Objects.Where(row => row.Scope == AreaScope.Core && row.Type == 2 && contentsMap.TryGetEntity(row.Key, out _))
                    .Select(row => _inventoryHost.Target(session, CurrentAreaMap, row.Key)).OfType<AreaInventoryTarget>().Where(t => t.Kind == AreaInventoryTargetKind.Container
                        && castMap.IdOf(t.Row.Key) is not null && Arcanum.Data.Combat.CombatFieldReader.ReadBreakable(t.Row).Fields is not null
                        && (contentsMap.RestockSeed(t.Entity).ContainerFlags & Arcanum.Simulation.Items.RestockRules.GeneratedOnceFlag) == 0).ToArray();
                bool Locked(AreaInventoryTarget t) => session.AttemptOpen(new(contentsId, t.Entity), AreaObjectTargets.ContainerBaseline(t.Row, Arcanum.Data.Combat.CombatFieldReader.ReadBreakable(t.Row).Fields!), false) == OpenAttempt.Locked;
                var box = boxes.FirstOrDefault(Locked) ?? boxes.FirstOrDefault();
                if (box is null) GD.Print($"{ItemAimCode} item-aim contents step NONE (no container without flag 0x200 on map {_readyMapName})");
                else
                {
                    var frameBefore = session.QueryOpenable(new(contentsId, box.Entity), AreaObjectTargets.ContainerBaseline(box.Row, Arcanum.Data.Combat.CombatFieldReader.ReadBreakable(box.Row).Fields!)).Frame;
                    var heldBefore = session.QueryPcInventory().Count;
                    if (InventoryOpen) EndInventory();
                    PostSpellLog(null, [new SpellCastEvent(SpellCastEventKind.IdentifyContainer, 0, SpellTargetObject.Container, castMap.IdOf(box.Row.Key)!)]);
                    for (var i = 0; i < 1200 && !ContentsWindow; i++) { Frame(); TakeDialogNpcSheet(); }
                    Require(ContentsWindow && ContentsHolderForSelfTest == box.Entity && LastIdentifyContentsForSelfTest is { Opened: true }, $"the Identify answer opened the container's window in mode 4: {_inventoryStatus}");
                    var view = _inventoryPanel!.ViewForSelfTest!;
                    Require(WindowOpen(InterfaceMode.Loot) && view is { Contents: true, HolderContainer: true } && view.Holder == box.Entity, "the window is the loot window's frame in contents mode");
                    Require(AreaEvents.LootWindowShowsContainer, "the open container holds the items' decay (ID6)");
                    var contentsGrid = _inventoryPanel._area;
                    Require(contentsGrid.Mode == AreaInventoryMode.Contents && !AreaLootArtLayout.TakeAllShown(contentsGrid.Mode), "mode 4 has no Take all button");
                    Require(!_inventoryPanel._takeAll.Visible, "the diagnostic window hides Take all too");
                    // ARC-UI-2489 (G04): ARC_AREA_CONTENTS_CAPTURE=PATH.png saves a readback of the See Contents window (mode 4) in the original look.
                    if (System.Environment.GetEnvironmentVariable("ARC_AREA_CONTENTS_CAPTURE") is { Length: > 0 } contentsCapture && _inventoryPanel.ArtMode && contentsGrid.LootLook)
                    {
                        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                        using var contentsShot = GetViewport().GetTexture().GetImage();
                        if (contentsShot.SavePng(contentsCapture) != Error.Ok) throw new InvalidOperationException("AREA_CONTENTS_CAPTURE_FAILED");
                    }
                    var pressed = 0;
                    if (view.LootGrid.Count > 0)
                    {
                        var rect = AreaLootArtLayout.FullRect(view.LootGrid[0], 0);
                        contentsGrid.PressAt(new(rect.X + rect.Width / 2f, rect.Y + rect.Height / 2f)); pressed++;
                        Require(contentsGrid.Held is null, "a press on the container's item lifts nothing");
                        contentsGrid.ReleaseAt(AreaInventoryGridArea.CellCentre(0));
                    }
                    if (view.Grid.Count > 0)
                    {
                        contentsGrid.PressAt(AreaInventoryGridArea.CellCentre(view.Grid[0].Slot)); pressed++;
                        Require(contentsGrid.Held is null, "a press on the hero's item lifts nothing either");
                        contentsGrid.ReleaseAt(AreaInventoryGridArea.CellCentre(view.Grid[0].Slot));
                    }
                    // ARC-UI-1918 (IW26, IW30): the hero's own doll toggle works in mode 4 (the button system's), while its worn items lift nothing there.
                    GD.Print($"ARC-UI-1918 item-aim contents {await HeroDollWindowStepAsync(contentsGrid, view, "contents", picks: false)}");
                    for (var i = 0; i < 4; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    Require(session.QueryPcInventory().Count == heldBefore && ContentsWindow, "nothing moved");
                    var shown = view.LootGrid.Count;
                    EndInventory();
                    Require(!InventoryOpen && ContentsHolderForSelfTest is null && !AreaEvents.LootWindowShowsContainer, "closed, the window holds nothing");
                    Require(session.QueryOpenable(new(contentsId, box.Entity), AreaObjectTargets.ContainerBaseline(box.Row, Arcanum.Data.Combat.CombatFieldReader.ReadBreakable(box.Row).Fields!)).Frame == frameBefore, "its open and close changed no lid");
                    contents = $"{(Locked(box) ? "locked" : "unlocked")} items={shown} pressed={pressed}";
                    GD.Print($"ARC-RES-1327 item-aim contents entity={box.Entity} {contents}");
                }
            }
            // 10. ARC-RES-1327 (E8-g, ledger XR4): the Identify answer for an item draws the item window of the hover window (0x57CCF0), after Divine Magick's mark has made it identified.
            var description = "NONE";
            // The hero is given a device (the smoke's own item) that Divine Magick's mark then identifies; the Identify answer for it draws the item window.
            string? carriedItem = null;
            if (!_messageLog.PaneMode)
            {
                var given = TechSmokeGive(data, 15100);
                var mark = session.MarkItemIdentified(session.Version, given);
                Require(mark.Disposition != GameSessionDisposition.Rejected && session.QueryItemIdentified(given), $"the item is marked identified: {mark.Disposition} {mark.Failure}");
                carriedItem = given;
            }
            else GD.Print($"{ItemAimCode} item-aim description step NONE (the message window is in a pane mode)");
            if (carriedItem is { } carried)
            {
                PostSpellLog(null, [new SpellCastEvent(SpellCastEventKind.IdentifyItem, 0, 5, carried)]);
                for (var i = 0; i < 20 && LastIdentifyDescriptionForSelfTest is null; i++) { Frame(); TakeDialogNpcSheet(); }
                Require(LastIdentifyDescriptionForSelfTest is { Shown: true } drawn && drawn.Item == carried, $"the item window is drawn for the identified item ({LastIdentifyDescriptionForSelfTest})");
                Require(ItemWindowTextsForSelfTest >= 1, "the item window has its name");
                description = $"{carried} texts={ItemWindowTextsForSelfTest}";
                GD.Print($"ARC-RES-1327 item-aim description item={carried} texts={ItemWindowTextsForSelfTest}");
            }
            // 11. ARC-UI-1411 (E8-g, ledger XR4): the Identify answer for an item the hero does not hold (one lying on the map or held by an NPC: its map row) draws the item window too (the wrapper 0x57CCF0 describes any object).
            var groundDescription = "NONE";
            if (!_messageLog.PaneMode && _inventoryHost.Map(CurrentAreaMap) is { } groundMap && _readyArea is { } groundArea && _spellCastMap is { } groundCast)
            {
                var candidates = groundArea.Snapshot.Objects.Where(row => row.Type is >= 5 and <= 14 && groundMap.TryGetEntity(row.Key, out var e) && InventoryItemKind(session, e) is null
                    && groundCast.IdOf(row.Key) is not null).Take(12).ToArray();
                foreach (var row in candidates)
                {
                    groundMap.TryGetEntity(row.Key, out var groundItem);
                    _messageLog.ClearHover(); LastIdentifyDescriptionForSelfTest = null;
                    PostSpellLog(null, [new SpellCastEvent(SpellCastEventKind.IdentifyItem, 0, row.Type, groundCast.IdOf(row.Key)!)]);
                    for (var i = 0; i < 20 && LastIdentifyDescriptionForSelfTest is null; i++) { Frame(); TakeDialogNpcSheet(); }
                    if (LastIdentifyDescriptionForSelfTest is not { Shown: true }) continue;
                    Require(ItemWindowTextsForSelfTest >= 1, "the item window of a map item has its name");
                    groundDescription = $"{groundItem} type={row.Type} texts={ItemWindowTextsForSelfTest}";
                    GD.Print($"ARC-UI-1411 item-aim ground description item={groundItem} type={row.Type} texts={ItemWindowTextsForSelfTest}");
                    break;
                }
                if (groundDescription == "NONE")
                {
                    Require(candidates.Length == 0, $"no map item of {candidates.Length} candidates was described on map {_readyMapName}");
                    GD.Print($"{ItemAimCode} item-aim ground description step NONE (no map item row on map {_readyMapName})");
                }
            }
            // 12. ARC-UI-1411 (ledger XR4): the Identify answer for a portal or scenery draws the object's hover window (its image and name), with no pointer on it.
            var objectWindows = new List<string>();
            if (!_messageLog.PaneMode && _hoverIndex is { } objectIndex && _readyArea is { } objectArea && _spellCastMap is { } objectCast)
            {
                var named = objectArea.Snapshot.Objects.Where(row => row.Type is 1 or 3 && objectIndex.Contains(row.Key) && !string.IsNullOrEmpty(objectIndex.Name(row.Key)) && objectCast.IdOf(row.Key) is not null)
                    .GroupBy(row => row.Type).Select(group => group.First()).ToArray();
                foreach (var row in named)
                {
                    _messageLog.ClearHover(); LastIdentifyObjectForSelfTest = null;
                    PostSpellLog(null, [new SpellCastEvent(SpellCastEventKind.IdentifyItem, 0, row.Type, objectCast.IdOf(row.Key)!)]);
                    for (var i = 0; i < 20 && LastIdentifyObjectForSelfTest is null; i++) { Frame(); TakeDialogNpcSheet(); }
                    if (LastIdentifyObjectForSelfTest is not { Shown: true } drawnObject || drawnObject.Key != row.Key) { objectWindows.Add($"type{row.Type}=skipped"); continue; }
                    Require(_messageLog.Shown is { Kind: AreaMessageKind.Object } shownObject && shownObject.Title.Length > 0, $"the object window of type {row.Type} has its name");
                    objectWindows.Add($"type{row.Type}={_messageLog.Shown!.Title}");
                    GD.Print($"ARC-UI-1411 item-aim object window type={row.Type} name={_messageLog.Shown.Title}");
                }
                Require(named.Length == 0 || objectWindows.Any(window => !window.EndsWith("=skipped", StringComparison.Ordinal)), $"no portal or scenery window was drawn: {string.Join(' ', objectWindows)}");
                if (named.Length == 0) GD.Print($"{ItemAimCode} item-aim object window step NONE (no named portal or scenery on map {_readyMapName})");
            }
            // 13. ARC-UI-1451 (ledger XR4): the Identify answer for a made item the hero dropped on the map (no map row, only the session's placed item) draws its item window too.
            var droppedDescription = "NONE";
            if (carriedItem is { } dropping && !_messageLog.PaneMode && _inventoryHost is { } dropHost && dropHost.GridMoveItem(session, dropping, _areaKitGridMove) is { } dropFacts && HeroLocationKnown())
            {
                var dropped = session.DropHeroItem(session.Version, dropping, dropFacts, dropHost.ItemScripts(session), ItemTriggersNow());
                Require(dropped.Disposition == GameSessionDisposition.Changed && dropped.DeclinedBy is null && session.QueryPlacedItems().Any(placed => placed.Entity == dropping),
                    $"the made item lies on the map: {dropped.Disposition} {dropped.Failure}");
                Require(InventoryItemKind(session, dropping) is null && ItemMapRow(dropping) is null, "a dropped made item has neither a hero kind nor a map row");
                _messageLog.ClearHover(); LastIdentifyDescriptionForSelfTest = null;
                PostSpellLog(null, [new SpellCastEvent(SpellCastEventKind.IdentifyItem, 0, 5, dropping)]);
                for (var i = 0; i < 20 && LastIdentifyDescriptionForSelfTest is null; i++) { Frame(); TakeDialogNpcSheet(); }
                Require(LastIdentifyDescriptionForSelfTest is { Shown: true } lying && lying.Item == dropping, $"the item window is drawn for the dropped made item ({LastIdentifyDescriptionForSelfTest})");
                Require(ItemWindowTextsForSelfTest >= 1, "the item window of a dropped made item has its name");
                droppedDescription = $"{dropping} texts={ItemWindowTextsForSelfTest}";
                GD.Print($"ARC-UI-1451 item-aim dropped description item={dropping} texts={ItemWindowTextsForSelfTest}");
            }
            else GD.Print($"{ItemAimCode} item-aim dropped description step NONE (no made item to drop, or a pane mode)");
            // 14. ARC-UI-1458 (ledger XR4): the Identify answer for a made item an NPC holds (no map row, not on the ground, not the hero's) draws its item window too: the session names its kind.
            var heldDescription = "NONE";
            if (!_messageLog.PaneMode && _inventoryHost.Map(CurrentAreaMap) is { } holderMap && holderMap.TryGetEntity(npc.Row.Key, out var holderEntity) && data.Kind(15100) is { } heldKind)
            {
                var added = session.AddItemToNpc(session.Version, holderEntity, heldKind, AreaInventoryHost.DiagnosticInsertCheck);
                Require(added.Disposition == GameSessionDisposition.Changed && added.Item is not null, $"the NPC was given a made item: {added.Disposition} {added.Failure}");
                var held = added.Item!;
                Require(InventoryItemKind(session, held) is null && PlacedItemKind(session, held) is null && ItemMapRow(held) is null && session.QueryPrototypeItemKind(held) is not null, "an NPC's made item has neither a hero kind nor a map row, only the session's kind");
                _messageLog.ClearHover(); LastIdentifyDescriptionForSelfTest = null;
                PostSpellLog(null, [new SpellCastEvent(SpellCastEventKind.IdentifyItem, 0, 5, held)]);
                for (var i = 0; i < 20 && LastIdentifyDescriptionForSelfTest is null; i++) { Frame(); TakeDialogNpcSheet(); }
                Require(LastIdentifyDescriptionForSelfTest is { Shown: true } heldWindow && heldWindow.Item == held, $"the item window is drawn for the made item an NPC holds ({LastIdentifyDescriptionForSelfTest})");
                Require(ItemWindowTextsForSelfTest >= 1, "the item window of an NPC's made item has its name");
                heldDescription = $"{held} texts={ItemWindowTextsForSelfTest}";
                GD.Print($"ARC-UI-1458 item-aim npc-held description item={held} texts={ItemWindowTextsForSelfTest}");
            }
            else GD.Print($"{ItemAimCode} item-aim npc-held description step NONE (a pane mode, or no NPC entity)");
            // The pointer finds a dropped item with no map row and a junk pile the session made (ARC-MAGIC-5837).
            if (data.Kind(15100) is { } droppedKind && AreaDropMapNow() is not null && HeroLocationKnown()) GD.Print($"ARC-MAGIC-5837 item-aim dropped-aim {await DroppedAimStepAsync(session, droppedKind, () => TechSmokeGive(data, 15100), Screen, Require)}");
            else GD.Print($"{ItemAimCode} item-aim dropped-aim step NONE (no kind for the smoke's own item, or no drop map)");
            // 12. ARC-TECHNOLOGY-5471: a laid trap marker is hovered as a trap object and takes damage.
            var laidTrap = await LaidTrapStepAsync(session, () => TechSmokeGive(data, 15100), HeroCell()!.Value, Screen, Require);
            GD.Print($"ARC-TECHNOLOGY-5471 item-aim laid-trap name='{laidTrap}'");
            GD.Print("ARC-DEV-365 native-smoke item-aim PASS " + System.Text.Json.JsonSerializer.Serialize(new { Map = _readyMapName, Tile = tileGoal, Npc = npc.Id, Notice = _itemAimLast, Sheet = sheet, ContainerPick = pickResult, Contents = contents, Description = description, GroundDescription = groundDescription, DroppedDescription = droppedDescription, HeldDescription = heldDescription, ObjectWindow = objectWindows.Count == 0 ? "NONE" : string.Join(" ", objectWindows) }));
        }
        finally
        {
            if (InventoryOpen) EndInventory();
            CancelArmedLockpicks("the smoke ended");
            HeroRunsHost()?.LoseAll("SMOKE_ITEM_AIM_END");
            if (scaled) _areaSmokeTime = (_areaSmokeTime + 19) / 20;
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus;
            _worldFocused = focused; RestoreWorldTestTime(testTime);
            PublishWorldSelection();
        }
    }
}
