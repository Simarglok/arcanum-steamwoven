using System;
using System.Collections.Generic;
using Arcanum.Data.Area;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// What the hero's place in a town writes into the session, asked once a frame: the sector he comes to stand in makes its area known (<see cref="TownSectorDiscovery"/>), and the town-map
/// tile under him is revealed (WM78: one tile, no radius; a cell outside the town's picture reveals nothing). The town files open in the background: while they are
/// <paramref name="opening"/> the cell is asked again next frame, so that a hero standing still does not miss its tile.
/// </summary>
internal sealed class ViewerTownWalk(Func<AreaTownMapSource?> files, Func<bool> opening)
{
    private readonly TownSectorDiscovery _discovery = new();
    private (ObjectMark? Session, long X, long Y, int Town) _revealed;

    /// <summary>The hero stands at <paramref name="at"/> on the shown map; <paramref name="data"/> is null while the world-map data is still read.</summary>
    public void Stand(GameSessionOwner session, int map, IReadOnlyList<AreaSectorRecord> sectors, (long X, long Y) at, AreaWorldMapData? data)
    {
        if (_discovery.Stand(session, map, sectors, new(at.X, at.Y), data) is > 0 and var area) GD.Print($"town walked into: area {area} discovered at ({at.X},{at.Y})");
        var number = AreaPcTownMap.At(sectors, at.X, at.Y);
        var here = (ObjectMark.Of(session), at.X, at.Y, number);
        if (_revealed == here) return;
        var source = number > 0 ? files() : null;
        if (number > 0 && source is null && opening()) return;
        _revealed = here;
        if (source?.Prepare(number) is not { } plan || AreaTownMapLayout.CellOf(plan.Info, at.X, at.Y) is not { } cell) return;
        var result = session.RevealTownMapCell(session.Version, number, cell);
        if (result.Disposition == GameSessionDisposition.Changed) GD.Print($"ARC-WORLD-122 town map {number} cell {cell} revealed at ({at.X},{at.Y})");
        else if (result.Disposition == GameSessionDisposition.Rejected) GD.Print($"ARC-WORLD-122 town map {number} cell {cell} refused: {result.Failure}");
    }
}
