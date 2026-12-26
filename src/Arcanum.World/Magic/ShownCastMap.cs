namespace Arcanum.World;

/// <summary>
/// The cast maps (<see cref="AreaSpellCastMap"/>: which object an id such as <c>row:Mobile:4</c> names) of a view: the one of the map shown now, made at the first
/// lookup after the session, the map, the hero's walker, the doors or the combat host changed, and the one the cast host was built with. The two are the same map, except from
/// such a change until the cast host is built again. It keeps neither a session nor what a map belongs to: the maps go with their session.
/// </summary>
public sealed class ShownCastMap
{
    private readonly KeptWith<object, AreaSpellCastMap> _shown = new(), _host = new();
    private (ObjectMark? Area, ObjectMark? Walker, ObjectMark? Doors, ObjectMark? Combat) _madeFor;
    private bool _hostRows;

    /// <summary>The map made for exactly this session and scene, or null when it is still to be made (<see cref="Set"/>).</summary>
    public AreaSpellCastMap? Of(object session, object area, object walker, object? doors, object combat) =>
        _shown.Of(session) is { } map && _madeFor == Marks(area, walker, doors, combat) ? map : null;

    /// <summary>Remembers the map made for this session and scene, and returns it.</summary>
    public AreaSpellCastMap Set(object session, object area, object walker, object? doors, object combat, AreaSpellCastMap made)
    {
        _madeFor = Marks(area, walker, doors, combat);
        return _shown.Set(session, made);
    }

    /// <summary>The next lookup makes a new map, as after a door change.</summary>
    public void Forget() => _shown.Clear();

    /// <summary>The map the cast host of <paramref name="session"/> was built with: its log and its queued hits name objects by that map's ids. Null when that session has no cast host yet.</summary>
    public AreaSpellCastMap? OfHost(object? session) => _host.Of(session);

    /// <summary>The cast host of <paramref name="session"/> is built with <paramref name="map"/>.</summary>
    public void SetHost(object session, AreaSpellCastMap map) => _host.Set(session, map);

    /// <summary>The cast host's map while its log is posted (<see cref="PostHostLog"/>), else null: then the shown map answers.</summary>
    public AreaSpellCastMap? Posting(object? session) => _hostRows ? _host.Of(session) : null;

    /// <summary>Until the returned value is disposed, <see cref="Posting"/> answers: a cast host that still waits for its replacement names the objects of its own map.</summary>
    public HostLog PostHostLog()
    {
        var log = new HostLog(this, _hostRows);
        _hostRows = true;
        return log;
    }

    private static (ObjectMark?, ObjectMark?, ObjectMark?, ObjectMark?) Marks(object area, object walker, object? doors, object combat) =>
        (ObjectMark.Of(area), ObjectMark.Of(walker), ObjectMark.Of(doors), ObjectMark.Of(combat));

    /// <summary>One posting of a cast host's log; one inside another ends with the outer one.</summary>
    public readonly struct HostLog(ShownCastMap maps, bool before) : IDisposable
    {
        public void Dispose() => maps._hostRows = before;
    }
}
