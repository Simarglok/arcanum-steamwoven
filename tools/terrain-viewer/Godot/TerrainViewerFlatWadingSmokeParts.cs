using Arcanum.Data.Terrain;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// Part of the stage "wading" (ledger R6282-5): what lies in water is drawn whole and see-through under Steamwoven, its lowest 15 rows at the top of its rectangle under Original.
public partial class ViewerToolsApp
{
    /// <summary>The things of the map data that lie in water in this window, and the NPC killed in it, under both rule modes; what was looked at.</summary>
    private async Task<string> RequireFlatWadingAsync(GameSessionOwner session, AreaLoadResult area, (AreaAiHost Host, AreaAiNpc Npc, CellCoord World, CellCoord Cell)? drowned,
        Action<bool, string> require, Func<string, Task> picture)
    {
        var rules = session.Rules.Mode; var things = 0; var corpse = "none";
        async Task Look(Arcanum.Data.Area.AreaObjectKey key, CellCoord cell, string name)
        {
            foreach (var mode in new[] { RuleMode.Steamwoven, RuleMode.Original })
            {
                require(session.SelectRules(mode) != GameSessionDisposition.Rejected, $"{mode} selected");
                PublishWorldSelection();
                var tile = TerrainGeometry.Project(cell.X, cell.Y);
                _camera!.ResetWorld(new Vec2(tile.X + 40d, tile.Y + 20d), WorldViewport, 3);
                for (var i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                await picture($"{name}-{mode}");
                var body = _canvas!.AreaVisibleCommands.FirstOrDefault(c => c.Identity == key);
                require(body is { Phase: 2 or 3, Sunk: true }, $"{name} lies flat in the water: {body}");
                require(body!.WadeRows == body.Destination.Height && (mode == RuleMode.Steamwoven ? body.Source.Y == 0 : body.Destination.Height <= AreaScenePlan.WadingRows),
                    $"{name} under {mode}: rows {body.WadeRows} of {body.Destination}, picture rows {body.Source}");
            }
            session.SelectRules(rules); PublishWorldSelection();
        }
        try
        {
            var chart = area.Plan.Chart;
            await WithAreaSmokeCameraHeld(async () =>
            {
                foreach (var thing in area.Plan.Commands.Where(AreaFlatBodies.Is).Take(4))
                {
                    if (_canvas!.AreaHiddenOf(thing) || _canvas.AreaRoofCovers(thing.Identity!.Value)) continue;
                    await Look(thing.Identity!.Value, chart.ToChart(new(thing.MapX, thing.MapY)), $"thing-{things++}");
                }
                if (drowned is not { } it || _combatHost?.Build(session, area.Snapshot.RuntimeMap, it.Npc.Entity).Combat?.Target is not { } target) return true;
                // One clock from here on: the stages before may have left this one ahead of the cast clock, and a jump after the kill would shorten the goal of dying but not the fall that is drawn.
                TickAreaClock(_talkSmokeHostMs = Math.Max(_talkSmokeHostMs, _spellSmokeHostMs) + 50);
                // Only now into the water: that pass ran the NPC's first AI tick, which sends one that stands off its place home, however far that is (ledger R6844-2).
                it.Host.Movers.Restore(it.Npc.Entity, it.Npc.Row.Key, it.Npc.Origin, it.World, NeighborDirection.XPlus);
                PublishWorldSelection();
                var killed = session.ApplyDamage(session.Version, target, new LifeDamage { HitPoints = 5000 });
                require(killed.Outcome is { } blow && blow.Events.HasFlag(LifeEvents.Died), "the NPC in the water dies: " + killed.Failure);
                PublishWorldSelection();
                var steps = 0; var upright = 0;
                // frames: the dying on the stage's own clock (twenty seconds at most)
                for (; steps < 400 && (steps == 0 || DyingPending(area.Snapshot.RuntimeMap, it.Npc.Entity, WorldMilliseconds())); steps++)
                {
                    if (_fallenBodies.TryGetValue(it.Npc.Row.Key, out var falling) && falling.Phase == 4) upright++;
                    TickAreaClock(_talkSmokeHostMs += 50); _areaSmokeTime++;
                    WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .05, true, SimulationTime.At(_areaSmokeTime, 20));
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                }
                corpse = $"{it.Npc.Row.PrototypeNumber}(upright {upright} of {steps})";
                require(upright > 0, "it stays upright while it falls");
                await Look(it.Npc.Row.Key, it.Cell, "corpse");
                // The pools on its tile only: one the stage left on a tile further down the screen is drawn after it.
                var order = _canvas!.AreaVisibleCommands.ToList(); var body = order.FindIndex(c => c.Identity == it.Npc.Row.Key);
                var pools = Enumerable.Range(0, order.Count).Where(at => _bloodPoolKeys.Any(key => order[at].Identity == key) && (order[at].MapX, order[at].MapY) == (order[body].MapX, order[body].MapY)).ToArray();
                require(pools.All(at => at < body), "the pool of blood lies under the corpse");
                corpse += $" over {pools.Length} pools of its tile";
                require(session.Heal(session.Version, target, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true }).Disposition != GameSessionDisposition.Rejected, "the NPC is brought back");
                PublishWorldSelection();
                require(!_fallenBodies.ContainsKey(it.Npc.Row.Key), "it stands again");
                return true;
            });
        }
        finally { session.SelectRules(rules); }
        return $"things {things}, corpse {corpse}";
    }
}
