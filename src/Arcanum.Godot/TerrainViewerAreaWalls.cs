using Arcanum.Data.Traversal;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class TerrainViewerApp
{
    // ARC-RENDER-011: the original wall check for the published map, from the walls validated at load. One check per
    // map (a map change or a quick load starts from an empty set, as the source's flush on map load); it is
    // recalculated when the actor's committed tile changes.
    private protected AreaWallCheck? _areaWallCheck;
    private AreaLoadResult? _areaWallArea;
    private protected AreaStepCell? _areaWallCell;

    private void FollowAreaWalls()
    {
        if (_readyArea is not { } area || _worldActor.Session is not AreaGridSession session || _canvas is null) return;
        // ARC-DEV-380: the first call of a map is timed (steps print as walls.NAME).
        using var lap = !ReferenceEquals(_areaWallArea, area) && PerfProbe.Enabled ? PerfProbe.Lap("walls") : null;
        lap?.Step("bind");
        if (!ReferenceEquals(_areaWallArea, area))
        {
            _areaWallCheck = new AreaWallCheck(area.Walls); _areaWallArea = area; _areaWallCell = null;
            _canvas.SetAreaWallFades(null);
        }
        if (_areaWallCheck!.WallCount == 0) return;
        var cell = session.Chart.ToWorld(session.State.CommittedCell);
        if (_areaWallCell == cell) return;
        _areaWallCell = cell;
        lap?.Step("recalc");
        _canvas.SetAreaWallFades(_areaWallCheck.Recalculate(cell.X, cell.Y).Fades);
    }

    private void StopAreaWalls() { _areaWallCheck = null; _areaWallArea = null; _areaWallCell = null; }

    private string AreaWallStatus() => _areaWallCheck is not { WallCount: > 0 } check ? "cave walls drawn"
        : $"cave walls drawn, wall check {check.State.Fades.Count} faded (block {check.State.BlockX},{check.State.BlockY})";
}
