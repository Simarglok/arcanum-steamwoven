using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-RENDER-027 native census (the "census" map-smoke stage, run only when named, on a map-mode start), since ARC-DEV-4416 a windowed
// SAMPLE of three maps: the main world map (a window around its map-list start), the Crash Site cave and K'na Tha (the largest interior).
// The game-state half of the census (the spawn rule, step evidence with no Unknown cell, object or edge but the edges Unknown by contract,
// the window centre, load, heap and working-set budgets) runs for every map of the catalogue without the window in
// AreaMapCensusRealDataTests. What needs the window stays here: each sampled map opens through the ordinary map load, publishes with no
// failure (texture and art preparation included), draws a frame with visible draw commands and keeps the frame periods of the seven frames
// after the publication's first within the frame budget. A load that fails is recorded for its map and the sample goes on.
public partial class TerrainViewerApp
{
    // About two to three times the slowest frame period observed over five runs (121-169 ms, once 301 ms; the owner's Mac, 2026-10-21): the
    // budget bounds stalls (a visible window; frames are paced at the display rate and other processes move them), not a frame rate.
    internal const long CensusFrameBudgetMs = 750;
    private const int CensusFrames = 8;
    // The sampled maps of the windowed census (the catalogue names; a missing one fails the stage).
    private static readonly string[] CensusSample = ["Arcanum1-024-fixed", "crash site cave", "k'na tha"];
    private bool _censusLoading;
    private string? _censusLoadFailure;

    /// <summary>While the census loads a map, a load failure is recorded for that map instead of ending the native smoke.</summary>
    private bool CensusLoadFailed(string frontier)
    {
        if (!_censusLoading) return false;
        _censusLoadFailure = frontier;
        GD.Print("ARC-RENDER-027 census load failed " + frontier);
        return true;
    }

    private async Task RunAreaMapCensusAsync()
    {
        if (_readyMapName is null) throw new InvalidOperationException("AREA_MAP_CENSUS_NOT_MAP_MODE");
        var origin = _arguments!;
        var catalogue = AreaMapCensus.Maps(origin);
        var failures = new List<string>(); var passed = 0;
        var maps = new List<AreaMapCensus.Entry>();
        foreach (var name in CensusSample)
        {
            if (catalogue.FirstOrDefault(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && m.Openable) is { } found) maps.Add(found);
            else failures.Add($"{name}: NOT_IN_CATALOGUE");
        }
        long maxLoad = 0, maxFrame = 0;
        try
        {
            foreach (var entry in maps)
            {
                GD.Print("ARC-RENDER-027 census map BEGIN " + entry.Name);
                var next = origin with { AreaMapName = entry.Name, AreaMapSector = null, AreaMapArrival = null };
                var clock = System.Diagnostics.Stopwatch.StartNew();
                _censusLoading = true; _censusLoadFailure = null;
                try { await StartLoadAsync(next, false); }
                finally { _censusLoading = false; }
                var loadMs = clock.ElapsedMilliseconds;
                if (_exiting) return;
                string? failure; object row;
                if (_censusLoadFailure is not null || !SameMapName(_readyMapName, entry.Name) || _readyArea is not { } area || _worldActor.Session is not AreaGridSession)
                {
                    // A failure after the publication (a session refused while the scene binds) fails the map too.
                    failure = (_censusLoadFailure is null ? "NOT_PUBLISHED " : "LOAD_FAILED ") + (_censusLoadFailure ?? "no failure reported");
                    row = new { entry.Name, LoadMs = loadMs, Failure = failure };
                }
                else
                {
                    _arguments = next;
                    var frames = new List<long>();
                    for (var i = 0; i < CensusFrames; i++)
                    {
                        var frame = System.Diagnostics.Stopwatch.StartNew();
                        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                        frames.Add(frame.ElapsedMilliseconds);
                    }
                    var visible = _canvas!.AreaVisibleCount;
                    var frameMax = frames.Skip(1).Max(); // the first period after a publication carries its upload
                    failure = visible <= 0 ? "NOTHING_DRAWN" : frameMax > CensusFrameBudgetMs ? $"FRAME_BUDGET {frameMax}" : null;
                    maxLoad = Math.Max(maxLoad, loadMs); maxFrame = Math.Max(maxFrame, frameMax);
                    row = new { entry.Name, LoadMs = loadMs, FirstFrameMs = frames[0], FrameMaxMs = frameMax, VisibleCommands = visible, Bodies = area.Plan.DrawableBodies, Failure = failure };
                }
                GD.Print("ARC-RENDER-027 census map " + (failure is null ? "PASS " : "FAIL ") + System.Text.Json.JsonSerializer.Serialize(row));
                if (failure is null) passed++;
                else failures.Add($"{entry.Name}: {failure}");
            }
        }
        finally { _arguments = origin; } // the run ends on the last sampled map with the start map's arguments, and quits
        var summary = System.Text.Json.JsonSerializer.Serialize(new { Sampled = CensusSample.Length, Passed = passed, MaxLoadMs = maxLoad, MaxFrameMs = maxFrame,
            Budgets = new { FrameMs = CensusFrameBudgetMs }, Failures = failures, Parity = "NOT_APPLICABLE (a viewer census)" });
        if (failures.Count > 0)
        {
            GD.Print("ARC-RENDER-027 smoke detail " + summary);
            throw new InvalidOperationException("AREA_MAP_CENSUS_FAILED");
        }
        GD.Print("ARC-RENDER-027 native-smoke census PASS " + summary);
    }
}
