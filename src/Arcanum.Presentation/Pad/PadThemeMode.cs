using Arcanum.Input;

namespace Arcanum.Presentation.Pad;

/// <summary>What the device tells about its dark mode.</summary>
public interface IDeviceTheme
{
    /// <summary>The device tells it at all.</summary>
    bool Tells { get; }
    /// <summary>It is in dark mode now.</summary>
    bool Dark { get; }
    /// <summary>The game's window has the focus.</summary>
    bool Focused { get; }
    /// <summary>Calls back at a change of the system's look, also at one that has nothing to do with the dark mode, and on any thread.</summary>
    void Watch(Action changed);
    /// <summary>Takes the callback back.</summary>
    void StopWatching();
}

/// <summary>
/// Which theme the pad's interface has: the one the player chose, or with <see cref="PadTheme.Auto"/> the dark one while the device is in dark mode. The device is asked when Auto is chosen, in the frame after it called
/// and when the window gets the focus, never in the call itself; so a call that was missed heals itself.
/// </summary>
public sealed class PadThemeMode(IDeviceTheme device)
{
    private volatile bool _ask = true;
    private bool _watches, _stopped, _focused, _dark;

    /// <summary>The name of the theme in use, one of <see cref="PadThemes.All"/>.</summary>
    public string Theme { get; private set; } = PadThemes.Usual;

    /// <summary>The device tells whether it is in dark mode; otherwise Auto is <see cref="PadThemes.Usual"/>.</summary>
    public bool Tells => device.Tells;

    /// <summary>Once a frame.</summary>
    /// <returns>The theme is another one than before.</returns>
    public bool Follow(PadTheme chosen)
    {
        var before = Theme;
        Theme = chosen switch { PadTheme.Auto => Dark() ? PadThemes.Glass : PadThemes.Usual, PadTheme.Glass => PadThemes.Glass, _ => PadThemes.Wood };
        if (chosen != PadTheme.Auto) _ask = true;
        return Theme != before;
    }

    private bool Dark()
    {
        if (!_watches && !_stopped) { _watches = true; device.Watch(() => _ask = true); }
        var focused = device.Focused;
        if (focused && !_focused) _ask = true;
        _focused = focused;
        // The note is taken away first: a call that comes while the device is asked counts for the next frame.
        if (_ask) { _ask = false; _dark = device.Tells && device.Dark; }
        return _dark;
    }

    /// <summary>Before the game quits: with its callback still set the engine crashes then. It is never set again.</summary>
    public void Stop()
    {
        _stopped = true;
        if (!_watches) return;
        _watches = false;
        device.StopWatching();
    }
}
