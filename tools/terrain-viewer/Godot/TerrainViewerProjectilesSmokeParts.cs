using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerProjectiles.cs; the game names none of them.
public partial class ViewerToolsApp
{
    private List<(SessionShot Shot, ProjectileStrikeKind Strike, string? Struck)> _projectileEndsForSelfTest => Flights.Ends;

    private List<(string Item, CellCoord Tile, GameSessionDisposition Disposition)> _thrownLandingsForSelfTest => Flights.ThrownLandings;

    private List<(SessionShot Shot, CellCoord From, CellCoord To)> _boomerangTurnsForSelfTest => Flights.BoomerangTurns;

    private List<(long Shot, string Thrower, string? Target, bool Attacks)> _npcBoomerangBacksForSelfTest => Flights.NpcBoomerangBacks;

    private List<(SessionShot Shot, string Item, CellCoord Tile, IReadOnlyList<int> Spells, int Started)> _shotEndItemEventsForSelfTest => Flights.ShotEndItemEvents;

    private List<(SessionShot Shot, bool Destination, string Attacker, string Weapon, string? Target, bool Thrown, IReadOnlyList<int> Points)> _shotEndScriptsForSelfTest => Flights.ShotEndScripts;

    private List<(long Shot, bool Hit, string Shooter)> _npcShotLaunchesForSelfTest => Flights.NpcShotLaunches;

    private List<(long Shot, string Struck, GameSessionDisposition Disposition, int? Damage)> _npcShotStrikesForSelfTest => Flights.NpcShotStrikes;

    private List<(long Shot, string Item, bool Hit, string Thrower, CellCoord From, CellCoord To, bool InFlight, CellCoord? Lying)> _npcThrowLaunchesForSelfTest => Flights.NpcThrowLaunches;

    private int _projectilesUnlaunchedForSelfTest => Flights.Unlaunched;
}
