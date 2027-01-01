using Arcanum.Presentation.Movies;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>The start-up's own part of the movie screen: the loading that runs under the loading picture, how long the picture stays (docs/research/startup-loading-picture.md, SL1, SL6), and the black
/// behind everything before the movie screen opens. (ARC-UI-3507, ARC-UI-7038)</summary>
internal sealed class StartupCover
{
    private Func<Task>? _load;
    private Action? _prepare;
    private int _frames;
    private CanvasLayer? _black;
    private readonly StartupMenuHold _menu = new();

    /// <summary>The start-up queue runs: from its first movie to the main menu.</summary>
    public bool Active { get; private set; }

    /// <summary>The start-up loading has not begun: the world does not exist yet, so the frame loop only plays the movies.</summary>
    public bool LoadAwaited { get; private set; }

    /// <summary>The loading picture is on the screen.</summary>
    public bool PictureShowing { get; set; }

    /// <summary>The start-up loading, while it runs.</summary>
    public Task? LoadTask { get; set; }

    public StartupTimes Times { get; } = new(() => Time.GetTicksMsec(), line => GD.Print("ARC-UI-7038 " + line));

    public void Begin(Func<Task>? load, Action? prepare)
    {
        (_load, _prepare, LoadAwaited, Active, _frames) = (load, prepare, load is not null, true, 0);
        _menu.Reset();
    }

    public void End()
    {
        (_load, _prepare, LoadAwaited, Active, PictureShowing, LoadTask) = (null, null, false, false, false, null);
        ShowBlack(null);
    }

    /// <summary>Black behind everything of <paramref name="host"/>, where the engine's grey would be seen before the movie screen opens; null takes it away.</summary>
    public void ShowBlack(Node? host)
    {
        if (host is null) { _black?.QueueFree(); _black = null; return; }
        if (_black is not null) return;
        _black = new CanvasLayer { Name = "StartupBlack", Layer = -100 };
        var black = new ColorRect { Color = Colors.Black, MouseFilter = Control.MouseFilterEnum.Ignore };
        black.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _black.AddChild(black);
        host.AddChild(_black);
    }

    /// <summary>What comes just before the picture is picked (the HD pack choice), once.</summary>
    public void Prepare()
    {
        var prepare = _prepare; _prepare = null;
        prepare?.Invoke();
    }

    /// <summary>The picture was put on the screen: the loading starts when it has been drawn.</summary>
    public void PictureShown() { PictureShowing = true; _frames = 0; _menu.Reset(); }

    /// <summary>Starts the loading, once. <paramref name="failed"/> gives a failure its own screen.</summary>
    public void Load(Action<Exception> failed)
    {
        var load = _load; _load = null;
        LoadAwaited = false;
        if (load is null) return;
        try { LoadTask = load(); }
        catch (Exception error) when (error is not OperationCanceledException) { failed(error); }
    }

    /// <summary>One frame of a movie, which covers the menu as the picture does once the loading is done.</summary>
    public void Watch(Func<StartupMenuState> menu) { if (Active && !LoadAwaited) _menu.Watch(menu()); }

    /// <summary>One frame of the picture; true while it stays. It stays while the loading runs, with no minimum time and no key. Before a movie it then stays until the menu under it has been drawn
    /// once, else until the menu is whole.</summary>
    public bool Holds(bool movieNext, Func<StartupMenuState> menu, double milliseconds, Action<Exception> failed)
    {
        // Drawn twice before the loading takes the main thread, so the window shows it meanwhile.
        if (_load is not null)
        {
            if (++_frames < 2) return true;
            Load(failed);
            _frames = 0;
        }
        if (LoadTask is { IsCompleted: false }) return true;
        if (LoadTask is { IsFaulted: true } faulted) GD.PrintErr($"ARC-UI-3507 start-up loading FAILED: {faulted.Exception?.GetBaseException().Message}");
        LoadTask = null;
        if (movieNext) _menu.Watch(menu());
        return movieNext ? ++_frames < StartupMenuHold.WholeCalls : !_menu.Frame(menu(), milliseconds);
    }
}
