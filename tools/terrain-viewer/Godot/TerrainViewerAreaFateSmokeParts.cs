using Arcanum.Input;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerAreaFate.cs; the game names none of them.
public partial class ViewerToolsApp
{
    internal AreaFateView? FateViewForSelfTest => _fateView;

    internal IReadOnlyList<(int Kind, bool Arm, GameSessionDisposition Disposition, GameSessionFailure Failure)> FateLogForSelfTest => _fateLog;

    internal bool FateArtReadyForSelfTest => AdoptFateContent() is { Ready: true };
}
