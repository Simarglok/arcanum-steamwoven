namespace Arcanum.Presentation;

/// <summary>
/// ARC-INPUT-1400: drops a mouse press that follows an accepted press of the same button within <see cref="WindowMicroseconds"/>.
/// The owner's logs (2026-11..12, about 2600 presses) show the platform delivering several distinct press events (own event ids,
/// each seen once per stage) 0.1 to 20 ms apart; the viewer handles each once, so a cast cursor cast twice. A person cannot press
/// the same button twice in 20 ms (a real double click is 60 ms or more apart), so no real click is lost. The wheel is not
/// debounced (its steps are legitimately 5 to 15 ms apart). The original has no guard (a Windows mouse never sent such a pair).
/// </summary>
public sealed class MousePressDebounce
{
    /// <summary>A press this soon after the previous accepted press of its button is a duplicate (microseconds).</summary>
    public const long WindowMicroseconds = 20_000;

    private readonly Dictionary<string, long> _lastAccepted = new();

    /// <summary>True when the press is a duplicate and must be dropped; otherwise it is remembered as the last accepted one.</summary>
    public bool IsDuplicate(string button, long microseconds)
    {
        if (_lastAccepted.TryGetValue(button, out var last) && microseconds >= last && microseconds - last < WindowMicroseconds) return true;
        _lastAccepted[button] = microseconds;
        return false;
    }
}
