using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerAttack.cs; the game names none of them.
public partial class ViewerToolsApp
{
    /// <summary>ARC-DEV-181 (smokes): the click starts the goal, whose first step comes on the next table tick; the smoke ticks until the hero walks or swings, or the attack is over.</summary>
    internal void AttackSettleForSelfTest(int limit = 60)
    {
        for (var i = 0; i < limit && _attack is { Player: null } && !AttackApproaching; i++)
        {
            _areaSmokeTime++; SmokeTickHeroRuns();
            WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .05, true, SimulationTime.At(_areaSmokeTime, 20));
        }
    }

    /// <summary>The poses added to the shown map's repository: they may be resident besides its own frames.</summary>
    private (int Frames, long Bytes) AreaOverlayExtra() => _areaOverlay is { } overlay && ReferenceEquals(overlay.Area, _readyArea)
        ? (overlay.Frames.AddedCount, overlay.Frames.AddedBytes) : (0, 0);
}
