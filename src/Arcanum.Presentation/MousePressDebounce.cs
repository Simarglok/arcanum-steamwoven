namespace Arcanum.Presentation;

/// <summary>
/// ARC-INPUT-1400: a button that is already down cannot be pressed again, and one that is up cannot be released again. The owner's
/// logs (2026-11..12, about 2600 presses) show the platform delivering several distinct press events (own event ids, each seen once
/// per stage) 0.1 to 20 ms apart; the viewer handles each once, so a cast cursor cast twice. The rule has no time window, so it cannot
/// swallow a real click: a press after a release is always admitted, however close (two real clicks queued by one frame hitch both
/// pass). A button's state is unknown until the first press or release is seen, and an unknown state admits the event, so a press that
/// never reached the guard cannot make its release vanish. The verdict is remembered per event id, so the several nodes that ask
/// about one event get one answer. The original has no guard (a Windows mouse never sent such a pair).
/// </summary>
public sealed class MousePressDebounce
{
    /// <summary>The buttons guarded: left, right and middle (the wheel is not a held button).</summary>
    public const int Buttons = 3;

    private readonly bool?[] _down = new bool?[Buttons];
    private ulong _lastEvent;
    private bool _lastDuplicate;

    /// <summary>Forgets every button's state (window focus lost, leaving the world): a release may have been lost, and an unknown state admits the next event.</summary>
    public void Reset() { Array.Clear(_down); _lastEvent = 0; }

    /// <summary>True when the event repeats the state of its button (a press of a held button, a release of a released one) and must be dropped.</summary>
    /// <param name="button">0 left, 1 right, 2 middle.</param>
    /// <param name="pressed">True for a press, false for a release.</param>
    /// <param name="eventId">The identity of the event (0 when unknown, which is never cached).</param>
    public bool IsDuplicate(int button, bool pressed, ulong eventId)
    {
        if (eventId != 0 && eventId == _lastEvent) return _lastDuplicate;
        var duplicate = _down[button] == pressed;
        if (!duplicate) _down[button] = pressed;
        if (eventId != 0) { _lastEvent = eventId; _lastDuplicate = duplicate; }
        return duplicate;
    }
}
