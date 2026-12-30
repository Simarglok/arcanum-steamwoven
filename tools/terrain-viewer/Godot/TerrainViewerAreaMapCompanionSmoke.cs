using Arcanum.Data.Area;
using Arcanum.Presentation;
using Arcanum.Scripting.Dialog;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-WORLD-037 native observation (map mode, after the resource stages and before the transfer smoke): a drawn dialog NPC
// of the map with follow facts from its data joins the session party (the session's forced join, as a script follow
// does, while a conversation with it is open; the dialog's JO goes through the same session party port); closing the
// conversation rebuilds the group, so it becomes a companion, follows the PC placed 6 cells
// away on a cell it can walk to, to within 2, and is drawn there (or hidden by a roof over its cell). It stays following, so the transfer smoke that runs next carries it
// (ARC-WORLD-037 native-smoke carry).
public partial class ViewerToolsApp
{
    // ARC-AI-1695: the NPC of the start map without a dialog force-joined by the disarm-handover smoke (what Dominate Will does).
    private string? _smokeLedNpc;

    // ARC-DEV-4527: `quick` is the join the window-moving stages (follower-far, teleport-follow) need: the NPC joins and stands in the group, nothing else (the follow range and the led NPC are the headless
    // QuestScenarioCompanionCarryRealDataTests; the walk, the order's interface mode, the attack click and the line of fire are the transfer stage's).
    private async Task RunAreaMapCompanionSmokeAsync(bool quick = false)
    {
        _smokeCompanion = null;
        if (_areaSession is not { } session || _conversationHost is not { PartyWired: true } host || _readyArea is not { } area
            || _worldActor.Session is not AreaGridSession grid)
        { GD.Print($"ARC-WORLD-037 native-smoke follow NONE map={_readyMapName} (no session party: {_companionData?.Detail})"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-WORLD-037 follow smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_MAP_FOLLOW_SMOKE_FAILED");
        }
        var map = new AreaMapRuntime(area.Snapshot, grid.Snapshot, grid.Chart);
        // The first free living NPC of the map (ARC-WORLD-049: a dead one lies as a corpse and is looted, not joined) with a
        // cell 6 cells from its T0 cell that it can walk to (ARC-RENDER-024: a main-map window can hold NPCs standing where
        // no open step leads away).
        var routes = new AreaRouteSource(map.Steps, map.Chart);
        CellCoord? Far(CellCoord origin)
        {
            var seen = new HashSet<CellCoord> { origin }; var queue = new Queue<CellCoord>([origin]);
            while (queue.TryDequeue(out var from) && seen.Count < 20000)
                foreach (var direction in Enum.GetValues<NeighborDirection>())
                {
                    var next = Arcanum.Simulation.Navigation.RoutePlanner.Neighbor(from, direction);
                    if (seen.Contains(next) || !routes.Contains(next) || routes.Assess(from, direction) != Arcanum.Simulation.Navigation.RouteStepVerdict.Open) continue;
                    seen.Add(next); queue.Enqueue(next);
                    if (FollowDistanceRules.Distance(next, origin) >= 6) return next;
                }
            return null;
        }
        var candidates = _companionTemplates.Where(t => t.Home.RuntimeMap == CurrentAreaMap && !SpeakerDead(t.Speaker)
            && session.QueryCompanion(t.Entity).Standing == CompanionStanding.Free).ToArray();
        var (template, far) = candidates.Select(t => (Template: t, Far: Far(t.HomeOrigin))).FirstOrDefault(p => p.Far is not null);
        if (template is null)
        { GD.Print($"ARC-WORLD-037 native-smoke follow NONE map={_readyMapName} templates={_companionTemplates.Count} free={candidates.Length} (none can walk 6 cells)"); return; }
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime;
        _worldFocusSimulationForSelfTest = true;
        try
        {
            _worldFocused = true; SelectSimulatedPadForSelfTest();
            if (!quick) await CheckJoinerPlaceSmokeAsync(map, template, Require);
            // The join lands while a conversation with the NPC is open, so closing it runs the production rebuild.
            BeginConversation(template.Speaker);
            AreaSmokeFramesUntilConversation(); Require(ConversationOpen, "a conversation with the NPC opened: " + _conversationNotice);
            var joined = session.ForceJoinParty(session.Version, template.Entity);
            Require(joined.Disposition != GameSessionDisposition.Rejected, "joined: " + joined.Failure);
            for (var close = 0; close < 4 && ConversationOpen; close++) _conversationPanel!._leave.EmitSignal(BaseButton.SignalName.Pressed);
            Require(!ConversationOpen, "the conversation closed");
            Require(_areaCompanions?.Companions.SingleOrDefault(c => c.Entity == template.Entity) is { Standing: CompanionStanding.Following },
                "the NPC is a following companion: " + _areaCompanions?.Status());
            if (quick)
            {
                _smokeCompanion = template.Entity;
                GD.Print("ARC-WORLD-037 native-smoke follow-join PASS " + System.Text.Json.JsonSerializer.Serialize(new { Map = _readyMapName, template.Speaker.ScriptId }));
                return;
            }
            // ARC-DEV-110 (MIG16 S3): a portrait's walk order waits for its tile as interface mode 18 (follower order) pushed over the base, with
            // the game cursor; the next press, a cancel or a window pops it, and a window that opens over it replaces it.
            FollowerMenuChosen(template.Entity, FollowerMenuItem.Walk);
            Require(_pendingOrder is not null && TargetModeOpen(InterfaceMode.FollowerOrder) && TargetsMatchStack && _interfaceWindows.Stack.Depth == 2
                && _interfaceWindows.Stack.Current == InterfaceMode.FollowerOrder && CursorMode == AreaCursorMode.Game, "the walk order is mode 18 on the stack: " + StackText() + " " + _companionNotice);
            CancelPendingOrder("the smoke");
            Require(_pendingOrder is null && !TargetModeOpen(InterfaceMode.FollowerOrder) && TargetsMatchStack && _interfaceWindows.Stack.Depth == 1, "the cancel left mode 18: " + StackText());
            FollowerMenuChosen(template.Entity, FollowerMenuItem.Walk);
            Require(TargetModeOpen(InterfaceMode.FollowerOrder), "the order waits again: " + _companionNotice);
            // A new menu choice replaces the order still waiting (one order at a time), and the cancel leaves the mode again.
            FollowerMenuChosen(template.Entity, FollowerMenuItem.Walk);
            Require(TargetModeOpen(InterfaceMode.FollowerOrder) && TargetsMatchStack && _interfaceWindows.Stack.Depth == 2, "a second choice keeps one order: " + StackText());
            CancelPendingOrder("the smoke");
            Require(_pendingOrder is null && _interfaceWindows.Stack.Depth == 1 && TargetsMatchStack, "the order left: " + StackText());
            // The PC 6 cells away on a cell the NPC can walk to (a breadth-first search over open steps from its T0 cell).
            AreaSmokePlace(map, far!.Value);
            var companion = _areaCompanions!.Companions.Single(c => c.Entity == template.Entity);
            var pc = ((AreaGridSession)_worldActor.Session!).State.CommittedCell;
            var frames = 0;
            for (; frames < 600 && (companion.Grid.State.Phase != MovementPhase.Settled
                || FollowDistanceRules.Distance(companion.Grid.State.CommittedCell, pc) > FollowDistanceRules.Range); frames++) AreaSmokeFrame();
            var cell = companion.Grid.State.CommittedCell;
            var reached = FollowDistanceRules.Distance(cell, pc) <= FollowDistanceRules.Range;
            _camera!.ResetWorld(WorldAnchor, WorldViewport, _worldPreferredZoom);
            PublishWorldSelection();
            for (var frame = 0; frame < 3; frame++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            }
            var world = map.Chart.ToWorld(cell);
            var drawn = _canvas!.AreaVisibleCommands.Any(c => c.Identity == companion.Key && c.MapX == world.X && c.MapY == world.Y);
            // A roof over its cell (the PC outside the building) hides it there, as the original does (ledger RF4).
            var underRoof = !drawn && _canvas.AreaRoofCovers(companion.Key);
            var moving = AreaCompanionCommands()?.Where(c => c.Identity == companion.Key).ToArray() ?? [];
            Require(reached, $"it followed within {FollowDistanceRules.Range} of the PC in {frames} frames: at {world}, PC {map.Chart.ToWorld(pc)}");
            Require(drawn || underRoof, $"its body is drawn on its cell {world}: moving commands {moving.Length} at "
                + string.Join(",", moving.Select(c => $"{c.MapX},{c.MapY} hidden {_canvas.AreaHiddenOf(c)}"))
                + "; visible with its key " + string.Join(",", _canvas.AreaVisibleCommands.Where(c => c.Identity == companion.Key).Select(c => $"{c.MapX},{c.MapY}"))
                + $"; companions map {_areaCompanions?.Map.RuntimeMap} shown {_readyArea?.Snapshot.RuntimeMap}");
            RecordAreaCompanions("smoke");
            RequireFollowerPicture(template.Entity, Require);
            RequireCompanionAttackClick(companion, Require);
            RequireCompanionOnLineOfFire(companion, Require);
            _smokeCompanion = template.Entity;
            GD.Print("ARC-WORLD-037 native-smoke follow PASS " + System.Text.Json.JsonSerializer.Serialize(new {
                Map = _readyMapName, template.Speaker.ScriptId, Prototype = template.Speaker.Row.PrototypeNumber, template.Facts.Level, template.Facts.Thresholds,
                From = map.Chart.ToWorld(template.HomeOrigin), Pc = map.Chart.ToWorld(pc), At = world, UnderRoof = underRoof, Frames = frames, Templates = _companionTemplates.Count, Parity = "NOT_VERIFIED" }));
        }
        finally
        {
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus;
            _worldFocused = focused; RestoreWorldTestTime(testTime);
        }
    }

    /// <summary>
    /// ARC-COMBAT-1945 (0x54ED30, 0x54EFDA): in combat mode a click on a companion that moves with its own actor (here the release over its portrait, the body click takes the same branch) is an attack only with left Alt held; the attack
    /// goal names the companion and reads its live cell, not its T0 cell. The goal is cancelled before any frame, so the companion stays unhurt and the hero stays put for the transfer smoke that follows.
    /// </summary>
    private void RequireCompanionAttackClick(AreaCompanion companion, Action<bool, string> require)
    {
        var wasInCombat = HeroInCombatMode;
        if (!wasInCombat) ToggleCombatMode();
        try
        {
            require(HeroInCombatMode, "the hero is in combat mode for the companion attack click");
            _leftAltForSelfTest = false;
            FollowerPortraitClick(companion.Entity);
            require(_attack is null, "a companion click in combat mode without left Alt attacks nothing: " + _companionNotice);
            _leftAltForSelfTest = true;
            FollowerPortraitClick(companion.Entity);
            require(_attack is { } goal && goal.Entity == companion.Entity, "a companion click with left Alt starts the attack goal on it: " + _companionNotice + " / " + _attackNotice);
            var (x, y) = _areaCompanions!.WorldCell(companion.Speaker);
            var live = new CellCoord(checked((int)x), checked((int)y));
            require(LiveWorldCell(companion.Speaker.Row) == (x, y) && (x, y) != (companion.Speaker.WorldX, companion.Speaker.WorldY), "the attack reads the companion's live cell, not its T0 cell");
            var aimed = HeroAttackTarget(AttackTargetOf(_attack!));
            require(aimed is { Dead: false } && aimed.Value.Tile == live, $"the goal's target is the companion on its live cell {live}: {aimed} life={_areaSession!.QueryLife(_attack!.Combat!.Target).View?.Status} target={AreaTargetOf(companion.Key)?.Dead}");
            GD.Print($"ARC-COMBAT-1945 native-smoke companion-attack PASS target={companion.Entity} live={live} t0={companion.Speaker.WorldX},{companion.Speaker.WorldY}");
        }
        finally
        {
            _leftAltForSelfTest = false;
            CancelAreaAttack(null);
            HeroRequests.Apply(new StopRequest(null));
            if (HeroInCombatMode && !wasInCombat) ToggleCombatMode();
        }
    }

    /// <summary>
    /// ARC-COMBAT-2568 (RH6, 0x4B3170, 0x4B2F60): a companion that stops the hero's ranged line of fire is struck like any critter. The check hands the attack on a far NPC to the strike of the line's blocker with the companion as the blocker
    /// (the goal's own reach test admits only a clear line, so the strike is called as when the line changed after it): the hit is the companion's (the status line and the strike name it, the dice roll), the far NPC keeps its hit points,
    /// and the companion is healed back so the transfer smoke that follows sees it unhurt.
    /// </summary>
    private void RequireCompanionOnLineOfFire(AreaCompanion companion, Action<bool, string> require)
    {
        if (_areaSession is not { } session || _combatHost is null || _readyArea is not { } area || _worldActor.Session is not AreaGridSession grid) return;
        var runtime = CurrentAreaMap;
        var far = area.Snapshot.Objects.Where(row => row.Type == 16 && row.Scope == AreaScope.Core && row.WorldX is not null && row.WorldY is not null && !IsAreaCompanion(row.Key))
            .Select(row => _combatHost.Target(session, runtime, row.Key))
            .FirstOrDefault(t => t is { Dead: false, Follower: false, Build.Combat: not null } && session.QueryLife(t.Build.Combat!.Target).View?.Status.IsDead != true);
        if (far is null || AreaTargetOf(companion.Key) is not { Dead: false, Build.Combat: { } combat } struck)
        { GD.Print($"ARC-COMBAT-2568 native-smoke companion-on-line NONE map={_readyMapName} (no living NPC with combat values, or the companion is no combat target)"); return; }
        // The session's reach test passes the strike only up to the weapon's range, so the hero stands next to the companion (the strike's distance is the hero's to the blocker); it goes back afterwards.
        var map = new AreaMapRuntime(area.Snapshot, grid.Snapshot, grid.Chart);
        var home = grid.State.CommittedCell;
        var (cx, cy) = _areaCompanions!.WorldCell(companion.Speaker);
        if (ApproachCell(grid, cx, cy, 1) is not { } beside) { GD.Print($"ARC-COMBAT-2568 native-smoke companion-on-line NONE map={_readyMapName} (no cell next to the companion)"); return; }
        var wasInCombat = HeroInCombatMode;
        var life = session.QueryLife(combat.Target).View!.Status;
        var farLife = session.QueryLife(far.Build.Combat!.Target).View!.Status;
        int distance;
        try
        {
            AreaSmokePlace(map, beside);
            if (!HeroInCombatMode) ToggleCombatMode();
            var here = (AreaGridSession)_worldActor.Session!;
            var cell = here.Chart.ToWorld(here.State.CommittedCell);
            var (x, y) = _areaCompanions!.WorldCell(companion.Speaker);
            distance = (int)Math.Max(Math.Abs(x - cell.X), Math.Abs(y - cell.Y));
            require(distance == 1, $"the hero stands next to the companion (distance {distance})");
            _lineOfFireStruck = null; _lastCritterAttackForSelfTest = null;
            var draws = session.QueryRandom().Draws;
            var goal = new AttackGoal(far, far.Build.Combat!, null);
            StrikeBlocker(goal, companion.Speaker.Row, here);
            require(_lineOfFireStruck == companion.Entity, $"the line of fire's strike is the companion's ({_lineOfFireStruck} for {companion.Entity}): {_attackNotice}");
            require(session.QueryRandom().Draws > draws && _lastCritterAttackForSelfTest is { Disposition: not GameSessionDisposition.Rejected, Shot: null }, $"the strike rolled and resolved as an attack on a critter: {_lastCritterAttackForSelfTest?.Disposition} {_lastCritterAttackForSelfTest?.Failure}");
            require(session.QueryLife(far.Build.Combat!.Target).View!.Status.HitPoints == farLife.HitPoints, "the far NPC keeps its hit points");
            var after = session.QueryLife(combat.Target).View!.Status.HitPoints;
            require(_lastCritterAttackForSelfTest?.Resolution?.Outcome is not (AttackOutcome.Hit or AttackOutcome.CriticalHit) || after < life.HitPoints, $"a hit lowers the companion's hit points ({life.HitPoints} to {after})");
            GD.Print($"ARC-COMBAT-2568 native-smoke companion-on-line PASS target={companion.Entity} far={far.Entity} distance={distance} hp={life.HitPoints}->{session.QueryLife(combat.Target).View!.Status.HitPoints} outcome={_lastCritterAttackForSelfTest?.Resolution?.Outcome}");
        }
        finally
        {
            _lineOfFireStruck = null;
            CancelAreaAttack(null);
            var healed = session.Heal(session.Version, combat.Target, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
            if (healed.Disposition == GameSessionDisposition.Rejected) GD.Print($"ARC-COMBAT-2568 companion-on-line heal refused failure={healed.Failure}");
            if (HeroInCombatMode && !wasInCombat) ToggleCombatMode();
            AreaSmokePlace(map, home);
            for (var frames = 0; frames < 600 && (companion.Grid.State.Phase != MovementPhase.Settled
                || FollowDistanceRules.Distance(companion.Grid.State.CommittedCell, home) > FollowDistanceRules.Range); frames++) AreaSmokeFrame();
        }
    }

    /// <summary>
    /// ARC-DEV-4527: used by the disarm-handover smoke alone (the follow and carry checks of a led NPC are headless). ARC-AI-1695: the part of the follow smoke that joins an NPC of the map without a dialog (a Dominate Will target: <c>ForceJoinParty</c>, no conversation) next to the dialog
    /// companion. The nearest living free NPC of the map that is drawn, has follow facts and is not a dialog speaker joins; the group is rebuilt with its led body (script 0) and it
    /// follows the hero within the follow distance, drawn. It stays following (<see cref="_smokeLedNpc"/>).
    /// </summary>
    private void JoinLedMapNpcForSmoke(GameSessionOwner session, AreaLoadResult area, AreaMapRuntime map, string dialogCompanion, CellCoord pc, bool portraits = true)
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-AI-1695 led-follow smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_MAP_LED_FOLLOW_FAILED");
        }
        if (_inventoryHost?.Maps.SingleOrDefault(m => m.RuntimeMap == CurrentAreaMap) is not { } inventory)
        { GD.Print($"ARC-AI-1695 native-smoke led-follow NONE map={_readyMapName} (no inventory of the map)"); return; }
        var speakerKeys = AreaConversationHost.FindSpeakers(area.Snapshot).Select(sp => sp.Row.Key).ToHashSet();
        var here = map.Chart.ToWorld(pc);
        var candidate = session.QueryMapInventory(new(CurrentAreaMap))!.Holders
            .Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && h.Entity != dialogCompanion && session.QueryCompanion(h.Entity).Standing == CompanionStanding.Free)
            .Select(h => (Holder: h, Row: inventory.Row(h.Entity)))
            // Not a pre-made hero's NPC (their heartbeat scripts 1781-1792 kill the unchosen ones once the AI runs, ARC-WORLD-114).
            // ARC-AI-1851: not an NPC whose stored object is off or not drawn (0x2 / 0x100: the AI host takes it for hidden, so no forced pass sends it home, and no spell targets it).
            .Where(c => c.Row.Type == 16 && !speakerKeys.Contains(c.Row.Key) && c.Row.WorldX is not null && c.Row.WorldY is not null
                && (_combatHost?.Fields(c.Holder.Entity)?.Object.Flags & 0x102) == 0
                && area.Plan.Commands.Any(command => command.Identity == c.Row.Key)
                && AreaUseScriptHost.LoadedSlot(c.Row, Arcanum.Scripting.Scr.ScrPoint.Heartbeat)?.Script is not (>= 1781 and <= 1792)
                && MapCompanionFacts(new AreaSpeaker(AreaCompanionTemplate.LedMapNpcIndexBase, c.Row, 0, c.Row.WorldX!.Value, c.Row.WorldY!.Value)) is not null)
            .OrderBy(c => Math.Max(Math.Abs(c.Row.WorldX!.Value - here.X), Math.Abs(c.Row.WorldY!.Value - here.Y))).ThenBy(c => c.Holder.Entity, StringComparer.Ordinal)
            .FirstOrDefault();
        if (candidate.Holder is null)
        { GD.Print($"ARC-AI-1695 native-smoke led-follow NONE map={_readyMapName} (no living free NPC without a dialog with follow facts that the scene draws)"); return; }
        var led = candidate.Holder.Entity;
        var joined = session.ForceJoinParty(session.Version, led);
        Require(joined.Disposition != GameSessionDisposition.Rejected, "the NPC without a dialog was force-joined: " + joined.Failure);
        var frames = 0;
        for (; frames < 600 && (_areaCompanions?.Companions.SingleOrDefault(c => c.Entity == led) is not { } found || found.Speaker.ScriptId != 0
            || found.Grid.State.Phase != MovementPhase.Settled || FollowDistanceRules.Distance(found.Grid.State.CommittedCell, ((AreaGridSession)_worldActor.Session!).State.CommittedCell) > FollowDistanceRules.Range); frames++) AreaSmokeFrame();
        var companion = _areaCompanions?.Companions.SingleOrDefault(c => c.Entity == led);
        Require(companion is { Standing: CompanionStanding.Following } && companion.Speaker.ScriptId == 0, "the NPC without a dialog is a following companion with a led body (script 0): " + _areaCompanions?.Status());
        var cell = companion!.Grid.State.CommittedCell;
        var close = FollowDistanceRules.Distance(cell, ((AreaGridSession)_worldActor.Session!).State.CommittedCell);
        Require(close <= FollowDistanceRules.Range, $"it followed within {FollowDistanceRules.Range} of the PC in {frames} frames: {close}");
        RecordAreaCompanions("led-follow smoke");
        if (portraits) RequireFollowerPicture(led, Require); // the pad's HUD has no strips and no portraits of the original
        _smokeLedNpc = led;
        GD.Print("ARC-AI-1695 native-smoke led-follow PASS " + System.Text.Json.JsonSerializer.Serialize(new {
            Map = _readyMapName, Entity = led, Prototype = candidate.Row.PrototypeNumber, From = $"{candidate.Row.WorldX},{candidate.Row.WorldY}", Distance = close, Frames = frames }));
    }

    /// <summary>After the transfer smoke: the companion the follow smoke joined is drawn where the PC arrived. ARC-DEV-4527: where it stands, the visitor's talk, gift, fight and body read and the led NPC's carry and
    /// homecoming are the headless QuestScenarioCompanionCarryRealDataTests.</summary>
    private void ReportAreaMapCarry(string from, bool sameMap)
    {
        if (_smokeCompanion is not { } entity) return;
        var companion = _areaCompanions?.Companions.SingleOrDefault(c => c.Entity == entity);
        var cell = companion is null ? default : _areaCompanions!.WorldCell(companion.Speaker);
        var drawn = companion is not null && (_canvas!.AreaVisibleCommands.Any(c => c.Identity == companion.Key && c.MapX == cell.X && c.MapY == cell.Y)
            || _canvas.AreaRoofCovers(companion.Key));
        if (companion is null || !drawn)
        {
            GD.Print($"ARC-WORLD-037 follow smoke FAIL: the companion did not arrive with the PC or is not drawn (drawn {drawn}; {_areaCompanions?.Status()})");
            throw new InvalidOperationException("AREA_MAP_CARRY_FAILED");
        }
        GD.Print("ARC-WORLD-037 native-smoke carry PASS " + System.Text.Json.JsonSerializer.Serialize(new {
            From = from, To = _readyMapName, SameMap = sameMap, At = $"{cell.X},{cell.Y}", Drawn = drawn }));
    }
}
