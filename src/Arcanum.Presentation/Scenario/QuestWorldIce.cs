using Arcanum.Data.Audio;
using Arcanum.Simulation.Movement;
using Arcanum.World;

namespace Arcanum.Presentation.Scenario;

// The ice of the shown map, where the hero and the walkers may slip, as the viewer wires it.
public sealed partial class QuestWorld
{
    private (TileSoundTable? Table, bool Read) _tileNames;

    /// <summary>Whether the ground at a world cell of the shown map is ice.</summary>
    public bool Icy(CellCoord cell)
    {
        if (!_tileNames.Read) _tileNames = (TileSoundTable.Open(_stack).Table, true);
        return _tileNames.Table is { } tiles && AreaHeroGround.Icy(Area.Snapshot, cell, tiles);
    }

    private bool HeroSlipsOn(CellCoord cell) => Chart.ToWorld(cell) is var at && Icy(new(checked((int)at.X), checked((int)at.Y))) && AreaIceSlips.Hero(Session);

    private void NoteHeroSlip(GridAdvance advance)
    {
        if (advance.SlippedOn is null) return;
        Actions.StopRouteOnly(AreaGridSession.SlippedReason);
        Note(new("slip", "pc", Actions.Runs.FallFromSlip() ? "falls" : "stands"));
    }
}
