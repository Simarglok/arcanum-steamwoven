namespace Arcanum.Input;

/// <summary>
/// Where the pad stands in one window. The place outlives a redraw of the window: a target that is still there keeps the focus, for one that is gone the nearest takes it (an item that was lifted
/// leaves the focus on its cell). Each section remembers its last place, so LB and RB come back to it.
/// </summary>
public sealed class FocusNavigator
{
    private readonly Dictionary<string, FocusTarget> _bySection = new(StringComparer.Ordinal);
    private FocusMap _map = FocusMap.Empty;

    public FocusTarget? Current { get; private set; }

    /// <summary>The window as it is now.</summary>
    public void Show(FocusMap map)
    {
        _map = map ?? throw new ArgumentNullException(nameof(map));
        Stand(Current is null ? map.Targets.FirstOrDefault() : map.Find(Current.Id) ?? map.Nearest(Current));
    }

    /// <summary>A step in a direction; false at the edge.</summary>
    public bool Move(FocusDirection direction) => Current is { } from && Stand(_map.Neighbour(from, direction));

    /// <summary>The next (1) or previous (-1) section, round the end; false while the window has only one.</summary>
    public bool ChangeSection(int step)
    {
        if (Current is not { } from || _map.Sections.Count < 2) return false;
        var at = _map.Sections.ToList().IndexOf(from.Section);
        var section = _map.Sections[(at + step + _map.Sections.Count) % _map.Sections.Count];
        var first = _map.Targets.First(target => target.Section == section);
        if (!_bySection.TryGetValue(section, out var last)) return Stand(first);
        return Stand(_map.Find(last.Id) is { } kept && kept.Section == section ? kept : _map.Nearest(last));
    }

    /// <summary>Stands on a named target; false when the window has none of that name.</summary>
    public bool Focus(string id) => Stand(_map.Find(id));

    /// <summary>Another window, or the same one opened anew: it starts at its first target.</summary>
    public void Clear()
    {
        Current = null; _map = FocusMap.Empty;
        _bySection.Clear();
    }

    private bool Stand(FocusTarget? target)
    {
        if (target is null) { if (_map.Targets.Count == 0) Current = null; return false; }
        Current = target;
        _bySection[target.Section] = target;
        return true;
    }
}
