using Arcanum.Session;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-AI-1313 (VAG2, VA19) native observation (stage "npc-wander", only when named, map mode with --hero, AI on, the altar's window: --sector 1452,1291): the standpoint step starts the wander goal 65 for a wanderer at its
    // standpoint, and the goal draws tiles within four of the tether and walks there (nodes 0x425930, then the walk, goal 7). The altar window's own NPCs hold few wanderers (ARC-AI-1443 census), so the order part gives the first living free NPC the
    // step's start (the host's order, the same starter the step calls) with its own tile as the tether, and watches the run: it is a table run of the NPC (goal 65 at the bottom, its tether and radius), the NPC walks off its tile,
    // every tile it reaches within the run is within four of the tether, and over many cycles (a finished walk starts the next wander, as the step does at the NPC's next tick) it keeps within that radius and reaches several
    // distinct tiles. The dark wander (goal 66) gets the same, with the cell light of the shown map deciding. Numbers only in the output.
    private async Task RunAreaNpcWanderSmokeAsync()
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-AI-1313 npc-wander smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_NPC_WANDER_FAILED");
        }
        if (_areaSession is not { } session || session.QueryHero() is null || _combatHost is null || _readyArea is null)
        { GD.Print($"ARC-AI-1313 native-smoke npc-wander NONE map={_readyMapName} (needs a hero and combat values)"); return; }
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime;
        _worldFocusSimulationForSelfTest = true;
        _aiForSmoke = true;
        try
        {
            _worldFocused = true; SelectSimulatedPadForSelfTest();
            var grid = (AreaGridSession)_worldActor.Session!;
            var map = new AreaMapRuntime(_readyArea.Snapshot, grid.Snapshot, grid.Chart);
            AreaSmokePlace(map, grid.State.CommittedCell);
            var host = AreaAiHostNow();
            if (host is null) { GD.Print("ARC-AI-1313 native-smoke npc-wander NONE (no AI host)"); return; }
            _areaSmokeTime *= 20; _worldTestTime = SimulationTime.At(_areaSmokeTime, 20);
            var hostMs = 33_000_000L;
            TickAreaClock(hostMs);
            void Frames(int count)
            {
                for (var frame = 0; frame < count; frame++)
                {
                    _areaSmokeTime++;
                    TickAreaClock(hostMs += 50);
                    WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .05, true, SimulationTime.At(_areaSmokeTime, 20));
                }
            }
            Frames(40);
            host = AreaAiHostNow()!;
            // ARC-AI-1443: the real wanderers of the window. The standpoint step starts goal 65/66 itself for an NPC row that carries WANDERS/WANDERS_IN_DARK at its standpoint; nothing is ordered here. Watch the window for 400 frames and
            // follow every table run whose bottom is goal 65 or 66 by its handle. A run counts as ended only when that same run is gone and its NPC stands idle (a goal 65/66 run turns into goal 7, the walk, and ends there); a run
            // that another run replaced, or whose bottom became any other goal (a fight, a follow), is dropped, not counted. Each ended run must stand within the radius of its tether. Known limits: a run interrupted and then idle counts as ended, and a goal 7 retarget on the same handle is not told apart (it fails the radius check only when it ends beyond four tiles; a nearer one passes unnoticed). No wanderer in the window is a count of 0, not a failure.
            {
                var seen = new Dictionary<string, (object Handle, GoalType Goal, CellCoord Tether)>(); var worst = 0; var plainEnded = 0; var darkEnded = 0; var started = 0; var dropped = 0;
                for (var frame = 0; frame < 400; frame++)
                {
                    Frames(1);
                    foreach (var npc in host.Scene.Npcs)
                    {
                        var live = host.RunOf(npc.Entity);
                        if (seen.TryGetValue(npc.Entity, out var was))
                        {
                            if (live is null)
                            {
                                seen.Remove(npc.Entity);
                                if (host.Tile(npc.Entity) is not { } at) { dropped++; continue; }
                                worst = Math.Max(worst, AiDistance(at, was.Tether));
                                if (was.Goal == GoalType.Wander) plainEnded++; else darkEnded++;
                            }
                            else if (!Equals(live.Handle, was.Handle) || live.Bottom.Goal != was.Goal && live.Bottom.Goal != GoalType.MoveNearTile)
                            {
                                // dropped (replaced or interrupted); a replacement that is itself a wander is followed from this frame
                                seen.Remove(npc.Entity); dropped++;
                                if (live is { Bottom.Goal: GoalType.Wander or GoalType.WanderSeekDarkness } && live.Bottom.Tile is { } again) { seen[npc.Entity] = (live.Handle, live.Bottom.Goal, again); started++; }
                            }
                        }
                        else if (live is { Bottom.Goal: GoalType.Wander or GoalType.WanderSeekDarkness } && live.Bottom.Tile is { } t) { seen[npc.Entity] = (live.Handle, live.Bottom.Goal, t); started++; }
                    }
                }
                host = AreaAiHostNow()!;
                GD.Print($"ARC-AI-1443 npc-wander real map={_readyMapName} window-npcs={host.Scene.Npcs.Count} runs-started={started} plain-ended={plainEnded} dark-ended={darkEnded} dropped={dropped} still-running={seen.Count} farthest-end={worst}");
                Require(worst <= 4, $"a real wanderer ended a run beyond four tiles of its tether: {worst}");
            }
            // The NPC: the first living free NPC with a tile and no run, nearest the hero is not needed; the order of the Npcs list is the window's.
            var candidates = host.Scene.Npcs.Where(n => !host.RunCompanions.Contains(n.Entity) && !host.Gone(n.Entity) && host.Tile(n.Entity) is not null && host.RunOf(n.Entity) is null && host.Active(n.Entity)).ToArray();
            if (candidates.Length == 0)
            { GD.Print($"ARC-AI-1313 native-smoke npc-wander NONE map={_readyMapName} (no idle free NPC among {host.Scene.Npcs.Count} NPCs of the window)"); return; }
            var results = new List<object>();
            foreach (var dark in new[] { false, true })
            {
                if (dark && candidates.Length < 2) { GD.Print("ARC-AI-1313 npc-wander dark NONE (needs a second idle free NPC)"); break; }
                var entity = candidates[dark ? 1 : 0].Entity;
                for (var settle = 0; settle < 600 && host.RunOf(entity) is not null; settle++) Frames(1);
                var tether = host.Tile(entity)!.Value;
                var goal = dark ? GoalType.WanderSeekDarkness : GoalType.Wander;
                var order = host.OrderWander(entity, tether, dark);
                var run = host.RunOf(entity);
                Require(order.StartsWith("started", StringComparison.Ordinal) && run is not null, $"the wander of {entity} started: {order}");
                Require(run!.Bottom.Goal == goal && run.Bottom.Tile == tether && run.Bottom.Range == 4, $"the run is a table run of goal {(int)goal} tethered to {tether.X},{tether.Y} with radius 4: {run.Bottom.Goal} {run.Bottom.Tile} {run.Bottom.Range}");
                Require(session.QueryGoals().RunsOf(entity).Any(r => r.Handle == run.Handle), "the run is in the session's goal table");
                var tiles = new HashSet<CellCoord> { tether };
                var farthest = 0; var cycles = 0;
                // Many frames: each time the run has ended, the standpoint step's next start (the order again) draws the next tile.
                for (var frame = 0; frame < 6000 && cycles < 12; frame++)
                {
                    Frames(1);
                    if (host.Tile(entity) is not { } at) continue;
                    // Only the tiles where a run has ended count for the radius: a walk of up to four steps may bend around an obstacle on its way.
                    if (host.RunOf(entity) is not null) continue;
                    tiles.Add(at);
                    farthest = Math.Max(farthest, AiDistance(at, tether));
                    cycles++; host.OrderWander(entity, tether, dark);
                }
                GD.Print($"ARC-AI-1313 npc-wander {(dark ? "dark" : "plain")} npc={entity} tether={tether.X},{tether.Y} cycles={cycles} tiles={tiles.Count} farthest={farthest}");
                // The dark wander keeps to tiles not lighter than its own, so on a lit tile with darker neighbours it may stay: only the plain wander must move.
                Require(dark || tiles.Count > 1, $"the wanderer left its tile (tiles {tiles.Count}, order {order})");
                Require(farthest <= 4, $"the wanderer ended every run within four tiles of the tether: {farthest}");
                Require(cycles >= 2 || dark, $"the wander ran in cycles: {cycles}");
                results.Add(new { Goal = (int)goal, Cycles = cycles, Tiles = tiles.Count, Farthest = farthest });
            }
            GD.Print("ARC-AI-1313 native-smoke npc-wander PASS " + System.Text.Json.JsonSerializer.Serialize(new { Map = _readyMapName, Runs = results }));
        }
        finally
        {
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus;
            _worldFocused = focused; RestoreWorldTestTime(testTime);
            _aiForSmoke = false; RetireAiHost(); _aiHostStamp = null;
        }
        await Task.CompletedTask;
    }
}
