using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// The creatures a window of the main map draws though their first cell (the cell of their map data) is not in one of its nine sectors. The window's plan makes a body for the rows of those sectors alone; the ring of sectors
/// around them gives rows without one. The original has one object that is drawn on the tile it stands on, whichever sector it was first placed in (ledger R6791-1), so a creature of the ring that stands or lies in the
/// nine sectors gets the body its row's art makes. Only such a creature is named, so a window that has none reads no art. One instance per shown area, Godot-free.
/// </summary>
public sealed class AreaOutsideBodies
{
    private readonly HashSet<(long X, long Y)> _core;
    private readonly List<(string Entity, AreaObjectRecord Row)> _waiting;
    private readonly List<(string Entity, AreaObjectRecord Row)> _here = [];
    private readonly SessionMapId _map;

    public AreaOutsideBodies(AreaSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        _map = new(snapshot.RuntimeMap);
        _core = snapshot.Window is null ? [] : snapshot.Window.Sectors.Where(sector => sector.Scope == AreaScope.Core).Select(sector => (sector.Coordinate.X, sector.Coordinate.Y)).ToHashSet();
        _waiting = snapshot.Window is null ? [] : [.. snapshot.Objects
            .Where(row => row.Type == AreaHoverIndex.NpcType && row.Scope == AreaScope.Context && row is { WorldX: not null, WorldY: not null } && AreaScenePlan.Drawn(row))
            .Select(row => (AreaUseScriptHost.EntityId(row), row))];
    }

    /// <summary>The creatures whose first cell is in the ring around the window: those that may come to need a body.</summary>
    public int Ring => _waiting.Count + _here.Count;

    /// <summary>Those <see cref="Here"/> has named so far.</summary>
    public IReadOnlyList<(string Entity, AreaObjectRecord Row)> Named => _here;

    /// <summary>The creatures of the ring that need a body now: those the session has recorded in the window's own sectors. One that was named stays so while the window is shown, also when it walks out again, as a body of the plan does.
    /// A creature the hero leads is the group's to draw. The cost is one lookup for each creature of the ring.</summary>
    public IReadOnlyList<(string Entity, AreaObjectRecord Row)> Here(GameSessionOwner session)
    {
        ArgumentNullException.ThrowIfNull(session);
        for (var i = _waiting.Count - 1; i >= 0; i--)
        {
            if (AreaCompanionPlacement.StandingCell(session, _map, _waiting[i].Entity) is not { } cell || !_core.Contains((cell.X >> 6, cell.Y >> 6)) || WorldAssembly.Leads(session, _waiting[i].Entity)) continue;
            _here.Add(_waiting[i]);
            _waiting.RemoveAt(i);
        }
        return _here;
    }

    /// <summary>The body of such a creature on its first cell, from the art its row names (<paramref name="art"/>), as the plan would have made it there; the AI host's movers and the fallen poses take it to where the creature is.
    /// The visual is the creature's own, as it carries the pixel offset of its map data.</summary>
    public static (AreaDrawCommand Command, AreaVisualRecord Visual) Body(AreaChart chart, AreaObjectRecord row, AreaVisualRecord art)
    {
        ArgumentNullException.ThrowIfNull(chart); ArgumentNullException.ThrowIfNull(row); ArgumentNullException.ThrowIfNull(art);
        var (offsetX, offsetY) = AreaBodyStand.MapOffset(row);
        var visual = art with { Key = art.Key with { Object = row.Key }, ObjectOffsetX = offsetX, ObjectOffsetY = offsetY };
        var flat = (row.EffectiveFields.FirstOrDefault(field => field.Slot == AreaHoverIndex.FlagsSlot && field.Presence == AreaPresence.Value)?.Number ?? 0) is var flags && (flags & 0x4) != 0;
        return (AreaScenePlan.PlaceRow(chart, row, visual, flat), visual);
    }
}
