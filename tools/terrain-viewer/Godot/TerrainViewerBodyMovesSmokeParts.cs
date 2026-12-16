using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerBodyMoves.cs; the game names none of them.
public partial class ViewerToolsApp
{
    /// <summary>A load's frames as drawn: the shown map's overlay (with the move and fallen poses) for the shown map.</summary>
    private IReadOnlyDictionary<AreaFrameKey, DecodedAreaFrame> AreaFramesOf(AreaLoadResult area) =>
        ReferenceEquals(area, _readyArea) ? AreaFrames() : area.Frames;
}
