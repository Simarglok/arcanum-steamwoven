using Arcanum.Data.Area;
using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-DEV-170 (B05, smoke plan SM01) native observation (stage "follower-far", only when named, with --hero and --debug-mode) and ARC-MAGIC-1147 (MT16, FM6, ledger TP6-TP9) stage "teleport-follow" (with --hero, no
    // debug mode), both the drawing half of ARC-DEV-4527: a speaker of the start map joins the hero, the hero's window moves to a far area of the main map (the debug travel's Teleport, or a Teleportation cast's pick on the
    // world map, whose window has no Travel button), and the companion's body and portrait bars are drawn there. The game state (the party, the follow distance, the life, the quick load, the NPC without a dialog)
    // is QuestScenarioCompanionCarryRealDataTests. (Not with `debug-travel` in one list: that stage leaves the hero away from the speakers' map; name it alone.)
    private async Task RunAreaFollowerFarSmokeAsync(bool viaSpell = false)
    {
        var tag = viaSpell ? "ARC-MAGIC-1147 teleport-follow" : "ARC-DEV-170 follower-far";
        void Require(bool value, string why)
        {
            if (value) return;
            GD.Print(tag + " smoke FAIL: " + why);
            throw new InvalidOperationException(viaSpell ? "AREA_TELEPORT_FOLLOW_FAILED" : "AREA_FOLLOWER_FAR_FAILED");
        }
        if (!viaSpell && !DebugMode) { GD.Print("ARC-DEV-170 native-smoke follower-far NONE (the stage needs --debug-mode)"); return; }
        if (_areaSession is null) { GD.Print(tag.Replace(" ", " native-smoke ") + " NONE (no area session)"); return; }
        if (_smokeCompanion is null) await RunAreaMapCompanionSmokeAsync(quick: true);
        if (_smokeCompanion is not { } entity || _areaCompanions?.Companions.Any(c => c.Entity == entity) != true)
        { GD.Print(tag.Replace(" ", " native-smoke ") + " NONE (no companion joined on this map)"); return; }
        for (long until = 0; _worldMapData is null && SmokeWaiting(ref until);) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); AdoptWorldMapData(); }
        Require(_worldMapData is { Status: AreaWorldMapDataStatus.Ready, Data: not null }, "world map data " + _worldMapData?.Status + " " + _worldMapData?.Detail);
        var data = _worldMapData!.Data!;
        var session = _areaSession;
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused;
        _worldFocusSimulationForSelfTest = true; _worldFocused = true;
        try
        {
            var fromMap = _readyArea!.Snapshot.RuntimeMap;
            // The far area, as the debug travel's smoke picks it: the farthest placed area from the actor's sector.
            int target;
            if (!viaSpell)
            {
                InventoryKey(Key.W);
                Require(WorldMapOpen && _worldMap is not null, "W opened the world map: " + _worldMapStatus);
                var map = _worldMap!;
                var here = map.Walkable ? Arcanum.Simulation.Travel.WorldTravelGeometry.Location(map.Position, data.Width) : data.TravelAreas[1].Location;
                target = Enumerable.Range(1, data.TravelAreas.Count - 1).Where(a => data.TravelAreas[a].Location != default)
                    .OrderBy(a => Arcanum.Simulation.Travel.WorldTravelGeometry.Distance(data.TravelAreas[a].Location, here)).Last();
                _worldMapPanel!.TeleportForSelfTest(target);
                Require(!WorldMapOpen && _mapHandoff is not null, "Teleport started the load: " + _worldMapPanel!.MessageForSelfTest());
            }
            else
            {
                // The spell's own path (ARC-MAGIC-038): the cast opens the teleport mode, the pick lands. The farthest area the ban test allows is made known (a pick finds known areas only).
                var cell = ((AreaGridSession)_worldActor.Session!).Chart.ToWorld(((AreaGridSession)_worldActor.Session!).State.CommittedCell);
                var here = new Arcanum.Simulation.Travel.TravelLocation(checked((uint)cell.X), checked((uint)cell.Y));
                var host = NewSpellTeleportHost();
                var caster = SpellCasterNow() ?? throw new InvalidOperationException("AREA_TELEPORT_FOLLOW_NO_CAST_HOST");
                var hero = caster.RunObject(SessionSpellCaster.Hero) ?? throw new InvalidOperationException("AREA_TELEPORT_FOLLOW_NO_HERO");
                target = Enumerable.Range(1, data.TravelAreas.Count - 1).Where(a => data.TravelAreas[a].Location != default
                        && host.Allowed(SessionSpellCaster.Hero, new(unchecked((uint)data.TravelAreas[a].Location.X), unchecked((uint)data.TravelAreas[a].Location.Y))))
                    .OrderBy(a => Arcanum.Simulation.Travel.WorldTravelGeometry.Distance(data.TravelAreas[a].Location, here)).Last();
                Require(session.DiscoverArea(session.Version, target).Disposition != GameSessionDisposition.Rejected, "the target area was made known");
                // ARC_AREA_TELEPORT_CAPTURE=PREFIX saves the ordinary W window (PREFIX-before.png: what the teleport window looked like before this task) and the teleport window (PREFIX-after.png) as readbacks of the viewport, for the owner's side-by-side look; nothing is committed.
                var capture = System.Environment.GetEnvironmentVariable("ARC_AREA_TELEPORT_CAPTURE");
                // Real frames pass here with the stage's simulated focus off (a world frame while the map is open would fault its observation).
                async Task Shot(string name)
                {
                    var simulated = _worldFocusSimulationForSelfTest; var focus = _worldFocused; var bars = _gameBarForSelfTest;
                    // The interface bars are off in an automated run; the picture shows them, and the message window in them, as a player sees them.
                    _worldFocusSimulationForSelfTest = false; _worldFocused = false; _gameBarForSelfTest = true;
                    try
                    {
                        for (var i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                        using var image = GetViewport().GetTexture().GetImage();
                        Require(image.SavePng($"{capture}-{name}.png") == Error.Ok, "the capture is saved");
                    }
                    finally { _worldFocusSimulationForSelfTest = simulated; _worldFocused = focus; _gameBarForSelfTest = bars; }
                }
                if (capture is { Length: > 0 })
                {
                    InventoryKey(Key.W);
                    Require(WorldMapOpen && _teleportMode is null, "W opened the ordinary window for the capture: " + _worldMapStatus);
                    await Shot("before");
                    CloseWorldMapByPlayer();
                    Require(!WorldMapOpen, "the ordinary window closed again");
                }
                var spot = new SpellLocation(checked((uint)cell.X), checked((uint)cell.Y));
                var log = "";
                for (var component = 0; component < 4; component++)
                {
                    var start = caster.Log.Count;
                    caster.Apply(new SpellRun(0, 4, SpellRunAction.Begin, hero, hero, spot, hero, spot, null, SpellRunFlags.Active), component, new(hero, spot));
                    log += string.Join(",", caster.Log.Skip(start).Where(e => e.Kind is SpellCastEventKind.TeleportMap or SpellCastEventKind.Message).Select(e => $"{e.Kind}:{e.Value}"));
                    FlushSpellLog(null);
                }
                Require(log == $"{SpellCastEventKind.TeleportMap}:4" && WorldMapOpen && _teleportMode is { Spell: 4 }, $"the cast opened the world map in its teleport mode: [{log}] {_worldMapStatus}");
                Require(_worldMapPanel is { ArtMode: true }, "the original-look window is up for the Travel check");
                Require(!(_worldMapPanel?.TravelShownForSelfTest() ?? true), "the teleport mode's window has no Travel button (WM62, TP6)");
                if (capture is { Length: > 0 }) await Shot("after");
                // A pick of a known area inside a banned region posts the player's own message 640 to the message window, pays and moves nothing and leaves the map open (WM28, TP4; ARC-MAGIC-5761).
                var banned = Enumerable.Range(1, data.TravelAreas.Count - 1).First(a => data.TravelAreas[a].Location != default
                    && !host.Allowed(SessionSpellCaster.Hero, new(unchecked((uint)data.TravelAreas[a].Location.X), unchecked((uint)data.TravelAreas[a].Location.Y))));
                Require(session.DiscoverArea(session.Version, banned).Disposition != GameSessionDisposition.Rejected, "the banned area was made known");
                var (posts, fatigue) = (_messageLog.Posts, caster.CurrentFatigue(hero));
                Require(TeleportPick(data.TravelAreas[banned].Location) && WorldMapOpen && _mapHandoff is null, "the refused pick leaves the map open");
                if (capture is { Length: > 0 }) await Shot("refused");
                Require(_worldMapArtTask!.Result.TeleportRefused is { } refusal && _messageLog.Posts == posts + 1 && _messageLog.Shown == refusal,
                    $"the refusal posts message 640: posts {posts}->{_messageLog.Posts}, shown length {_messageLog.Shown?.Title.Length}");
                Require(_worldMapPanel!.MessageForSelfTest() is null or "", "the map itself shows no text of ours: " + _worldMapPanel!.MessageForSelfTest());
                Require(caster.CurrentFatigue(hero) == fatigue, "a refused pick pays nothing");
                GD.Print($"ARC-MAGIC-5761 refused teleport checked: area {banned}, message 640 posted");
                Require(TeleportPick(data.TravelAreas[target].Location) && !WorldMapOpen && _mapHandoff is not null, "the pick started the landing: " + _worldMapStatus);
                Require(_teleportsForSelfTest.Any(e => e.StartsWith($"area {target} landing", StringComparison.Ordinal)), "the pick landed on the target area: " + string.Join(";", _teleportsForSelfTest));
            }
            for (long until = 0; (_mapHandoff is not null || !ReferenceEquals(_areaSession, session)) && SmokeWaiting(ref until, 180_000);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(_mapHandoff is null && ReferenceEquals(_areaSession, session), "the far area loaded with the session carried");
            Require(session.QueryActor().Map.RuntimeMap == data.StartRuntime, "the hero is on the main map");
            var there = await FollowerNearHeroAsync(entity, "after the window moved");
            // ARC-DEV-4527: the led NPC, the follow distance, the life values, the fatigue of the cast and the quick load at the far area are headless (QuestScenarioCompanionCarryRealDataTests); here the body and the bars are drawn.
            // ARC-SCRIPT-4864: the companion dies on this window; its body lies where it stood and its click opens its list.
            var dead = await DeadVisitorBodyAsync(entity, session);
            GD.Print((viaSpell ? "ARC-MAGIC-1147 native-smoke teleport-follow PASS " : "ARC-DEV-170 native-smoke follower-far PASS ")
                + System.Text.Json.JsonSerializer.Serialize(new { From = fromMap, Target = target, Entity = entity, AfterMove = there, Dead = dead }));
        }
        finally
        {
            if (WorldMapOpen) EndWorldMap();
            _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused;
        }

        // ARC-SCRIPT-4864 (ledger CW10): the companion of another window dies here; it leaves the group, its fallen body is drawn from its home read at the cell it stood on, and a click on it targets its list.
        // ARC_AREA_DEADVISITOR_CAPTURE=PREFIX saves the window before the death (PREFIX-alive.png), after it with the fall playing (PREFIX-dead.png) and rebuilt as after a load or window move (PREFIX-held.png) for the owner's side-by-side look.
        async Task<object> DeadVisitorBodyAsync(string who, GameSessionOwner owner)
        {
            var companion = _areaCompanions?.Companions.SingleOrDefault(c => c.Entity == who);
            Require(companion is not null, "the group holds the companion before it dies");
            var key = companion!.Key;
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_DEADVISITOR_CAPTURE") is { Length: > 0 } alive)
            {
                using var image = GetViewport().GetTexture().GetImage();
                Require(image.SavePng($"{alive}-alive.png") == Error.Ok, "the capture is saved");
            }
            var cell = ((AreaGridSession)_worldActor.Session!).Chart.ToWorld(companion.Grid.State.CommittedCell);
            // ARC-RENDER-4181: a companion knocked out (still in the group) is drawn in its fall, not as the standing body of its command.
            var knocked = owner.ApplyDamage(owner.Version, SessionLifeTarget.Critter(who, new Arcanum.Simulation.Combat.LifeFacts(), Arcanum.Simulation.Combat.LifeState.Unharmed), new Arcanum.Simulation.Combat.LifeDamage { Fatigue = 1000 });
            Require(knocked.Disposition != GameSessionDisposition.Rejected, "the companion takes the fatigue: " + knocked.Failure);
            BindAreaCompanions();
            SyncAreaCombatBodies();
            var inGroup = _areaCompanions?.Companions.Any(c => c.Entity == who) == true;
            var shownNow = AreaMovingCommands()?.FirstOrDefault(c => c.Identity == key);
            GD.Print($"ARC-RENDER-4181 probe inGroup={inGroup} fallenHas={_fallenBodies.ContainsKey(key)} fallenIsShown={ReferenceEquals(shownNow, _fallenBodies.GetValueOrDefault(key))}");
            _canvas!.SetAreaMovingBodies(AreaMovingCommands());
            for (var frame = 0; frame < 3; frame++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            }
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_DEADVISITOR_CAPTURE") is { Length: > 0 } knockedCapture)
            {
                using var image = GetViewport().GetTexture().GetImage();
                Require(image.SavePng($"{knockedCapture}-knocked.png") == Error.Ok, "the capture is saved");
            }
            Require(inGroup && _fallenBodies.TryGetValue(key, out var knockedBody) && ReferenceEquals(shownNow, knockedBody), "a knocked-out companion is drawn in its fallen pose, not as its standing command");
            // The fall ends where the companion stands: the settled pose is on its live cell and holds; woken, it stands again.
            for (var frame = 0; frame < 150; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_DEADVISITOR_CAPTURE") is { Length: > 0 } settledCapture)
            {
                using var image = GetViewport().GetTexture().GetImage();
                Require(image.SavePng($"{settledCapture}-settled.png") == Error.Ok, "the capture is saved");
            }
            var liveCommand = _areaCompanions!.Commands().First(c => c.Identity == key);
            Require(_fallenBodies.TryGetValue(key, out var settledBody) && settledBody.MapX == liveCommand.MapX && settledBody.MapY == liveCommand.MapY, "the settled lying pose is on the live cell of the companion");
            var wokenResult = owner.Heal(owner.Version, SessionLifeTarget.Critter(who, new Arcanum.Simulation.Combat.LifeFacts(), Arcanum.Simulation.Combat.LifeState.Unharmed), new Arcanum.Simulation.Combat.LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
            Require(wokenResult.Disposition != GameSessionDisposition.Rejected, "the companion is woken: " + wokenResult.Failure);
            SyncAreaCombatBodies();
            Require(!_fallenBodies.ContainsKey(key) && AreaMovingCommands()?.FirstOrDefault(c => c.Identity == key) is not null, "a woken companion is drawn standing again");
            owner.ApplyDamage(owner.Version, SessionLifeTarget.Critter(who, new Arcanum.Simulation.Combat.LifeFacts(), Arcanum.Simulation.Combat.LifeState.Unharmed), new Arcanum.Simulation.Combat.LifeDamage { Fatigue = 1000 });
            companion = _areaCompanions!.Companions.Single(c => c.Entity == who); cell = ((AreaGridSession)_worldActor.Session!).Chart.ToWorld(companion.Grid.State.CommittedCell);
            Require(owner.Kill(owner.Version, SessionLifeTarget.Critter(who, new Arcanum.Simulation.Combat.LifeFacts(), Arcanum.Simulation.Combat.LifeState.Unharmed)).Disposition == GameSessionDisposition.Changed, "the companion was killed");
            // ARC-SCRIPT-4934: no rebuild is called here; the sync after the death builds the group again itself.
            SyncAreaCombatBodies();
            _canvas!.SetAreaMovingBodies(AreaMovingCommands());
            for (var frame = 0; frame < 3; frame++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            }
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_DEADVISITOR_CAPTURE") is { Length: > 0 } capture)
            {
                using var image = GetViewport().GetTexture().GetImage();
                Require(image.SavePng($"{capture}-dead.png") == Error.Ok, "the capture is saved");
            }
            Require(_areaCompanions?.Companions.All(c => c.Entity != who) == true, "the dead companion left the group");
            Require(_fallenBodies.TryGetValue(key, out var body), "the dead companion's body is drawn in a fallen pose");
            Require(AreaInventoryTargetOf(key) is { Kind: AreaInventoryTargetKind.DeadNpc } target && target.Entity == who, "a click on the body targets its list");
            // ARC-SCRIPT-4924 (CW11, CW14): the body lies on the cell it died on and its fall plays, since it died in view; a rebuilt window or a load shows it lying at once (the last frame held, no start time).
            Require(owner.QueryMapChange(new(CurrentAreaMap), AreaCompanionPlacement.Key(who)) is { } recorded && AreaCompanionPlacement.Decode(recorded) is { } placed && placed.World == new CellCoord((int)cell.X, (int)cell.Y),
                "the death cell was recorded for the body");
            var lyingKey = (_readyArea!.Snapshot.RuntimeMap, who);
            Require(_lyingShows.TryGetValue(lyingKey, out var inView) && inView.StartMs is not null, "a death in view plays the fall");
            // A body that appears with no show of its own, for a companion not known alive in the group (it was dead before this scene), lies at once.
            _lyingShows.Remove(lyingKey); _livingBeforeRebind.Clear(); _fallenStamp = null;
            SyncAreaCombatBodies();
            Require(_lyingShows.TryGetValue(lyingKey, out var late) && late.StartMs is null, "a body of a companion dead before the scene lies in its last frame at once");
            // A load or a window move shows the map and session as new: every body held, none falls.
            _lyingShows.Remove(lyingKey); _lyingBaseline = null; _fallenStamp = null;
            BindAreaCompanions();
            SyncAreaCombatBodies();
            Require(_lyingShows.TryGetValue(lyingKey, out var reloaded) && reloaded.StartMs is null, "a body shown after a window move or a load lies in its last frame at once");
            _canvas!.SetAreaMovingBodies(AreaMovingCommands());
            for (var frame = 0; frame < 3; frame++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            }
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_DEADVISITOR_CAPTURE") is { Length: > 0 } held)
            {
                using var image = GetViewport().GetTexture().GetImage();
                Require(image.SavePng($"{held}-held.png") == Error.Ok, "the capture is saved");
            }
            Require(_fallenBodies.ContainsKey(key), "the held body is drawn in its fallen pose");
            var ground = _canvas.AreaVisibleCommands.Any(c => c.Identity == key);
            var decayed = await DecayedVisitorBodyAsync(who, owner, key, new((int)cell.X, (int)cell.Y));
            return new { Cell = cell, Fallen = body!.Frame.Frame, Ground = ground, Decayed = decayed };
        }

        // One game day after the death the body of another window goes and what it held lies on its cell (ledger BD9, R6498-1; ARC-COMBAT-6498).
        async Task<object> DecayedVisitorBodyAsync(string who, GameSessionOwner owner, AreaObjectKey key, CellCoord cell)
        {
            var map = new SessionMapId(CurrentAreaMap);
            Require(_aiHost?.BodyCell(map, who) is null && _inventoryHost?.Map(CurrentAreaMap)?.TryGetRow(who, out _) != true, "neither the AI host nor the shown window's own data holds the body");
            var held = owner.QueryNpcHolder(who)?.Holder.Items.Select(item => item.Entity).ToArray() ?? [];
            Require(held.Length > 0, "the body holds its list");
            Require(owner.QueryBodyDecays().Any(e => e.Entity == who && e.Map == map), "its decay is queued on the shown map");
            Require(owner.JumpClocks(owner.QueryClockSnapshot().Token, 86_400_000L).Disposition == Arcanum.Simulation.Clock.ClockMutationDisposition.Changed, "a game day passes");
            // The day's pass also runs every other event of the day, a few hundred at a time.
            SessionBodyDecayFiring? fired = null;
            for (var pass = 0; pass < 40 && fired is null; pass++) fired = owner.ProcessEvents(AreaEvents).BodyDecays.FirstOrDefault(f => f.Entity == who);
            Require(fired is { Outcome: SessionBodyDecayOutcome.Removed }, "the day's pass removes the body: " + fired?.Outcome);
            Require(AreaUseScriptHost.Destroyed(owner, map.RuntimeMap, who) && owner.QueryBodyDecays().All(e => e.Entity != who), "the body is destroyed and its event gone");
            var view = owner.QueryMapInventory(map)!;
            var lying = view.Ground.Select(g => (g.Item.Entity, g.Cell)).Concat(view.JunkPiles.SelectMany(p => p.Items.Select(i => (i.Entity, p.Cell)))).Where(g => held.Contains(g.Entity)).ToArray();
            Require(lying.Length == fired!.Dropped && lying.Length + fired.Destroyed == held.Length && lying.All(g => g.Cell == cell), $"each item lies on the body's cell once: held {held.Length}, dropped {fired.Dropped}, destroyed {fired.Destroyed}, lying {string.Join(";", lying)}");
            SyncAreaCombatBodies();
            _canvas!.SetAreaMovingBodies(AreaMovingCommands());
            for (var frame = 0; frame < 3; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(!_fallenBodies.ContainsKey(key) && AreaMovingCommands()?.Any(c => c.Identity == key) != true && AreaInventoryTargetOf(key) is null, "the body is neither drawn nor picked");
            return new { fired.Dropped, fired.Destroyed };
        }

        // The companion is bound to the shown map and drawn after ten seconds of frames (a hundred frames of a tenth of a second), with its portrait's bars.
        async Task<object> FollowerNearHeroAsync(string who, string when)
        {
            Require(_areaCompanions?.Companions.Any(c => c.Entity == who) == true, $"the shown map's group holds the companion before any placement {when}: {_areaCompanions?.Status()}");
            // The new grid starts its clock at 0: the hero is placed on its own cell again (the smoke clock restarts) before the frames.
            var grid = (AreaGridSession)_worldActor.Session!;
            AreaSmokePlace(new AreaMapRuntime(_readyArea!.Snapshot, grid.Snapshot, grid.Chart), grid.State.CommittedCell);
            var frames = 0;
            for (; frames < 100 || (_areaCompanions?.Companions.SingleOrDefault(c => c.Entity == who) is not { } c0 || FollowDistanceRules.Distance(c0.Grid.State.CommittedCell, ((AreaGridSession)_worldActor.Session!).State.CommittedCell) > FollowDistanceRules.Range) && frames < 600; frames++) AreaSmokeFrame();
            _camera!.ResetWorld(WorldAnchor, WorldViewport, _worldPreferredZoom);
            PublishWorldSelection();
            for (var frame = 0; frame < 3; frame++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            }
            var companion = _areaCompanions?.Companions.SingleOrDefault(c => c.Entity == who);
            Require(companion is not null, $"the shown map's group holds the companion {when}: {_areaCompanions?.Status()}");
            var hero = ((AreaGridSession)_worldActor.Session!).State.CommittedCell;
            var distance = FollowDistanceRules.Distance(companion!.Grid.State.CommittedCell, hero);
            var world = ((AreaGridSession)_worldActor.Session!).Chart.ToWorld(companion.Grid.State.CommittedCell);
            var drawn = _canvas!.AreaVisibleCommands.Any(c => c.Identity == companion.Key && c.MapX == world.X && c.MapY == world.Y) || _canvas.AreaRoofCovers(companion.Key);
            Require(drawn, $"its body is drawn on {world} {when}");
            // ARC-DEV-337 (B52): the follower's portrait shows its health and fatigue (CH9) after the window move and after the load: the record of a companion
            // of another window of the main map resolves, and the bars are not left at the empty values a first look without them gave.
            RefreshFollowerPortraits();
            Require(_followerPortraits?.EntitiesForSelfTest.Contains(who) == true, $"the companion's portrait is shown {when}");
            var life = CompanionLife(companion);
            Require(life is { Health: > 0, MaxHealth: > 0, MaxFatigue: > 0 }, $"the host has life values for the companion {when}: {life}");
            var bars = _followerPortraits!.BarsForSelfTest(who);
            Require(bars is { } shown && shown.Health == LifeBarRules.PortraitFill(LifeBarRules.Percent(life!.Value.Health, life.Value.MaxHealth), AreaFollowerPortraits.BarWidth)
                && shown.Fatigue == LifeBarRules.PortraitFill(LifeBarRules.Percent(life.Value.Fatigue, life.Value.MaxFatigue), AreaFollowerPortraits.BarWidth)
                && shown.Health > 0, $"the portrait's bars match the life {when}: {bars} for {life}");
            return new { Distance = distance, Frames = frames, At = world, Bars = bars is { } b ? new { b.Health, b.Fatigue } : null };
        }
    }
}
