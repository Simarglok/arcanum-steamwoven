using System.Diagnostics;
using Arcanum.Data.Area;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Magic;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// ARC-INPUT-6271 (0x4F28A0): beside the picture of a thing, on its tile, the pointer and a press name it, and on an empty tile nothing. Looks at one thing of
    /// each type the shown map has, a few of a type until one lies so that its tile shows beside it; prints what a press on it would do and what the pick over ground costs a frame.
    /// </summary>
    private async Task<string> PointerTileAsync(Action<bool, string> require)
    {
        var index = HoverIndex()!;
        var (named, empty, seen) = (new List<string>(), 0, new HashSet<int>());
        List<double> costs = [], pictures = [];
        foreach (var body in index.Bodies.Where(body => body.Identity is { } id && index.Row(id).Type is not AreaHoverIndex.WallType && !AreaTakenByPc(body) && !string.IsNullOrEmpty(index.Name(id)))
            .GroupBy(body => index.Row(body.Identity!.Value).Type).SelectMany(type => type.Take(8)).ToArray())
        {
            if (seen.Contains(index.Row(body.Identity!.Value).Type)) continue;
            _camera!.ResetWorld(new(body.Destination.X + body.Destination.Width / 2d, body.Destination.Y + body.Destination.Height / 2d), WorldViewport, 1);
            HoverAtForSelfTest(null);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var row = index.Row(body.Identity!.Value);
            if (row.WorldX is not { } x || row.WorldY is not { } y || _worldActor.Session is not AreaGridSession grid || _spellCastMap is not { } map) continue;
            foreach (var (tile, holds) in new[] { (new SpellLocation((uint)x, (uint)y), true), (new((uint)x + 2, (uint)y), false) })
            {
                var listed = map.ObjectsAt(tile, SpellUiRules.PickTileTypes).Where(o => (o.ObjectFlags & SpellUiRules.ClickThrough) == 0).Select(o => map.KeyOf(o.Id)).ToArray();
                if (listed.Length > 0 != holds || holds && (listed.Length != 1 || listed[0] != body.Identity) || BarePoint(grid.Chart.ToChart(new(tile.X, tile.Y))) is not { } point) continue;
                var key = AreaObjectAtScreen(point);
                HoverAtForSelfTest(point);
                require(key == (holds ? body.Identity : null) && HoverKeyForSelfTest == key, $"tile {tile} at {point} holds {(holds ? index.Name(body.Identity!.Value) : "nothing")}: pressed {key}, hovered {HoverKeyForSelfTest}");
                if (!holds) empty++;
                else if (seen.Add(row.Type)) named.Add($"{AreaHoverIndex.TypeName(row.Type)}:{(_objectPress.WouldDo(body.Identity!.Value, default).Goal is var goal and not HeroClickGoal.None ? goal.ToString() : "ground")}");
                for (var frame = 0; frame < 20; frame++)
                {
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    var clock = Stopwatch.StartNew();
                    AreaObjectAtScreen(point);
                    costs.Add(clock.Elapsed.TotalMilliseconds);
                    clock.Restart();
                    AreaObjectAtScreen(point, mask: 0);
                    pictures.Add(clock.Elapsed.TotalMilliseconds);
                }
            }
        }
        HoverAtForSelfTest(null);
        require(named.Count > 0 && empty > 0, $"a thing and an empty tile without a picture over them were in view: things {named.Count}, empty tiles {empty}");
        costs.Sort(); pictures.Sort();
        return FormattableString.Invariant($"things={string.Join(",", named)} empty={empty} pick-ms median={costs[costs.Count / 2]:0.000} max={costs[^1]:0.000} of {costs.Count}, of it the pictures median={pictures[pictures.Count / 2]:0.000}");
    }

    // A point of the cell's tile with no picture and no roof over it, outside the bars.
    private Vector2? BarePoint(CellCoord cell)
    {
        var center = AreaCellPicking.Center(cell);
        for (var dy = -16; dy <= 16; dy += 4)
            for (var dx = -36; dx <= 36; dx += 4)
            {
                var at = new Vec2(center.X + dx, center.Y + dy);
                var p = _canvas!.GetGlobalTransformWithCanvas() * new Vector2((float)at.X, (float)at.Y);
                if (AreaCellPicking.Pick(at) == cell && !_hud!.Rect.HasPoint(p) && GetViewport().GetVisibleRect().Grow(-170).HasPoint(p) && !AreaRoofHit(p) && AreaObjectAtScreen(p, mask: 0) is null) return p;
            }
        return null;
    }
}
