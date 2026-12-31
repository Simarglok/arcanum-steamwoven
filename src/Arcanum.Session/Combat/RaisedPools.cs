using Arcanum.Simulation;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;

namespace Arcanum.Session;

/// <summary>
/// The pool of blood a raise removes (0x4B58C0 calls 0x4B5E90 on the target's tile, ledger BP10 and R6916-1): the first scenery of the tile's list with the pool's art, whoever left it, and no other. The map's own pools came to
/// the tile before those of the session, which lie in the order they were left.
/// </summary>
public sealed class RaisedPools
{
    private readonly SessionCore _core;
    private readonly InventoryDomain _inventory;
    private readonly GameClockOwner _clock;
    private readonly Action<string> _destroy;
    private Func<string, CellCoord?>? _tile;
    private Func<CellCoord, bool>? _takeOfTheMap;

    internal RaisedPools(SessionCore core, InventoryDomain inventory, GameClockOwner clock, Action<string> destroy) => (_core, _inventory, _clock, _destroy) = (core, inventory, clock, destroy);

    /// <summary>
    /// The host's side. <paramref name="tile"/> gives the tile of a critter that stands or lies on the hero's map (<see cref="SessionEventKinds.PlayerEntity"/> for the hero). <paramref name="takeOfTheMap"/> destroys the first pool the
    /// map's data has on that tile and says whether there was one. None bound or no tile known: only the pool of the raised one's latest death is known to lie under it, and that one goes. A throw on a known tile counts as no pool of the map.
    /// </summary>
    public void Bind(Func<string, CellCoord?>? tile, Func<CellCoord, bool>? takeOfTheMap) => (_tile, _takeOfTheMap) = (tile, takeOfTheMap);

    [OriginalFunction(0x4B5E90, OriginalFunctionScope.Partial)]
    internal void Take(string critter, long? deathTimeMs)
    {
        CellCoord? tile = null;
        try
        {
            tile = _tile?.Invoke(critter);
            if (tile is { } under && _takeOfTheMap?.Invoke(under) == true) return;
        }
        catch (Exception error) when (SessionHostErrors.Caught(error, nameof(RaisedPools))) { }
        if (_core.Revision == long.MaxValue) return;
        var (map, now) = (_core.Actor.Map, _clock.QueryClockSnapshot().GameTimestampMs);
        var first = _inventory.Objects.Pools.FirstOrDefault(pool => tile is { } at
            ? pool.Map == map && pool.Cell == at && !BloodPoolRules.Decayed(pool.CreatedMs, now)
            : pool.Critter == critter && pool.DeathTimeMs == deathTimeMs);
        if (first is null) return;
        _destroy(first.Entity);
        _core.Revise();
    }
}
