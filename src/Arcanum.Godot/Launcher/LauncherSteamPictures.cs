using Arcanum.Data.Content;
using Arcanum.Data.Hd;
using Arcanum.Session.Launcher;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>The Steam pictures the launcher makes on the player's device: series D, from their own game (<see cref="SteamSeriesD"/>). No page shows them yet (#7043). (ARC-DEV-7058)</summary>
internal static class LauncherSteamPictures
{
    /// <summary>Makes or finds the four files of series D on a worker, in <c>user://steam-pictures/series-d</c>, and hands them to <paramref name="done"/> on the main thread; null means
    /// the series is not offered, and one line in the log says why. Call it on the main thread.</summary>
    /// <param name="module">The module archive of the chosen game folder.</param>
    /// <param name="pack">The HD pack the game would read, or null.</param>
    /// <param name="done">Not called when the program is closing.</param>
    public static void SeriesD(string module, HdPack? pack, Action<SteamPictureFiles?> done)
    {
        var folder = System.IO.Path.Combine(OS.GetUserDataDir(), "steam-pictures", "series-d");
        ViewerEngineTeardown.Work.Track(Task.Run(() =>
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            SteamPictureFiles? made = null;
            string detail;
            // Whoever waits is always answered, also after a fault nobody thought of.
            try { (made, detail) = Make(module, pack, folder); }
            catch (Exception error) { detail = "failed: " + error.GetType().Name; }
            if (ViewerEngineTeardown.Work.Closing) return;
            GD.Print($"ARC-DEV-7058 Steam pictures, series D: {(made is null ? "not offered" : "ready")} ({detail}) ms={clock.ElapsedMilliseconds}");
            Callable.From(() => done(made)).CallDeferred();
        }));
    }

    private static (SteamPictureFiles? Files, string Detail) Make(string module, HdPack? pack, string folder)
    {
        var found = AreaContentRoot.Discover(module);
        if (found.Status != AreaContentRootStatus.Ready) return (null, "game folder " + found.Status);
        var opened = ContentStack.OpenShared(found.Plan!);
        if (opened.Status != ContentStackStatus.Ready) return (null, "game files " + opened.Status);
        using var stack = opened.Stack!;
        var result = SteamSeriesD.FindOrMake(stack, pack, folder);
        return (result.Files, $"{result.Status}: {result.Detail}");
    }
}
