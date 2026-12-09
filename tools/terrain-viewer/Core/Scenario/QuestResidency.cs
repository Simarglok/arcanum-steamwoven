using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;

namespace Arcanum.TerrainViewer.Core.Scenario;

/// <summary>
/// ARC-SCRIPT-4310: the residency and the sector cache of the shown map in the headless world, as the viewer opens them in its AI host build (<c>TerrainViewerAi.BuildAiHost</c>: <see cref="AreaResidency.Open(GameSessionOwner, AreaLoadResult, AreaInventoryMap, CellCoord?)"/>
/// before the first scheduled ticks) and touches them each frame (<see cref="AreaResidency.TouchView"/>, called by <see cref="QuestWorld.Frames"/>). With the cache a sector the hero's view leaves can be evicted and, loaded again, folds: its
/// NPCs get a first tick with the wake-up marker, whose forced waypoint and standpoint steps relocate a leaderless NPC (ledger DOC5). Opt-in: a scenario asks with <see cref="UseResidency"/> before <see cref="QuestWorld.StartAi"/>.
/// </summary>
public sealed partial class QuestWorld
{
    private bool _residencyWanted, _residencyOpened;

    /// <summary>Asks for the residency and sector cache (opened by <see cref="StartAi"/>, as the viewer's AI host build opens them).</summary>
    public void UseResidency() => _residencyWanted = true;

    private void OpenResidencyOnce()
    {
        if (!_residencyWanted || _residencyOpened) return;
        var opened = AreaResidency.Open(Session, Area, Map, HeroCell) ?? throw new InvalidOperationException("QUEST_RESIDENCY_NOT_OPENED");
        _residencyOpened = true;
        Note(new("residency", "session", $"{opened.Residency.Status} sectors {opened.Sectors} folds {opened.Arrival?.Folds.Count ?? 0}"));
    }

    private CellCoord? _viewAt;

    /// <summary>
    /// The cell whose view square the frames touch instead of the hero's own (null: the hero's), the stand-in for a hero who left: the kit's hero cannot walk across the map in a scenario, so the view square the viewer
    /// would draw around a hero far away is touched, and the hero's own sectors are no longer refreshed (drift: the hero stays where he is for the AI host's distance gate and the NPC's own rules).
    /// </summary>
    public void PanView(CellCoord? at) => _viewAt = at;

    // The folds a touch ran, as `fold` events named by the sector (x,y): marked = the first ticks carried the wake-up marker (RL8).
    private void NoteFolds(SectorTouchResult? touch)
    {
        if (touch is null) return;
        foreach (var fold in touch.Folds) Note(new("fold", $"{fold.Sector.X},{fold.Sector.Y}", $"marked={fold.Marked}"));
    }

    /// <summary>Records whether the sector of <paramref name="cell"/> is in the cache (a <c>sector</c> event named by the sector's x,y: loaded or dropped).</summary>
    public void ProbeSector(CellCoord cell)
    {
        var sector = ResidentSector.Of(cell);
        Note(new("sector", $"{sector.X},{sector.Y}", SectorLoaded(cell) switch { true => "loaded", false => "dropped", null => "no cache" }));
    }

    /// <summary>Whether the sector of <paramref name="cell"/> is in the cache (null: no cache).</summary>
    public bool? SectorLoaded(CellCoord cell) => _residencyOpened ? Session.QuerySectorLoaded(new(MapNumber), ResidentSector.Of(cell)) : null;
}
