using System.Globalization;

namespace Arcanum.Presentation.Movies;

/// <summary>How far the first main menu is while the start-up screen covers the game.</summary>
public enum StartupMenuState
{
    /// <summary>No menu yet, and something is loading that brings one (or a failure).</summary>
    Loading,
    /// <summary>The menu stands, but pictures of it are still being made.</summary>
    Unfinished,
    /// <summary>The menu stands with everything it draws.</summary>
    Whole,
    /// <summary>No menu comes: the start failed, or it has none.</summary>
    None,
}

/// <summary>Decides when the loading picture may leave the screen: once the menu under it has been drawn whole. The cover hides the menu but the engine draws it, so what the first draw reads and
/// compiles happens under the picture. (ARC-UI-7038)</summary>
public sealed class StartupMenuHold
{
    /// <summary>Calls with the menu whole before the release: the menu made before the first of them is drawn after it, and once more with what that first draw asked for.</summary>
    public const int WholeCalls = 3;

    /// <summary>A menu that stands is shown after this long although a picture of it is not ready: it can be used without.</summary>
    public const double UnfinishedLimitMilliseconds = 5000;

    private int _whole;
    private double _unfinished;

    /// <summary>The picture may go; it stays so until <see cref="Reset"/>.</summary>
    public bool Released { get; private set; }

    public void Reset() { (_whole, _unfinished, Released) = (0, 0, false); }

    /// <summary>One frame that something else covers, a movie: a menu drawn whole under it needs no picture after it.</summary>
    public void Watch(StartupMenuState menu) => _whole = menu == StartupMenuState.Whole ? _whole + 1 : 0;

    /// <summary>One frame; true when the picture may go.</summary>
    public bool Frame(StartupMenuState menu, double milliseconds)
    {
        if (Released) return true;
        Watch(menu);
        _unfinished = menu == StartupMenuState.Unfinished ? _unfinished + Math.Max(0, milliseconds) : _unfinished;
        return Released = menu == StartupMenuState.None || _whole >= WholeCalls || _unfinished >= UnfinishedLimitMilliseconds;
    }
}

/// <summary>The steps of a start by name and time, for the log: when each ended, how long it took and what was on the screen meanwhile; and every frame that took long. A report from another
/// machine then shows where its start spends the time. (ARC-UI-7038)</summary>
public sealed class StartupTimes(Func<double> now, Action<string> print)
{
    /// <summary>A frame longer than this gets a line.</summary>
    public const double LongFrameMilliseconds = 250;

    /// <summary>The frames still watched after the menu is on the screen.</summary>
    public const int FramesAfter = 120;

    private double _last, _frame;
    private int _after = -1;
    private string _screen = "nothing";

    public bool Running { get; private set; }

    public void Begin()
    {
        (Running, _last, _after) = (true, now(), -1);
        _frame = _last;
        print($"start-up begins at={Text(_last)}");
    }

    /// <summary>The step <paramref name="name"/> ended; it took the time since the step before it.</summary>
    public void Step(string name, string screen)
    {
        if (!Running) return;
        var at = now();
        print($"start-up step={name} ms={Text(at - _last)} at={Text(at)} screen={screen}");
        _last = at;
    }

    /// <summary>The menu is on the screen, or the start ended without one.</summary>
    public void Shown(string what, string screen)
    {
        if (!Running || _after >= 0) return;
        Step(what, screen);
        _after = FramesAfter;
    }

    /// <summary>One frame of the start, and of the short time after it. It is timed by the clock: the engine's own frame time is cut off at about 150 ms.</summary>
    public void Frame(string screen)
    {
        if (!Running) return;
        var milliseconds = now() - _frame;
        _frame += milliseconds;
        if (milliseconds > LongFrameMilliseconds) print($"start-up long frame ms={Text(milliseconds)} at={Text(_frame)} screen={_screen}");
        _screen = screen; // what the next frame's work finds on the screen
        if (_after > 0 && --_after == 0) Running = false;
    }

    public void Stop() => Running = false;

    private static string Text(double value) => value.ToString("0", CultureInfo.InvariantCulture);
}
