using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;

namespace Arcanum.Session;

/// <summary>
/// The names by which the host and the rest of the session reach the shots, spell missiles and projectiles in the air. Each only passes on to <see cref="FlightDomain"/>, which holds them and says
/// what the call does; the last two lines are what the flights ask back.
/// </summary>
public sealed partial class GameSessionOwner : IFlightPort
{
    /// <summary>The most shots in flight at once.</summary>
    public const int MaxShotsInFlight = FlightDomain.MaxShotsInFlight;

    // For the host: shots.

    /// <inheritdoc cref="FlightDomain.QueryShotsInFlight"/>
    public IReadOnlyList<SessionShot> QueryShotsInFlight() => _flights.QueryShotsInFlight();
    /// <inheritdoc cref="FlightDomain.QueryThrownShot"/>
    public SessionThrownShot? QueryThrownShot(SessionShot shot) => _flights.QueryThrownShot(shot);
    /// <inheritdoc cref="FlightDomain.QueryItemInFlight"/>
    public bool QueryItemInFlight(string item) => _flights.QueryItemInFlight(item);
    /// <inheritdoc cref="FlightDomain.QueryBoomerangInFlight"/>
    public bool QueryBoomerangInFlight() => _flights.QueryBoomerangInFlight();
    /// <inheritdoc cref="FlightDomain.QueryShotReturns"/>
    public bool QueryShotReturns(SessionShot shot) => _flights.QueryShotReturns(shot);
    /// <inheritdoc cref="FlightDomain.QueryShotTurnedBack"/>
    public bool QueryShotTurnedBack(SessionShot shot) => _flights.QueryShotTurnedBack(shot);
    /// <inheritdoc cref="FlightDomain.QueryBoomerangShot"/>
    public bool QueryBoomerangShot(SessionShot shot) => _flights.QueryBoomerangShot(shot);
    /// <inheritdoc cref="FlightDomain.QueryNpcBoomerangInFlight"/>
    public bool QueryNpcBoomerangInFlight(string npc) => _flights.QueryNpcBoomerangInFlight(npc);
    /// <inheritdoc cref="FlightDomain.QueryNpcShot"/>
    public SessionNpcShotFacts? QueryNpcShot(SessionShot shot) => _flights.QueryNpcShot(shot);
    /// <inheritdoc cref="FlightDomain.QueryTrapShot"/>
    public SessionTrapShotFacts? QueryTrapShot(SessionShot shot) => _flights.QueryTrapShot(shot);
    /// <inheritdoc cref="FlightDomain.BeginTrapShot"/>
    public SessionShot? BeginTrapShot(string shooter, string victim, int amount) => _flights.BeginTrapShot(shooter, victim, amount);
    /// <inheritdoc cref="FlightDomain.ReturnShot"/>
    public bool ReturnShot(SessionShot shot) => _flights.ReturnShot(shot);
    /// <inheritdoc cref="FlightDomain.EndShot"/>
    public bool EndShot(SessionShot shot) => _flights.EndShot(shot);

    // For the host: spell missiles and projectiles.

    /// <inheritdoc cref="FlightDomain.CreateMissile"/>
    public string? CreateMissile(CellCoord cell) => _flights.CreateMissile(cell);
    /// <inheritdoc cref="FlightDomain.MoveMissile"/>
    public bool MoveMissile(string entity, CellCoord cell, int offsetX, int offsetY, SessionMissileFlight? flight = null) => _flights.MoveMissile(entity, cell, offsetX, offsetY, flight);
    /// <inheritdoc cref="FlightDomain.DestroyMissile"/>
    public bool DestroyMissile(string entity) => _flights.DestroyMissile(entity);
    /// <inheritdoc cref="FlightDomain.QueryMissile"/>
    public SessionMissile? QueryMissile(string entity) => _flights.QueryMissile(entity);
    /// <inheritdoc cref="FlightDomain.QueryMissiles"/>
    public IReadOnlyList<SessionMissile> QueryMissiles() => _flights.QueryMissiles();
    /// <inheritdoc cref="FlightDomain.CreateProjectile"/>
    public string? CreateProjectile(CellCoord cell) => _flights.CreateProjectile(cell);
    /// <inheritdoc cref="FlightDomain.MoveProjectile"/>
    public bool MoveProjectile(string entity, CellCoord cell, int offsetX, int offsetY, SessionProjectileFlight? flight = null) => _flights.MoveProjectile(entity, cell, offsetX, offsetY, flight);
    /// <inheritdoc cref="FlightDomain.DestroyProjectile"/>
    public bool DestroyProjectile(string entity) => _flights.DestroyProjectile(entity);
    /// <inheritdoc cref="FlightDomain.QueryProjectile"/>
    public SessionProjectile? QueryProjectile(string entity) => _flights.QueryProjectile(entity);
    /// <inheritdoc cref="FlightDomain.QueryProjectiles"/>
    public IReadOnlyList<SessionProjectile> QueryProjectiles() => _flights.QueryProjectiles();

    // For the rest of the session.
    private int ShotsInFlight => _flights.ShotsInFlight;
    private bool ItemInFlight(string item) => _flights.ItemInFlight(item);
    private bool HeroBoomerangAway() => _flights.HeroBoomerangAway();
    private IReadOnlyList<SessionShot> Launch(FlightDomain.PendingShot pending, int projectiles) => _flights.Launch(pending, projectiles);
    private SessionShot LaunchNpcThrow(string thrower, SessionThrownShot thrown) => _flights.LaunchNpcThrow(thrower, thrown);
    private IReadOnlyList<SessionShot> LaunchNpcArrows(FlightDomain.NpcArrow carried, int projectiles, SessionThrownShot? thrown) => _flights.LaunchNpcArrows(carried, projectiles, thrown);
    private void EndStrike(SessionShot shot, FlightDomain.PendingShot pending) => _flights.EndStrike(shot, pending);
    private void EndNpcStrike(SessionShot shot, FlightDomain.NpcArrow arrow) => _flights.EndNpcStrike(shot, arrow);
    private void LeaveFlyingObjectsBehind() => _flights.LeaveFlyingObjectsBehind();
    private bool ProjectileRunIsSaved(GoalRun run) => _flights.ProjectileRunIsSaved(run);
    private SessionFlightState CaptureFlights() => _flights.CaptureFlights();
    private void RestoreFlights(SessionFlightState saved) => _flights.RestoreFlights(saved);

    // What the flights ask back.
    GoalRunTable IFlightPort.Goals => _goals;
    bool IFlightPort.MissileIsSaved(SessionMissile missile) => MissileIsSaved(missile);
}
