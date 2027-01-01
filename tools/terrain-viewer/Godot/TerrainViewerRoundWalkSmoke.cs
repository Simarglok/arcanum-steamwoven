using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.Simulation.Party;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // Native observation (part of the ai-follower stage): a follower on its way behind the hero when a turn-based round begins ends the step under way and stands while another has the turn; the drawn body ran on the spot
    // before. By a foe in sight and the hero's attack (Steamwoven), the hero's own switch and a foe's blow (Original), in ordinary and fast turns; after the fight the follower walks again.
    // ARC_ROUND_WALK_CAPTURE (a path prefix) saves four views of the first case; they stay local.
    private async Task RunRoundWalkSmokeAsync(TerrainLoadResult? mapMode = null)
    {
        if (_areaSession is not { } session || session.QueryHero() is null || _combatHost is not { } combat || _readyArea is null || _conversationHost is not { PartyWired: true }) return;
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("round-walk smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_ROUND_WALK_SMOKE_FAILED");
        }
        var map = mapMode is { Area: { } loaded, AreaStepSnapshot: { } mapSteps } ? new AreaMapRuntime(loaded.Snapshot, mapSteps, loaded.Plan.Chart) : _areaTransitions!.Current;
        var template = _companionTemplates.FirstOrDefault(t => t.Home.RuntimeMap == CurrentAreaMap && !SpeakerDead(t.Speaker) && session.QueryCompanion(t.Entity).Standing == CompanionStanding.Free
            && combat.Fields(CurrentAreaMap, t.Entity) is { Critter: { } speaker } fields && AreaAiHost.CanHealAndFight(fields.Object.Flags, speaker.Flags, speaker.Flags2));
        if (template is null) { GD.Print($"round-walk native-smoke NO-FOLLOWER map={map.RuntimeMap}"); return; }
        var follower = template.Entity;
        var inventory = _inventoryHost!.Maps.Single(m => m.RuntimeMap == map.RuntimeMap);
        // A foe with no spells and no mage near (field 41, the ranks of the 16 colleges): a mage holds the follower with a spell at once.
        static bool Casts(AreaObjectRecord row) => row.EffectiveFields.FirstOrDefault(f => f.Slot == 41)?.Elements is { } ranks && ranks.Any(e => e.Key < 16 && e.Words.Any(rank => rank != 0));
        var npcs = session.QueryMapInventory(new(map.RuntimeMap))!.Holders
            .Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && h.Entity != follower && session.QueryCompanion(h.Entity).Standing == CompanionStanding.Free)
            .Select(h => (h.Entity, Row: inventory.Row(h.Entity), combat.Build(session, map.RuntimeMap, h.Entity).Combat))
            .Where(h => h.Combat is not null && AreaUseScriptHost.LoadedSlot(h.Row, Arcanum.Scripting.Scr.ScrPoint.Heartbeat)?.Script is not (>= 1781 and <= 1792))
            .OrderBy(h => h.Combat!.Monstrous ? 0 : 1).ThenBy(h => LifeRules.MaxHitPoints(h.Combat!.Facts, 0)).ThenBy(h => h.Entity, StringComparer.Ordinal).ToArray();
        var (settings, setting, simulatedFocus, focused, testTime, hudWas) = (_gameSettings, _turnBasedSetting, _worldFocusSimulationForSelfTest, _worldFocused, _worldTestTime, _hud?.Visible ?? false);
        var rules = session.Rules.Mode;
        var heroBefore = session.QueryHeroLife()!.Record.State;
        var capture = System.Environment.GetEnvironmentVariable("ARC_ROUND_WALK_CAPTURE");
        var routes = new AreaRouteSource(map.Steps, map.Chart);
        var hostMs = 60_000_000L;
        string? foe = null;
        var lives = new HashSet<SessionLifeTarget>();
        AreaCompanion Follower() => _areaCompanions!.Companions.Single(c => c.Entity == follower);
        CellCoord HeroCell() => ((AreaGridSession)_worldActor.Session!).State.CommittedCell;
        long Behind() => FollowDistanceRules.Distance(Follower().Grid.State.CommittedCell, HeroCell());
        AreaEntryIdentity Drawn() => AreaMovingCommands()!.First(c => c.Identity == template.Key).Frame.Entry;
        bool Walking() => Follower().Grid.State.Phase != MovementPhase.Settled;
        void Frame()
        {
            _areaSmokeTime++;
            TickAreaClock(hostMs += 50);
            WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .05, true, SimulationTime.At(_areaSmokeTime, 20));
        }
        void Calm()
        {
            if (session.QueryCombatRound() is not null) session.EndCombatRound(session.Version);
            CancelAreaAttack(null);
            if (HeroInCombatMode) session.SetCombatMode(session.Version, SessionCombatant.Hero, false, SessionCombatModeContext.RealTime);
            foreach (var npc in new[] { follower, foe }.OfType<string>())
                if (session.QueryCombatMode(SessionCombatant.Critter(npc))) session.SetCombatMode(session.Version, SessionCombatant.Critter(npc), false, SessionCombatModeContext.RealTime);
            CalmNpcsForSmoke(session, npcs.Select(n => n.Entity).Append(follower));
            RestoreHeroForSmoke(session, heroBefore);
            foreach (var life in lives.Append(combat.Build(session, map.RuntimeMap, follower).Combat!.Target))
                session.Heal(session.Version, life, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
        }
        // The follower on a cell from which a way of 8 to 12 cells leads to the hero.
        void SendBack()
        {
            var seen = new HashSet<CellCoord> { HeroCell() }; var queue = new Queue<CellCoord>(seen);
            while (queue.TryDequeue(out var from) && seen.Count < 20000)
                foreach (var direction in Enum.GetValues<NeighborDirection>())
                {
                    var next = RoutePlanner.Neighbor(from, direction);
                    if (seen.Contains(next) || !routes.Contains(next) || routes.Assess(from, direction) != RouteStepVerdict.Open) continue;
                    seen.Add(next); queue.Enqueue(next);
                    if (FollowDistanceRules.Distance(next, HeroCell()) >= 9 && _areaCompanions!.JumpTo(follower, next)) return;
                }
            Require(false, "no way of nine cells leads to the hero");
        }
        void Rescale() { _areaSmokeTime *= 20; _worldTestTime = SimulationTime.At(_areaSmokeTime, 20); }
        _worldFocusSimulationForSelfTest = true; _aiForSmoke = true;
        var joined = false;
        try
        {
            _worldFocused = true; SelectSimulatedPadForSelfTest();
            Require(session.ForceJoinParty(session.Version, follower).Disposition != GameSessionDisposition.Rejected, "the speaker joined");
            joined = true;
            AreaSmokePlace(map, AreaSmokeStandable(map, template.HomeOrigin, 1));
            Calm(); ForgetNpcPlacesForSmoke(session, map.RuntimeMap); TickAreaClock(hostMs);
            Require(AreaAiHostNow() is not null, "the AI host is built");
            var lines = new List<string>();
            // Every case is looked at; each failed one has printed its line.
            var failed = new List<string>();
            foreach (var (by, fast, how) in new[] { (RuleMode.Steamwoven, false, "sight"), (RuleMode.Steamwoven, false, "switch"), (RuleMode.Steamwoven, false, "alarm"), (RuleMode.Steamwoven, true, "sight"), (RuleMode.Original, false, "blow"), (RuleMode.Original, true, "switch") })
            {
                var look = $"{by} {(fast ? "fast" : "ordinary")} {how}";
                try
                {
                    Calm();
                    Require(session.SelectRules(by) != GameSessionDisposition.Rejected, look + ": the rules are chosen");
                    _gameSettings = _gameSettings with { FastTurnBased = fast }; _turnBasedSetting = false;
                    // The hero some cells from a foe in his sight that the follower fights, an animal first.
                    var host = AreaAiHostNow()!;
                    CellCoord? stand = null;
                    foreach (var npc in npcs.Where(n => !Casts(n.Row)))
                    {
                        if (host.Tile(npc.Entity) is not { } live || !host.Active(npc.Entity) || HostilityRules.Upset(host, follower, npc.Entity, AiSchedulerRules.Pc, session.Rules.Combat) != UpsetReason.None) continue;
                        if (npcs.Any(n => Casts(n.Row) && host.Tile(n.Entity) is { } mage && FollowDistanceRules.Distance(mage, live) <= 20)) continue;
                        var lair = map.Chart.ToChart(new(live.X, live.Y));
                        foreach (var (dx, dy) in new[] { (4, 0), (-4, 0), (0, 4), (0, -4), (3, 3), (-3, -3) })
                        {
                            if (!map.Chart.Contains(new(lair.X + dx, lair.Y + dy))) continue;
                            CellCoord cell;
                            try { cell = AreaSmokeStandable(map, new(lair.X + dx, lair.Y + dy), 1); } catch (InvalidOperationException) { continue; }
                            AreaSmokePlace(map, cell);
                            host = AreaAiHostNow()!;
                            if (host.SeeToward(AiSchedulerRules.Pc, npc.Entity).Excess != 0) continue;
                            (foe, stand) = (npc.Entity, cell); lives.Add(npc.Combat!.Target);
                            break;
                        }
                        if (stand is not null) break;
                    }
                    if (stand is null) { GD.Print($"round-walk native-smoke NO-TARGET map={map.RuntimeMap} {look}"); return; }
                    Rescale();
                    _camera!.ResetWorld(WorldAnchor, WorldViewport, 1); PublishWorldSelection();
                    // The arts his body is drawn with on the way: none of them may be drawn while he stands.
                    var walkArts = new HashSet<AreaEntryIdentity>();
                    // The round may begin just as he ends a step: then the case is set up again a frame later in his step.
                    var caught = false; var firstTurns = new List<string>();
                    for (var attempt = 0; attempt < 6 && !caught; attempt++)
                    {
                        if (attempt > 0) { Calm(); _turnBasedSetting = false; }
                        SendBack();
                        // A beast beside the cell he is sent back to may take him into a fight before he walks: peace is made and he is sent back again.
                        for (var i = 0; i < 100 && !Walking(); i++) { if (session.QueryCombatMode(SessionCombatant.Critter(follower))) { Calm(); SendBack(); } Frame(); }
                        for (var i = 0; i < 3 + attempt; i++) { Frame(); if (Walking()) walkArts.Add(Drawn()); }
                        Require(Walking() && session.QueryCombatRound() is null, $"{look}: the follower is on its way: {_areaCompanions!.Status()}");
                        Require(walkArts.Count > 0, look + ": his walk is drawn");
                        // A foe of the case before may have struck the hero in real time meanwhile: nobody fights when the case begins, and the host sees it for a frame.
                        Calm(); Frame();
                        // A blow begun in that frame put the hero into combat mode in real time, where no foe begins a round any more: peace is made again.
                        for (var i = 0; i < 20 && HeroInCombatMode; i++) { Calm(); Frame(); }
                        Require(!HeroInCombatMode, look + ": the hero is out of combat mode before the round");
                        _turnBasedSetting = true;
                        if (how == "switch") ToggleCombatMode();
                        // By sight or with a blow the foe goes over by itself and no follower knows of it yet; the alarm (the hero's attack) sets the followers on it first, so the AI host holds them when the round begins.
                        else if (how is "sight" or "blow")
                            Require(session.SetDangerState(session.Version, new SessionDangerRequest
                            {
                                Entity = foe!, State = DangerState.CombatFocus, Target = SessionCombatant.Hero,
                                Reaction = new SessionDangerReaction(new(50, CharacterRace.Human, false, false), new(CharacterRace.Human, 0, 0, [], [], [], false), 0),
                            }).Failure == GameSessionFailure.None, look + ": the foe goes over to the fight");
                        else host.HeroAttacked(foe!);
                        for (var i = 0; i < 1200 && session.QueryCombatRound() is null; i++)
                        {
                            // The foe of the Original comes up in real time: the follower is sent back until its blow falls.
                            if (how == "blow" && !Walking() && Behind() <= FollowDistanceRules.StartDistance) SendBack();
                            Frame();
                        }
                        Require(session.QueryCombatRound() is not null, $"{look}: the round began (hero at {session.QueryActor().Cell}, foe at {host.Tile(foe!)}, {session.QueryDanger(foe!)}): {host.TraceOf(foe!)?.Perform} {host.TraceOf(foe!)?.Step}");
                        firstTurns.Add(session.QueryCombatRound()!.Actor is { IsHero: true } ? "hero" : session.QueryCombatRound()!.Actor.Entity == follower ? "follower" : session.QueryCombatRound()!.Actor.Entity == foe ? "foe" : "other");
                        // Another foe's blow on the follower may begin the round before the sight does: the hero then has its first turn (0x4B3F50), and that is not this case.
                        caught = Walking() && (fast || how != "sight" || firstTurns[^1] is "foe" or "other");
                        if (how is "blow" or "alarm") break;
                    }
                    // A follower the alarm or the fight in real time already took up may have ended his step just then.
                    Require(caught || how is "blow" or "alarm", look + ": the round caught the follower in a step, by sight in a foe's turn");
                    if (capture is { Length: > 0 } && lines.Count + failed.Count == 0)
                    {
                        var body = AreaMovingCommands()!.First(c => c.Identity == template.Key).Destination;
                        _camera.ResetWorld(new GamepadLab.Core.Vec2(body.X + body.Width / 2d, body.Y + body.Height / 2d), WorldViewport, 2);
                    }
                    int others = 0, foes = 0, standing = 0, foeStanding = 0, shots = 0, spot = 0, drawnWalking = 0;
                    // frames: the counted turns of the others; only a wanted view waits, for its drawing
                    for (var i = 0; i < 400 && standing < 60 && session.QueryCombatRound() is { } round; i++)
                    {
                        if (round.Actor.Entity == follower) { others = 0; Frame(); continue; }
                        var (stood, at) = (!Walking(), Follower().Grid.State.Anchor);
                        Frame();
                        if (session.QueryCombatRound()?.Actor.Entity == follower) continue;
                        others++;
                        var foesTurn = !round.Actor.IsHero;
                        if (foesTurn) foes++;
                        if (!stood && Walking() && Follower().Grid.State.Anchor == at) { spot++; if (walkArts.Contains(Drawn())) drawnWalking++; }
                        if (stood && !Walking())
                        {
                            standing++; if (foesTurn) foeStanding++;
                            Require(!walkArts.Contains(Drawn()), $"{look}: the standing follower is drawn with his walk art {Drawn()} in the turn of {round.Actor}");
                        }
                        if (capture is { Length: > 0 } && lines.Count + failed.Count == 0 && (i is 20 or 23 or 26 or 29))
                        {
                            if (_hud is not null) _hud.Visible = false;
                            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw); await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                            using var image = GetViewport().GetTexture().GetImage();
                            GD.Print($"round-walk view {shots} frame {i} turn of {round.Actor}");
                            Require(image.SavePng($"{capture}-{shots++}.png") == Error.Ok, "the view was saved");
                            if (_hud is not null) _hud.Visible = hudWas;
                        }
                    }
                    Require(spot == 0, $"{look}: the follower is in a step and does not move for {spot} frames, {drawnWalking} of them drawn with his walk art, of the others' turns ({foes} in a foe's): {_areaCompanions!.Status()}");
                    // The foe that came into sight has the first turn; a fast one is over within a frame.
                    Require(standing > 0 && (fast || how != "sight" || foeStanding > 0), $"{look}: the follower stood in another's turn: {standing} frames, {foeStanding} of {foes} in a foe's");
                    Calm(); _turnBasedSetting = false;
                    if (Behind() <= FollowDistanceRules.StartDistance) SendBack();
                    for (var i = 0; i < 600 && Behind() > FollowDistanceRules.StartDistance; i++) Frame();
                    Require(Behind() <= FollowDistanceRules.StartDistance, $"{look}: after the fight the follower walks again: {_areaCompanions!.Status()}");
                    lines.Add($"{look} caught={caught} first={string.Join(',', firstTurns)} standing={standing} foeTurn={foeStanding}/{foes}");
                }
                catch (InvalidOperationException) { failed.Add(look); }
            }
            Require(failed.Count == 0, "cases " + string.Join(", ", failed));
            GD.Print($"round-walk native-smoke PASS map={map.RuntimeMap} follower={template.Speaker.Row.PrototypeNumber} cases: {string.Join("; ", lines)}");
        }
        finally
        {
            Calm();
            session.SelectRules(rules);
            (_gameSettings, _turnBasedSetting) = (settings, setting);
            if (_hud is not null) _hud.Visible = hudWas;
            _aiForSmoke = false; RetireAiHost(); _aiHostStamp = null;
            if (joined) session.LeaveParty(session.Version, follower, new PartyLeave(Force: true));
            _areaSmokeTime = (_areaSmokeTime + 19) / 20;
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus;
            _worldFocused = focused; RestoreWorldTestTime(testTime);
            BindAreaCompanions(); PublishWorldSelection();
        }
    }
}
