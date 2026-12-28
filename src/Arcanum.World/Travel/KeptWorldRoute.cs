using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Travel;

namespace Arcanum.World;

/// <summary>
/// The world map's route between two opens. The original keeps the waypoints (0x64E408) and the step index (0x65E968) outside the window: neither its close nor the next open
/// touches them, so a route an encounter or the player broke off is shown again and Travel goes on. An arrival, a refused segment and the last waypoint's removal leave none
/// ahead; the teleport spell's open clears them (<see cref="Clear"/>, 0x560790). The interface reset (0x560200), which a load, the main menu and the death run through, is here the
/// session's end: the route belongs to the session object and is not saved.
/// </summary>
public sealed class KeptWorldRoute
{
    private readonly KeptWith<object, WorldJourney> _route = new();

    /// <summary>The closing map leaves its route ahead, or none.</summary>
    public void Leave(AreaWorldMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        // A map without a place (debug mode) showed no route: the kept one stays.
        if (!map.HasPosition) return;
        if (map.RouteAhead is { } route) _route.Set(map.Session, route); else _route.Clear();
    }

    /// <summary>The opened map takes the route up. False when the kept route has no way from its place; the route is then gone.</summary>
    public bool TakeUp(AreaWorldMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        if (!map.HasPosition || _route.Of(map.Session) is not { } route || map.TakeUp(route)) return true;
        _route.Clear();
        return false;
    }

    /// <summary>Drops the route.</summary>
    [OriginalFunction(0x560790, OriginalFunctionScope.Partial)]
    public void Clear() => _route.Clear();
}
