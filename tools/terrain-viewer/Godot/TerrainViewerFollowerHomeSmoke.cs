using Arcanum.Simulation.Movement;
using Arcanum.Presentation.Hud;
using Arcanum.Data.Lighting;
using Arcanum.Data.Terrain;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Party;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-DEV-4418: the stage "follower-home" is the visitor's barter window, bubble and (ARC-COMBAT-5673, ARC-RENDER-5716) drawn stun, death and corpse alone (the homecoming of the follower and, ARC-DEV-4527, of the led NPC runs headless).
    // ARC-DEV-116 (MIG11 S5, B09, smoke plan SM29) native observation (only when named, inside the transfer stage's carry, with --hero): the companion the follow smoke carried to the destination is a visitor there.
    private async Task SendAreaMapFormerFollowerHomeAsync()
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-DEV-116 follower-home smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_MAP_FOLLOWER_HOME_FAILED");
        }
        if (_smokeCompanion is not { } entity || _areaSession is not { } session || session.QueryHero() is null
            || _areaCompanions?.Companions.SingleOrDefault(c => c.Entity == entity) is not { } companion || companion.Template.Home.RuntimeMap == CurrentAreaMap)
        { GD.Print($"ARC-DEV-116 native-smoke follower-home NONE (no visitor here: map {_readyMapName}, hero {_areaSession?.QueryHero() is not null})"); return; }
        // ARC-DEV-4418: the homecoming and the return trip of the follower (the marks, the notices, the forced pass, the ping, the place on its home map) are the headless QuestScenarioMapChangeRealDataTests
        // (A_released_follower_carried_to_another_map_goes_home_by_the_frames_ping, which also takes the hero back and checks the notice); the windowed stage keeps the visitor's barter window.
        CheckVisitorBubbleSmoke(entity, Require);
        CheckVisitorBarterSmoke(entity, session, Require);
        await CheckVisitorLightSmokeAsync(entity, session, Require);
        companion = _areaCompanions!.Companions.Single(c => c.Entity == entity);
        await CheckVisitorPickPocketSmokeAsync(companion, session, Require);
        await CheckVisitorEyeCandySmokeAsync(entity, Require);
        await CheckCompanionReadersSmokeAsync(entity, "away", Require);
        await CheckVisitorFacingSmokeAsync(entity, Require);
        session = _areaSession!; // the check above loaded a save
        companion = _areaCompanions!.Companions.Single(c => c.Entity == entity);
        await CheckVisitorLookupSmokeAsync(companion, session, Require);
        await CheckVisitorStunSmokeAsync(companion, session, Require);
        await CheckVisitorWornBodySmokeAsync(entity, companion.Key, Require);
    }

    // ARC-COMBAT-5673 native observation (late in the follower-home stage; F8 brings the companion back after it): the carried companion, which has no row on the shown map, is drawn with the frames of its stunned ART while
    // its stun runs, and with those of its dying one when it dies there. How long they last is headless (QuestScenarioHeroKnockdownRealDataTests). ARC_VISITOR_STUN_CAPTURE (a path prefix) saves views; they stay local.
    private async Task CheckVisitorStunSmokeAsync(AreaCompanion companion, GameSessionOwner session, Action<bool, string> require)
    {
        if (_combatHost is not { } combat || _canvas is null || _readyArea is not { } area) { GD.Print("ARC-COMBAT-5673 native-smoke visitor-stun NONE (no combat host)"); return; }
        var (entity, key) = (companion.Entity, companion.Key);
        var aiBefore = _aiForSmoke; var focused = _worldFocused; var hudWas = _hud?.Visible ?? false;
        var capture = System.Environment.GetEnvironmentVariable("ARC_VISITOR_STUN_CAPTURE");
        // The view stays where the smoke puts it, not on the hero (the stage holds the focus simulation).
        _worldFocused = false; _aiForSmoke = true;
        async Task Settle()
        {
            TickAreaClock(_talkSmokeHostMs += 50);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            SyncAreaInventory(); FlushSpellLog(null); ProcessAreaAi(); ProcessHeroKnockdown();
        }
        async Task Shot(string name)
        {
            if (capture is not { Length: > 0 }) return;
            if (_hud is not null) _hud.Visible = false;
            for (var i = 0; i < 2; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            if (_hud is not null) _hud.Visible = hudWas;
            require(image is not null && image.SavePng($"{capture}-{name}.png") == Error.Ok, "the view was not saved: " + name);
        }
        // The distinct frames of the pose drawn on the canvas while `going`, at most `limit` steps of 50 ms.
        async Task<HashSet<int>> Drawn(int limit, Func<bool> going, string name)
        {
            var frames = new HashSet<int>();
            // frames: the synthetic world clock steps 50 ms per iteration, so the count bounds the simulated time.
            for (var step = 1; step <= limit; step++)
            {
                await Settle();
                if (step == 10) await Shot(name);
                if (_canvas!.AreaVisibleCommands.FirstOrDefault(c => c.Identity == key)?.Frame is { } shown && shown.Policy == AreaFallenPoses.Policy) frames.Add(shown.Frame);
                if (step >= 10 && !going()) break;
            }
            return frames;
        }
        try
        {
            for (long until = 0; AreaAiHostNow() is null && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await Settle();
            require(AreaAiHostNow() is not null && NpcRowOf(area, entity) is null, "the AI host is built and the shown map has no row for the visitor");
            var cell = _areaCompanions!.WorldCell(companion.Speaker);
            var tile = TerrainGeometry.Project(checked((int)(cell.X - area.Plan.Chart.OriginX)), checked((int)(cell.Y - area.Plan.Chart.OriginY)));
            _camera!.ResetWorld(new GamepadLab.Core.Vec2(tile.X + 40d, tile.Y + 20d), WorldViewport, 2);
            var life = combat.Build(session, entity).Combat?.Target;
            require(life is not null, "the visitor has combat values");
            var stun = session.ApplyDamage(session.Version, life!, new LifeDamage { Effects = CriticalHitEffects.Stun });
            require(stun.Outcome?.Events.HasFlag(LifeEvents.Stunned) == true, $"the stun landed: {stun.Disposition} {stun.Failure}");
            bool Stunned() => session.QueryGoals().RunsOf(entity).Any(r => r.Bottom.Goal == GoalType.AnimateStunned);
            var stunned = await Drawn(40, Stunned, "stun");
            var clip = NpcAnimationClip(entity, AreaFallenPoses.Stunned);
            require(clip is { Frames: > 2 } && stunned.Count > 2, $"the stunned visitor is drawn with its stunned ART: {stunned.Count} frames, clip {clip}");
            if (Stunned()) AreaAiHostNow()!.InterruptForTalk(entity);
            await Settle();
            // ARC-RENDER-5795: it dies with a lamp in its hand.
            var lamp = HandVisitorLamp(entity, session, require);
            var killed = session.ApplyDamage(session.Version, life!, new LifeDamage { HitPoints = 1000 });
            require(killed.Outcome?.Events.HasFlag(LifeEvents.Died) == true, $"the kill landed: {killed.Disposition} {killed.Failure}");
            var dying = await Drawn(80, () => AreaAiHostNow()?.DyingRunning(entity) == true, "dying");
            require(NpcAnimationClip(entity, AreaFallenPoses.FallDown) is { Frames: > 2 } && dying.Count > 2,
                $"the dead visitor is drawn with its dying ART: {dying.Count} frames, clip {NpcAnimationClip(entity, AreaFallenPoses.FallDown)}");
            // ARC-WORLD-5729: the group bound again no longer holds the dead visitor; its body is still drawn where it died and a press on it targets its list. Shown as new (a load, the map entered again) it lies at once.
            var died = session.QueryMapChange(new(CurrentAreaMap), AreaCompanionPlacement.Key(entity)) is { } value ? AreaCompanionPlacement.Decode(value)?.World : null;
            var lampSize = CarriedLightSize.None;
            foreach (var asNew in new[] { false, true })
            {
                if (asNew) { _lyingShows.Clear(); _lyingBaseline = null; _fallenStamp = null; }
                BindAreaCompanions();
                await Settle();
                await Shot(asNew ? "held" : "dead");
                require(_areaCompanions?.Companions.Any(c => c.Entity == entity) != true, "the group bound again does not hold the dead visitor");
                CheckVisitorKillNumberSmoke(entity, killed, died, require);
                require(_fallenBodies.TryGetValue(key, out var lying) && died is { } at && (lying.MapX, lying.MapY) == (at.X, at.Y) && _canvas!.AreaVisibleCommands.Any(c => c.Identity == key),
                    $"the dead visitor's body is drawn on the cell it died on (shown as new: {asNew})");
                require(AreaInventoryTargetOf(key) is { Kind: AreaInventoryTargetKind.DeadNpc } target && target.Entity == entity, "a press on the body targets its list");
                lampSize = await CheckFallenLightSmokeAsync(entity, died!.Value, null, asNew ? "held" : "dead", require);
            }
            require(session.LootItem(session.Version, entity, lamp, _ => SessionInsertVerdict.Accepted, AreaEvents.ItemScriptHost).Failure == GameSessionFailure.None, "the lamp is taken from the body");
            await Settle();
            if (lampSize != CarriedLightSize.None) await CheckFallenLightSmokeAsync(entity, died!.Value, lampSize, "looted", require);
            // The click on the body is the hero's walk to where it lies and then its loot window; a cast's pick finds it there.
            require(SpellCasterNow() is not null && _spellCastMap?.IdOf(key) == entity && _spellCastMap.Object(entity)?.Location == AreaSpellCastMap.Location(died!.Value), "a cast finds the body where it lies");
            _worldFocused = true;
            var grid = (AreaGridSession)_worldActor.Session!;
            AreaSmokePlace(new AreaMapRuntime(area.Snapshot, grid.Snapshot, grid.Chart), grid.State.CommittedCell);
            SyncAreaCombatBodies();
            _canvas!.SetAreaMovingBodies(AreaMovingCommands());
            var point = await HoverPointAsync(this, _fallenBodies[key]);
            require(point is { } seen && AreaObjectAtScreen(seen) == key, "the body is picked where it is drawn");
            // ARC-INPUT-1937: the kill brought the hero into a fight, where a press without Alt goes through a corpse; out of combat mode Alt would pull the body (ARC-INPUT-1946), so it is held only there.
            var fighting = session.QueryCombatMode(SessionCombatant.Hero);
            _UnhandledInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = point!.Value, GlobalPosition = point.Value, AltPressed = fighting });
            require(_inventoryStatus.Contains("goal 81 started", StringComparison.Ordinal), "the click on the body is the loot: " + _inventoryStatus);
            for (var frame = 0; frame < 100 && !InventoryOpen; frame++) AreaSmokeFrame();
            require(InventoryOpen && _inventoryPanel!.Holder == entity, $"the loot window opened on the body: {_inventoryStatus} {_lastContainerOpen?.Outcome}");
            EndInventory();
            GD.Print($"ARC-WORLD-5729 native-smoke visitor-body PASS visitor={entity} map={CurrentAreaMap} cell={died} items={_inventoryHost!.View(session, null, CurrentAreaMap, entity).Loot.Count}");
            GD.Print($"ARC-COMBAT-5673 native-smoke visitor-stun PASS visitor={entity} map={CurrentAreaMap} home={companion.Template.Home.RuntimeMap} stunFrames={stunned.Count} dyingFrames={dying.Count}");
        }
        finally
        {
            if (_hud is not null) _hud.Visible = hudWas;
            _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
            _aiForSmoke = aiBefore; _worldFocused = focused;
            if (!aiBefore) { RetireAiHost(); _aiHostStamp = null; }
        }
    }

    // ARC-UI-2241 (TB29): a dialog line over the carried companion (a visitor of another home map) draws over it: the companion has a cell on the shown map, from the group that holds its body.
    private void CheckVisitorBubbleSmoke(string entity, Action<bool, string> require)
    {
        if (_floaters is not { } layer) { GD.Print("ARC-UI-2241 native-smoke visitor-bubble NONE (no floater layer)"); return; }
        _floaterCells.Remove(entity);
        var cell = FloaterCell(entity);
        require(_areaCompanions is { } held && held.Map.RuntimeMap == CurrentAreaMap && held.Companions.FirstOrDefault(c => c.Entity == entity) is { } body
            && cell == held.WorldCell(body.Speaker), "the cell is the companion group's live cell, not a kept one");
        require(cell is not null && FloaterAnchor(entity) is not null, "the carried companion has a cell and a screen point on the shown map");
        layer.Bubbles.Clear();
        require(Bubble(entity, "Carried speaker", dialogLine: true, persistent: true), "a dialog line bubble over the carried companion");
        require(layer.LayOutBubbles().Any(b => b.Owner == entity), "the bubble is laid out, so it is drawn over the carried companion");
        layer.Bubbles.Clear(); _floaterCells.Remove(entity);
        GD.Print($"ARC-UI-2241 native-smoke visitor-bubble PASS visitor={entity} map={CurrentAreaMap} cell={cell!.Value.X},{cell.Value.Y}");
    }

    // The number of the step that killed the visitor is floated after the group was built again without it (the frame's order): it stands over the body, in a follower's yellow. (ARC-UI-5915.)
    private void CheckVisitorKillNumberSmoke(string entity, SessionLifeResult killed, CellCoord? died, Action<bool, string> require)
    {
        var layer = FloaterLayer();
        var caster = SpellCasterNow();
        require(caster is not null, "the cast host exists for the visitor's number");
        var level = _gameSettings.Floats;
        try
        {
            _gameSettings = _gameSettings with { Floats = FloaterRules.Numbers };
            layer.Field.Clear(); _floaterCells.Remove(entity);
            caster!.TakeDamageSteps();
            caster.KeepOwnStep(entity, killed with { Outcome = killed.Outcome! with { StepDamage = 3 } }, fromScript: false);
            TickCasterDamage();
            var lines = layer.Field.Lines(entity);
            require(lines.Count == 1 && lines[0].Color == FloaterColor.Yellow, "the number that killed the visitor in yellow: " + string.Join("|", lines.Select(l => $"{l.Color}:{l.Text}")));
            require(died is { } at && FloaterCell(entity) == (at.X, at.Y) && FloaterAnchor(entity) is not null && !FloaterOwnerGone(entity), $"the number stands over the body: {FloaterCell(entity)} died={died}");
            GD.Print($"ARC-UI-5915 native-smoke visitor-kill-number PASS visitor={entity} cell={died} line={lines[0].Text}");
        }
        finally { _gameSettings = _gameSettings with { Floats = level }; layer.Field.Clear(); _floaterCells.Remove(entity); }
    }

    // ARC-WORLD-3118 native observation (inside the follower-home stage, while the companion the carry brought is still the hero's follower): the visitor's
    // barter model (the dialog's trade and the portrait's Inventory open the same one) opens its window although the shown map's seed does not list it; the
    // session finds it on its home map's seed (QueryNpcHolder), where a lookup by the shown map alone ended in UnknownHolder.
    private void CheckVisitorBarterSmoke(string entity, GameSessionOwner session, Action<bool, string> require)
    {
        if (_conversationHost is not { } host) { GD.Print("ARC-WORLD-3118 native-smoke visitor-barter NONE (no talk host)"); return; }
        AdoptBarterData();
        if (_barterData is not { Data: not null }) { GD.Print($"ARC-WORLD-3118 native-smoke visitor-barter NONE (no barter data: {_barterData?.Status})"); return; }
        AdmitCompanionSpeakers();
        var index = host.Speakers.ToList().FindIndex(speaker => AreaConversationState.EntityId(speaker.Row) == entity);
        if (index < 0) { GD.Print("ARC-WORLD-3118 native-smoke visitor-barter NONE (the visitor is not a speaker of the shown host)"); return; }
        var holder = session.QueryNpcHolder(entity);
        require(holder is { } listed && listed.Map.RuntimeMap != CurrentAreaMap, $"the session lists the visitor on its home map, not on map {CurrentAreaMap}: {holder?.Map.RuntimeMap.ToString() ?? "no holder"}");
        var (barter, refusal) = BarterModel(host, entity, index, substitute: true, "ARC-WORLD-3118 visitor barter");
        require(barter is not null, "the visitor's barter model: " + refusal);
        OpenBarterWindow(barter!);
        require(BarterOpen, "the barter window opened for the visitor: " + _barterStatus);
        var view = barter!.View();
        var kept = holder!.Value.Holder.Items.Count(item => !item.Facts.Worn && item.Facts.Kind.Type != SessionItemType.Gold);
        require(view.Wares.Count <= kept && (kept == 0 || view.Wares.Count > 0), $"the window shows the visitor's own list: {view.Wares.Count} wares of {kept}");
        GD.Print("ARC-WORLD-3118 native-smoke visitor-barter PASS " + System.Text.Json.JsonSerializer.Serialize(new { Visitor = entity, Shown = CurrentAreaMap, Home = holder.Value.Map.RuntimeMap, Wares = view.Wares.Count, Listed = kept }));
        CloseBarterByPlayer();
    }
}
