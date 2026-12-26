namespace Arcanum.TerrainViewer;

/// <summary>Why a window is asked to close.</summary>
internal enum WindowCloseReason
{
    /// <summary>Another window of the interface opens, or a right press on the bars ends the open one.</summary>
    OtherWindowOpens,
    /// <summary>A save is about to be loaded; the load may still fail.</summary>
    GameLoads,
}

/// <summary>
/// A window of the game as the client sees it: it closes itself and answers what happens to the scene behind it. A window is a class of its own that gets the
/// <see cref="ViewerScene"/> and one port, never the client or the running game's owner. No answer has a default, so a new window has to think of each; an empty
/// one says why. The client calls everything else (the frame, the keys, the bars) by name, at its written place: docs/architecture/code-structure.md.
/// </summary>
internal interface IViewerWindow
{
    bool IsOpen { get; }

    /// <summary>Called only while the window is open. One that stays open for this reason does nothing.</summary>
    void Close(WindowCloseReason reason);

    /// <summary>
    /// The map on screen goes away, for a load, a failure or the end of the program. The game may go on, on another map. Not called when the hero walks between
    /// the Crash Site and its cave: both stay loaded, and the scene takes the other map and a new walk session.
    /// </summary>
    void SceneClosed();

    /// <summary>
    /// Another game took over without a load of a map. The old one has ended; <see cref="ViewerScene"/> already holds the new one, its walker and its map, which
    /// is the same one, or the other one of the Crash Site and its cave.
    /// </summary>
    void SessionReplaced();

    /// <summary>The same game goes on, on the same map, in another part of it; the old part is going away.</summary>
    void MapWindowMoved();
}

/// <summary>The windows in the common shape, in the order in which they close and hear of the scene. For nothing else.</summary>
internal sealed class ViewerWindows(params IViewerWindow[] windows)
{
    private readonly IViewerWindow[] _windows = windows;

    public void Close(WindowCloseReason reason) { foreach (var window in _windows) if (window.IsOpen) window.Close(reason); }
    public void SceneClosed() { foreach (var window in _windows) window.SceneClosed(); }
    public void SessionReplaced() { foreach (var window in _windows) window.SessionReplaced(); }
    public void MapWindowMoved() { foreach (var window in _windows) window.MapWindowMoved(); }
}
