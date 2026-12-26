using Arcanum.Simulation.Movement;

namespace Arcanum.Session;

/// <summary>
/// ARC-DEV-139 (MIG13 S8, docs/architecture/goal-table.md §3.5, TM4): a spell missile, a created object of the directory (<c>missile:n</c>, <see cref="SessionObjectOrigin.Missile"/>) that
/// owns its flight as a goal run. It is the original's projectile prototype 5028 (object type 4, GT55) the casting release creates (SM2): a tile and pixel offsets on the map, no owner (the caster
/// is the host's, slot 4 of the run). ARC-DEV-289 (MIG14 S8, schema 84): it is saved with its run and its flight (<see cref="Flight"/>, the host's state the World host writes at the launch and
/// at every move), as the original saves a projectile in flight (GT64, SV1); a missile without a flight is not saved.
/// </summary>
public sealed record SessionMissile(string Entity, SessionMapId Map, CellCoord Cell, int OffsetX, int OffsetY)
{
    /// <summary>ARC-DEV-289: the flight the missile host wrote (the launch's caster, run, spell, target, art, pace and the line's state), or null before the host wrote one.</summary>
    public SessionMissileFlight? Flight { get; init; }

    /// <summary>The missiles the session holds at once: as many as the goal table has runs.</summary>
    public const int MaxMissiles = 216;
    /// <summary>The entity prefix of a missile the session created.</summary>
    public const string EntityPrefix = "missile:";

    /// <summary>The missile's number in its entity, or null when the entity is not a missile's.</summary>
    public static int? Number(string? entity) =>
        entity is not null && entity.StartsWith(EntityPrefix, StringComparison.Ordinal) &&
        int.TryParse(entity.AsSpan(EntityPrefix.Length), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) &&
        n >= 1 && entity == EntityPrefix + n.ToString(System.Globalization.CultureInfo.InvariantCulture) ? n : null;
}

internal sealed partial class FlightDomain
{
    // The missiles of the active map, in the order they were created; ARC-DEV-289: saved with their flights (the flights section).
    private readonly Dictionary<string, SessionMissile> _missileObjects = new(StringComparer.Ordinal);
    private int _lastMissileNumber;
    /// <summary>The spell missiles in the air by entity.</summary>
    internal IReadOnlyDictionary<string, SessionMissile> Missiles => _missileObjects;
    /// <summary>The number of the last missile made; it is never given again.</summary>
    internal int LastMissileNumber => _lastMissileNumber;

    /// <summary>
    /// ARC-DEV-139: creates a spell missile on the active map at <paramref name="cell"/> (the casting release's launch, 0x4248A0 → 0x43CBA0; the cell must lie in 0 .. 2^24 − 1), and returns its entity. Null
    /// when the cell is out of range or the session holds <see cref="SessionMissile.MaxMissiles"/> already. A read-side object: no revision, no version change (ARC-DEV-289: saved once the host wrote its flight). Its flight is a goal run the
    /// host starts (<see cref="GameSessionOwner.StartGoal"/>).
    /// </summary>
    internal string? CreateMissile(CellCoord cell)
    {
        _core.ThrowIfDisposed();
        if (!GameSessionOwner.DropCellFits(cell) || _missileObjects.Count >= SessionMissile.MaxMissiles || _lastMissileNumber == int.MaxValue - 1) return null;
        var entity = SessionMissile.EntityPrefix + (++_lastMissileNumber).ToString(System.Globalization.CultureInfo.InvariantCulture);
        _missileObjects.Add(entity, new(entity, _core.Actor.Map, cell, 0, 0));
        return entity;
    }

    /// <summary>ARC-DEV-139: moves a missile to <paramref name="cell"/> with the pixel offsets from that tile's centre (the ordinary object move 0x43E770 per step, GT64). False for a missile the session does not
    /// hold or a cell out of range. No revision. ARC-DEV-289: <paramref name="flight"/> is the host's flight state after the move (null keeps the one written before).</summary>
    internal bool MoveMissile(string entity, CellCoord cell, int offsetX, int offsetY, SessionMissileFlight? flight = null)
    {
        _core.ThrowIfDisposed();
        if (!_missileObjects.TryGetValue(entity ?? "", out var missile) || !GameSessionOwner.DropCellFits(cell)) return false;
        _missileObjects[entity!] = missile with { Cell = cell, OffsetX = offsetX, OffsetY = offsetY, Flight = flight ?? missile.Flight };
        return true;
    }

    /// <summary>ARC-DEV-139: destroys a missile (the one destroy path, TM4: <see cref="GameSessionOwner.DestroyObject"/>). False when the session holds none of that entity. The run that names it is the host's to end. No revision.</summary>
    internal bool DestroyMissile(string entity)
    {
        _core.ThrowIfDisposed();
        return entity is not null && _missileObjects.Remove(entity);
    }

    /// <summary>ARC-DEV-139: a missile of the session by its entity, or null.</summary>
    internal SessionMissile? QueryMissile(string entity)
    {
        _core.ThrowIfDisposed();
        return entity is not null && _missileObjects.TryGetValue(entity, out var missile) ? missile : null;
    }

    /// <summary>ARC-DEV-139: the missiles the session holds, in the order they were created.</summary>
    internal IReadOnlyList<SessionMissile> QueryMissiles()
    {
        _core.ThrowIfDisposed();
        return Array.AsReadOnly(_missileObjects.Values.OrderBy(m => SessionMissile.Number(m.Entity)).ToArray());
    }
}
