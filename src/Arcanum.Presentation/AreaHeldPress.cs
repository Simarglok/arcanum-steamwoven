using Arcanum.Simulation.Goals;

namespace Arcanum.Presentation;

/// <summary>How a button of the original's button library answers a press record (0x538220, ledger GB3, IW48).</summary>
public enum AreaPressKind
{
    /// <summary>A push button: held from the press to the release; each press record over it is posted again.</summary>
    Push,
    /// <summary>A member of a radio group: it changes on the press and is never held; the chosen one ignores a press.</summary>
    Radio,
    /// <summary>Not a button (a hover region): a press on it is a press on nothing.</summary>
    None,
}

/// <summary>The press rule of the original's button layer (0x538220).</summary>
public static class AreaPressRules
{
    /// <summary>Whether a press record over a button raises its press event: the held push button alone while one is held, any button while none is. A repeat of a held button (0x4FF5A0) is a press record like the first.</summary>
    [OriginalFunction(0x538220, OriginalFunctionScope.Partial)]
    public static bool Posts(AreaPressKind kind, bool anyHeld, bool heldHere) => anyHeld ? heldHere : kind != AreaPressKind.None;
}

/// <summary>
/// ARC-UI-5430: the pressed state of one view whose buttons act on the press, Godot-free. The polled mouse (0x4FF5A0) posts the press record of a held left button again once more than 250 ms have passed since its last record, at the pointer's
/// place at that moment; the button layer (0x538220) does not tell a repeat from a press. So the held push button under the pointer is pressed again; off it nothing is pressed, another button included; back on it the next due repeat presses it.
/// A press that began on nothing presses the button the pointer has been dragged onto at the next repeat.
/// </summary>
public sealed class AreaHeldPress<THit>(Func<THit, AreaPressKind> kind) where THit : struct, IEquatable<THit>
{
    private readonly Func<THit, AreaPressKind> _kind = kind ?? throw new ArgumentNullException(nameof(kind));
    private long _stamp;

    /// <summary>The mouse button is down and its repeats come.</summary>
    public bool Down { get; private set; }

    /// <summary>The held push button.</summary>
    public THit? Held { get; private set; }

    /// <summary>The left button went down over <paramref name="at"/>: the button that gets the press event, or null.</summary>
    public THit? Press(THit? at, long now)
    {
        (Down, Held, _stamp) = (true, null, now);
        return Record(at);
    }

    /// <summary>One frame with the pointer over <paramref name="at"/>: the button a due repeat presses, or null. A late frame gives one repeat, never several.</summary>
    public THit? Poll(THit? at, long now) => Poll(at, now, out _);

    /// <summary>As <see cref="Poll(THit?, long)"/>; <paramref name="recorded"/>: the repeat was due, so what reads the raw press record (a scroll bar's track, ARC-UI-5598) gets it too, whatever is held.</summary>
    public THit? Poll(THit? at, long now, out bool recorded)
    {
        recorded = Down && HeroInputRules.HeldRepeatDue(now - _stamp);
        if (!recorded) return null;
        _stamp = now;
        return Record(at);
    }

    /// <summary>The left button came up: the held push button when the pointer is on it (it gets the release event), else null.</summary>
    public THit? Release(THit? at)
    {
        var held = Held;
        Drop();
        return held is { } hit && at is { } over && hit.Equals(over) ? held : null;
    }

    /// <summary>The held button was destroyed while the mouse button stays down: the next repeat is a first press of whatever is under the pointer.</summary>
    public void Forget() => Held = null;

    /// <summary>Nothing is held and no repeat comes until the next press (the window closed, lost the focus, or the press has done its one step).</summary>
    public void Drop() => (Down, Held) = (false, null);

    private THit? Record(THit? at)
    {
        if (at is not { } hit) return null;
        var answer = _kind(hit);
        if (!AreaPressRules.Posts(answer, Held is not null, Held is { } held && held.Equals(hit))) return null;
        if (answer == AreaPressKind.Push) Held = hit;
        return hit;
    }
}
