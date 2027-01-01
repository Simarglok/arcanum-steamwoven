using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // Part of the stage "transfer": the place changes in the frame a companion's cast began, by an exit to another map, the exit back, a window move and the world map's landing, and once more by a landing with an effect
    // of its own (what an item or a hit adds) on the hero. In the first landing the casting companion has such an effect too. Each new scene is published without a part of the scene before it, whose frames went with that scene. A change of place ends the cast and its magic run with it (ledger ES10, ES11); a window move, which the original does not have, lets the cast play
    // to its end; the effect goes on through both.
    private async Task RunCastingCompanionMovesSmokeAsync()
    {
        const string Name = "ARC-WORLD-6380 native-smoke casting-companion ";
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-WORLD-6380 casting-companion smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_CASTING_COMPANION_SMOKE_FAILED");
        }
        if (_areaSession is not { } session || session.QueryHero() is null || _mapWindowCentre is null) { GD.Print(Name + "NONE (needs --hero and a window of the main map)"); return; }
        if (_smokeCompanion is null || _areaCompanions?.Companions.Any(c => c.Entity == _smokeCompanion) != true) await RunAreaMapCompanionSmokeAsync(quick: true);
        if (_smokeCompanion is not { } entity || _areaCompanions?.Companions.Any(c => c.Entity == entity) != true) { GD.Print(Name + "NONE (no companion joined on this map)"); return; }
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime; var streams = _mapStreamSmokeActive;
        _worldFocusSimulationForSelfTest = true; _worldFocused = true; SelectSimulatedPadForSelfTest(); _aiForSmoke = true;
        var legs = new List<object>(); Began began = null!; var released = false;
        try
        {
            var home = CurrentAreaMap;
            for (long until = 0; _worldMapData is null && SmokeWaiting(ref until);) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); AdoptWorldMapData(); }
            Require(_worldMapData is { Status: AreaWorldMapDataStatus.Ready, Data: not null }, "the world map's data is read");
            // The landing puts the hero back on the cell it stands on, so what the old scene drew is in the new one's view.
            async Task LandAsync(string leg, bool cast, bool effect = false)
            {
                await CastBeganAsync(leg, cast, effect);
                var at = HeroWorldCell()!.Value;
                LandWorldMap(new(at.X, at.Y), "casting companion smoke");
                Require(_mapHandoff is not null, leg + ": the landing started the load: " + _worldMapStatus);
                await ArrivedAsync(leg);
            }
            await LandAsync("landing", cast: true, effect: true);
            await LandAsync("landing-effect", cast: false);
            if (await UseMapExitAsync(site => site.DestinationRuntime != home, async () => await CastBeganAsync("exit-out", cast: true)) is not null)
            {
                await ArrivedAsync("exit-out");
                Require(await UseMapExitAsync(site => site.DestinationRuntime == home, async () => await CastBeganAsync("exit-back", cast: true)) is not null, "the exit back is used");
                await ArrivedAsync("exit-back");
            }
            else Require(false, "the window has a usable exit to another map");
            // The window moves once the hero stands past the margin of the centre sector; the load runs while the cast begins, and no smoke frame passes between them.
            {
                var grid = (AreaGridSession)_worldActor.Session!; var centre = _mapWindowCentre!.Value; var moves = _mapWindowMoves;
                var far = SmokeReachable(grid).Order.Where(c => Beyond(centre, grid.Chart.ToWorld(c)) >= StreamMargin + 1).Select(c => (CellCoord?)c).FirstOrDefault();
                Require(far is not null, "a cell past the window's margin is reachable");
                AreaSmokePlace(new AreaMapRuntime(_readyArea!.Snapshot, grid.Snapshot, grid.Chart), far!.Value);
                _mapStreamSmokeActive = true;
                AreaSmokeFrame();
                Require(MapStreamInFlight, "the window move began: " + _mapStreamStatus);
                // The hero was put more than 30 tiles away: the pass of a follower that far ends a cast that has not begun to play and stands him on the hero's tile (ledger CL7), when it falls due in the tick of the cast. He stands there already.
                Require(_areaCompanions!.JumpTo(entity, far!.Value) && ((AreaGridSession)_worldActor.Session!).State.CommittedCell == far.Value, "the companion stands by the hero before the window moves");
                await CastBeganAsync("window-move", cast: true);
                for (long until = 0; MapStreamInFlight && SmokeWaiting(ref until, 180_000);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                _mapStreamSmokeActive = streams;
                Require(_mapWindowMoves == moves + 1, "the window moved: " + _mapStreamStatus);
                await ArrivedAsync("window-move", castGoesOn: true);
            }
            GD.Print("ARC-WORLD-6380 native-smoke casting-companion PASS " + System.Text.Json.JsonSerializer.Serialize(new { Entity = entity, Legs = legs }));

            // A cast of the companion (or an eye candy of its own on the hero), stepped until its first part is drawn; no world frame passes, so a change of place asked for stays asked for.
            async Task CastBeganAsync(string leg, bool cast, bool effect = false)
            {
                for (long until = 0; (AreaAiHostNow() is null || SpellCasterNow() is null || EyeCandyTable is null || ExtraArt() is null) && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                Require(AreaAiHostNow() is not null && SpellCasterNow() is not null, leg + ": the AI host and the cast host are built");
                var host = AreaAiHostNow()!;
                CalmNpcsForSmoke(session, (session.QueryMapInventory(new(CurrentAreaMap))?.Holders ?? []).Where(h => h.Kind == SessionHolderKind.Npc && h.Entity != entity).Select(h => h.Entity));
                // Minor Healing first, the spell of the report; a caster that needs no healing refuses it, and the next one it takes does.
                var spells = Enumerable.Range(0, Arcanum.Simulation.Magic.SpellBookRules.Spells).OrderBy(n => n == 60 ? 0 : 1)
                    .Where(n => EyeCandyTable!.Entry(n, Arcanum.Data.Magic.SpellEyeCandyTable.Cast) is { Art: not null });
                var entry = -1; var answer = "an effect of its own";
                foreach (var spell in spells)
                {
                    entry = Arcanum.Simulation.Magic.SpellEyeCandyRules.EntryIndex(spell, Arcanum.Data.Magic.SpellEyeCandyTable.Cast);
                    if (!cast) { EyeCandyHostNow()!.Play(SessionSpellCaster.Hero, entry, 0, -1, null, -1); break; }
                    answer = host.ScriptCast(entity, entity, spell, free: true, unresistable: true);
                    if (answer.StartsWith("cast,", StringComparison.Ordinal)) { answer += ", spell " + spell; break; }
                }
                bool Its(ShownOverlay s) => s.Owner == (cast ? entity : SessionSpellCaster.Hero) && s.Eye.Entry == entry && (s.Goal == GoalType.AttemptSpell) == cast;
                // frames: the clock steps until the cast's play begins and its part is drawn
                for (var i = 0; i < 60; i++)
                {
                    TickAreaClock(_talkSmokeHostMs += 50); ProcessAreaEyeCandy();
                    if (ShownEyeCandyHost?.Shown().Where(Its).Select(s => (ShownOverlay?)s).FirstOrDefault() is not { } shown || !PartsDrawn(shown.Handle)) continue;
                    began = new(shown.Handle, cast, cast ? session.QueryGoals().RunsOf(entity).First(r => r.Handle == shown.Handle).Top.SpellRun : null, _readyArea!);
                    if (effect)
                    {
                        // The tag tells it from every other eye candy; no frame passes, so it has not begun and plays in the new scene.
                        Require(EyeCandyHostNow()!.Play(entity, entry, 0, OwnEffectTag, null, -1), leg + ": the casting companion has an effect of its own too");
                        began = began with { Effect = session.QueryGoals().RunsOf(entity).First(r => r.Top.EyeCandy?.Tag == OwnEffectTag).Handle };
                    }
                    return;
                }
                var body = _areaCompanions!.Companions.First(c => c.Entity == entity);
                Require(false, $"{leg}: the effect began and was drawn: {answer}; entry {entry}, shown {string.Join(" ", (ShownEyeCandyHost?.Shown() ?? []).Select(s => $"{s.Owner}/{s.Goal}/{s.Eye.Entry}"))}; the companion at {body.Grid.State.CommittedCell} "
                    + $"{body.Grid.State.Phase} rest {_areaCompanions.StepRest(entity)}, held {_areaCompanions.HeldByAi?.Invoke(entity)}, fights {session.QueryCombatMode(SessionCombatant.Critter(entity))}, runs {string.Join(" ", session.QueryGoals().RunsOf(entity).Select(r => $"{r.Top.Goal}@{r.Top.Node}"))}; "
                    + $"{host.TraceOf(entity)?.Cast}; {host.TraceOf(entity)?.Step}");
            }
            bool PartsDrawn(GoalHandle handle) => _eyeCandyBodies.Keys.Any(k => k.ObjectIdSha256.StartsWith($"r{handle.Slot}.{handle.RunId}:", StringComparison.Ordinal));
            async Task ArrivedAsync(string leg, bool castGoesOn = false)
            {
                for (long until = 0; (_mapHandoff is not null || _readyArea is null || ReferenceEquals(_readyArea, began.Area)) && SmokeWaiting(ref until, 180_000);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                Require(_mapHandoff is null && _readyArea is not null && !ReferenceEquals(_readyArea, began.Area) && ReferenceEquals(_areaSession, session), leg + ": the new scene is published with the session carried");
                var frames = AreaFrames();
                Require((AreaMovingCommands() ?? []).All(c => frames.ContainsKey(c.Frame)), leg + ": every moving body has its frame in the new scene");
                Require(_areaCompanions?.Companions.Any(c => c.Entity == entity) == true, leg + ": the companion came along");
                var lives = session.QueryGoals().TryGet(began.Handle, out _);
                Require(lives == (!began.Cast || castGoesOn), $"{leg}: a change of place ends the cast, a window move does not, an effect goes on through both (lives={lives})");
                if (began.Effect is { } own)
                {
                    Require(session.QueryGoals().TryGet(own, out _), leg + ": the effect on the casting companion goes on over the change of place");
                    // frames: the effect begins and is drawn in the new scene
                    var seen = false;
                    for (var i = 0; i < 60 && !seen; i++) { TickAreaClock(_talkSmokeHostMs += 50); ProcessAreaEyeCandy(); seen = PartsDrawn(own); }
                    Require(seen, leg + ": the effect on the casting companion is drawn in the new scene");
                }
                // frames: a cast that goes on is drawn in the new scene and plays to its end
                if (castGoesOn)
                {
                    var drawn = 0;
                    for (var i = 0; i < 200 && session.QueryGoals().TryGet(began.Handle, out _); i++) { TickAreaClock(_talkSmokeHostMs += 50); ProcessAreaEyeCandy(); if (PartsDrawn(began.Handle)) drawn++; }
                    Require(drawn > 0 && !session.QueryGoals().TryGet(began.Handle, out _), $"{leg}: the cast is drawn on and ends (drawn={drawn})");
                    if (began.SpellRun is { } cast) released = session.QuerySpellRuns()[cast] is not { } left || (left.Flags & Arcanum.Simulation.Magic.SpellRunFlags.Processed) != 0;
                    Require(released, leg + ": the spell was released or its run is gone");
                }
                Require(castGoesOn || began.SpellRun is not { } run || session.QuerySpellRuns()[run] is null, leg + ": the cast's magic run ended with it");
                _camera!.ResetWorld(WorldAnchor, WorldViewport, _worldPreferredZoom);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                Require(_canvas!.AreaVisibleCount > 0, leg + ": the new scene is drawn");
                legs.Add(new { Leg = leg, Map = _readyMapName, began.SpellRun, Lives = lives, Effect = began.Effect is not null });
            }
        }
        finally
        {
            _mapStreamSmokeActive = streams;
            _eyeCandyHost?.LoseAll(); ClearEyeCandy("the smoke stage ended");
            _aiForSmoke = false; RetireAiHost(); _aiHostStamp = null;
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused; RestoreWorldTestTime(testTime);
        }
    }

    // What the companion began before the place changed: the run its effect is held by, whether that is its cast, the cast's magic run, and the scene it was drawn in.
    private sealed record Began(GoalHandle Handle, bool Cast, int? SpellRun, AreaLoadResult Area)
    {
        /// <summary>The run of an effect of its own on the casting companion.</summary>
        public GoalHandle? Effect { get; init; }
    }

    private const int OwnEffectTag = 6395;
}
