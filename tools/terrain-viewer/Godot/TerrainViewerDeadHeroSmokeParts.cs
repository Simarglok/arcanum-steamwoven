using Arcanum.Data.Terrain;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// Part of the stage "wading" (ledger R6355-5): the dead hero lies flat, under an NPC who stands on his tile, and in water he is see-through as a whole (under Original only his lowest 15 rows are drawn).
public partial class ViewerToolsApp
{
    /// <summary>The hero dies on each of <paramref name="places"/> with the NPC on the same tile, where an upright hero is drawn over it, under both rule modes, and is brought back; what was looked at.</summary>
    private async Task<string> RequireDeadHeroFlatAsync(GameSessionOwner session, AreaMapRuntime map, AreaAiHost host, AreaAiNpc npc, IReadOnlyList<(CellCoord Cell, bool Wet)> places,
        Action frame, Action<bool, string> require, Func<string, Task> picture)
    {
        var rules = session.Rules.Mode; var report = new List<string>();
        AreaDrawItem[] Drawn() => _canvas!.GetChildren().OfType<AreaDrawItem>().Where(item => item.Visible).ToArray();
        try
        {
            foreach (var (cell, wet) in places)
            {
                var where = wet ? "water" : "shore";
                AreaSmokePlace(map, cell);
                _areaSmokeTime *= 20; _worldTestTime = SimulationTime.At(_areaSmokeTime, 20);
                var same = AreaHeroGround.WorldCell(map.Chart, cell)!.Value;
                host.Movers.Restore(npc.Entity, npc.Row.Key, npc.Origin, same, NeighborDirection.XPlus);
                PublishWorldSelection();
                // The creatures of the sewers may have killed him before, while the stage looked at something else.
                if (session.QueryHeroLife()?.Status.IsDead == true)
                    require(session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true }).Disposition == GameSessionDisposition.Changed, $"{where}: the hero killed before is brought back");
                frame();
                require(_heroKnockdown.Stage == AreaKnockdownStage.Standing, $"{where}: he stands before he dies ({_heroKnockdown.Stage})");
                var killed = session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new LifeDamage { HitPoints = 5000 });
                require(killed.Outcome is { } blow && blow.Events.HasFlag(LifeEvents.Died), "the hero dies: " + killed.Failure);
                var upright = 0;
                // frames: the dying on the stage's own clock (twenty seconds at most)
                for (var i = 0; i < 400 && !_heroKnockdown.FellDown; i++)
                {
                    frame(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    if (_heroKnockdown.Stage == AreaKnockdownStage.Falling && Drawn().Any(item => item.Actor is not null && item.Command!.Phase == 4)) upright++;
                }
                require(_heroKnockdown.LiesFlat && upright > 0, $"{where}: the hero lies dead after {upright} upright frames of his fall ({_heroKnockdown.Stage})");
                // His dying's runs leave their mark (the pool of blood) before the look.
                for (var i = 0; i < 5; i++) frame();
                host.Movers.Restore(npc.Entity, npc.Row.Key, npc.Origin, same, NeighborDirection.XPlus);
                await WithAreaSmokeCameraHeld(async () =>
                {
                    var tile = TerrainGeometry.Project(cell.X, cell.Y);
                    foreach (var (mode, old) in new[] { (RuleMode.Steamwoven, true), (RuleMode.Steamwoven, false), (RuleMode.Original, false) })
                    {
                        require(session.SelectRules(mode) != GameSessionDisposition.Rejected, $"{mode} selected");
                        PublishWorldSelection();
                        _camera!.ResetWorld(new Vec2(tile.X + 40d, tile.Y + 20d), WorldViewport, 3);
                        // The upright body the viewer drew before, for the pictures and as the check's own counter-example.
                        _canvas!.HeroLiesFlat = !old;
                        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                        await picture($"dead-hero-{where}-{(old ? "before" : mode)}");
                        var items = Drawn(); var at = Array.FindIndex(items, item => item.Actor is not null); var other = Array.FindIndex(items, item => item.Command!.Identity == npc.Row.Key);
                        require(at >= 0 && other >= 0, $"{where} under {mode}: the hero ({at}) and the NPC ({other}) are drawn");
                        var body = items[at].Command!; var full = items[at].Actor!.Destination;
                        require(old ? at > other && body.Phase == 4 : at < other && body.Phase == 3, $"{where} under {mode}, upright {old}: the hero is drawn at {at} in phase {body.Phase}, the NPC on his tile at {other}");
                        var rows = !wet ? 0 : old || mode == RuleMode.Original ? Math.Min(AreaScenePlan.WadingRows, full.Height) : full.Height;
                        require((body.Sunk, body.WadeRows) == (wet, rows) && body.Destination.Height == (wet && !old && mode == RuleMode.Original ? rows : full.Height),
                            $"{where} under {mode}, upright {old}: sunk {body.Sunk}, {body.WadeRows} see-through rows of {body.Destination}");
                        if (wet && !old) require(body.Source.Y + body.Source.Height == full.Height, $"{where} under {mode}: the picture's rows {body.Source} of {full.Height}");
                    }
                    _canvas!.HeroLiesFlat = true;
                    return true;
                });
                session.SelectRules(rules);
                HeroRunsHost()?.Interrupt(Arcanum.Simulation.Goals.GoalInterruptRules.MaxLevel, "SMOKE_DONE");
                session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
                frame();
                require(!_canvas!.HeroLiesFlat, $"{where}: the hero brought back is upright at once");
                // frames: the get-up on the stage's own clock (ten seconds at most)
                for (var i = 0; i < 200 && _heroKnockdown.Lying; i++) frame();
                require(!_heroKnockdown.Lying, $"{where}: he stands again");
                report.Add($"{where} upright {upright}");
            }
        }
        finally { session.SelectRules(rules); PublishWorldSelection(); }
        return string.Join(", ", report);
    }
}
