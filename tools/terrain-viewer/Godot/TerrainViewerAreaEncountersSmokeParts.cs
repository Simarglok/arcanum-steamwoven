using Arcanum.Data.Maps;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Travel;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerAreaEncounters.cs; the game names none of them.
public partial class ViewerToolsApp
{
    /// <summary>The real time the world map stays refused after an encounter (0x560720, the UI action 13 delay).</summary>
    internal const long WorldMapEncounterLockMs = AreaEncounterAftermath.WorldMapLockMs;

    internal long WorldMapLockedUntilForSelfTest => _encounterAftermath.LockedUntilMs;

    internal int EncountersFiredForSelfTest => _encounterAftermath.Fired;

    internal SessionEncounterNotice? LastEncounterNoticeForSelfTest => _encounterAftermath.Last;
}
