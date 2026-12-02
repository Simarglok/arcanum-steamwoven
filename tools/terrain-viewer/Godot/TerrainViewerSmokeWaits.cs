using Godot;

namespace Arcanum.TerrainViewer;

public partial class TerrainViewerApp
{
    /// <summary>
    /// True while a smoke wait on real time or on a background read may go on: such a wait is bounded by the clock, never by a count of frames
    /// (#3464, #3466), because native smokes run uncapped and a count of frames then runs out before the time it waits for has passed. The first
    /// call with <paramref name="giveUpAt"/> 0 starts the bound; the bound only ends a wait that will not end, and the caller's check after the
    /// loop then fails the stage.
    /// </summary>
    private static bool SmokeWaiting(ref long giveUpAt, long boundMs = 60_000)
    {
        var now = (long)Time.GetTicksMsec();
        if (giveUpAt == 0) giveUpAt = now + boundMs;
        return now < giveUpAt;
    }
}
