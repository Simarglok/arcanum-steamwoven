using GamepadLab.Core;

namespace Arcanum.Input;

/// <summary>The pad's buttons, triggers and sticks in one frame.</summary>
public readonly record struct PadFrame(ControllerButtons Buttons, double LeftTrigger = 0, double RightTrigger = 0)
{
    public Vec2 LeftStick { get; init; }
    public Vec2 RightStick { get; init; }
}

/// <summary>
/// Turns the pad's buttons into the actions of a scheme's table (<see cref="PromptBindings"/>), so the input and the prompt come from the same row and a remap
/// moves both. A row has one button or one trigger, never a chord. A row marked as held is on while its input is down or, with
/// <see cref="PadHoldMode.Toggle"/>, from one press to the next; any other row starts once at the press. A row with a held action starts when its button is let
/// go, unless the held action started first, and so does a row that asks for it (<see cref="PromptEntry.AtRelease"/>); with <see cref="PadHoldMode.Toggle"/> nothing has to be held, so it starts at the press and its held action needs
/// another row, unless the row is marked as <see cref="PromptEntry.HeldToggles"/>.
/// </summary>
public sealed class PadActions
{
    /// <summary>A trigger counts as pressed from this deflection and as released below the lower one, so a trembling finger presses once.</summary>
    public const double TriggerPress = .5, TriggerRelease = .3;
    /// <summary>A held action starts after this many seconds, unless its row names another time.</summary>
    public const double HeldAfter = .45;

    private readonly HashSet<string> _started = new(StringComparer.Ordinal), _ended = new(StringComparer.Ordinal), _active = new(StringComparer.Ordinal);
    // The rows with a held action whose button is down since a press of theirs: the seconds so far, or -1 once the held action started, and its time.
    private readonly Dictionary<string, (double Seconds, double After)> _pressed = new(StringComparer.Ordinal);
    private ControllerButtons _down;
    private bool _left, _right;
    // After a reset an input that is still down belongs to what was before: it presses nothing until it is let go.
    private bool _stale = true;

    /// <summary>The action began in this frame: a press, or a held action that came on.</summary>
    public bool Started(string id) => _started.Contains(id);
    /// <summary>The held action is on.</summary>
    public bool Active(string id) => _active.Contains(id);
    /// <summary>The held action went off in this frame.</summary>
    public bool Ended(string id) => _ended.Contains(id);

    /// <summary>How far the button of a row with a held action is on its way to it, 0 to 1.</summary>
    public double HeldProgress(string id) => _pressed.TryGetValue(id, out var held) && held.Seconds > 0 ? Math.Min(1, held.Seconds / held.After) : 0;

    /// <summary>One frame of the pad in hand. Only the rows of <paramref name="context"/> act, and with <paramref name="target"/> those of the world target
    /// before them on the same input. A held action whose row no longer acts goes off.</summary>
    /// <param name="seconds">Since the last frame; a row with a <see cref="PromptEntry.HeldId"/> needs it.</param>
    public void Update(PromptBindings bindings, PadFrame frame, PadHoldMode holds, PromptContext context, bool target = false, double seconds = 0)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        Update(bindings.Entries.Where(row => Acts(row, bindings, context, target)), frame, holds, seconds);
    }

    /// <summary>One frame, <paramref name="seconds"/> after the last one, for the rows that can act now. Of two rows on one input the first acts.</summary>
    public void Update(IEnumerable<PromptEntry> rows, PadFrame frame, PadHoldMode holds, double seconds)
    {
        ArgumentNullException.ThrowIfNull(rows);
        _started.Clear(); _ended.Clear();
        var (left, right) = (Trigger(frame.LeftTrigger, _left), Trigger(frame.RightTrigger, _right));
        var pressed = _stale ? ControllerButtons.None : frame.Buttons & ~_down;
        var (leftPressed, rightPressed) = (!_stale && left && !_left, !_stale && right && !_right);
        (_down, _left, _right, _stale) = (frame.Buttons, left, right, false);

        HashSet<string> kept = new(StringComparer.Ordinal), waiting = new(StringComparer.Ordinal);
        var taken = new List<PromptEntry>();
        foreach (var row in rows)
        {
            if (!row.HasPadInput || taken.Any(row.SameInput)) continue;
            taken.Add(row);
            var (down, press) = row.Trigger switch
            {
                PromptTrigger.Left => (left, leftPressed),
                PromptTrigger.Right => (right, rightPressed),
                _ => ((frame.Buttons & row.Button) != 0, (pressed & row.Button) != 0),
            };
            if (row.HeldToggles && holds == PadHoldMode.Toggle)
            {
                if (Run(row, press, seconds)) waiting.Add(row.Id);
                continue;
            }
            if (_pressed.ContainsKey(row.Id) || (press && (row.HeldId is not null || row.AtRelease) && holds == PadHoldMode.Hold))
            {
                if (Wait(row, down, press, seconds)) waiting.Add(row.Id);
                continue;
            }
            if (!row.Hold) { if (press) _started.Add(row.Id); continue; }
            var was = _active.Contains(row.Id);
            var on = holds == PadHoldMode.Toggle ? was != press : down && (was || press);
            if (on) kept.Add(row.Id);
            if (on && !was) _started.Add(row.Id);
        }
        foreach (var id in _pressed.Keys.Where(id => !waiting.Contains(id)).ToArray()) _pressed.Remove(id);
        foreach (var id in _active) if (!kept.Contains(id)) _ended.Add(id);
        _active.Clear();
        _active.UnionWith(kept);
    }

    // A row with a held action, from its press on: true while its button stays down. The tap starts at the release, the held action at its time.
    private bool Wait(PromptEntry row, bool down, bool press, double seconds)
    {
        var held = press ? 0 : _pressed[row.Id].Seconds;
        if (!down)
        {
            if (held >= 0) _started.Add(row.Id);
            return false;
        }
        if (held >= 0 && !press && row.HeldId is not null) held += seconds;
        if (held >= row.HeldAfter - 1e-9 && row.HeldId is { } other) { _started.Add(other); held = -1; }
        _pressed[row.Id] = (held, row.HeldAfter);
        return true;
    }

    // A held action whose time runs from one press to the next: true while it runs.
    private bool Run(PromptEntry row, bool press, double seconds)
    {
        var runs = _pressed.TryGetValue(row.Id, out var held) && held.Seconds >= 0;
        if (press == runs) return false;
        var now = press ? 0 : held.Seconds + seconds;
        if (now >= row.HeldAfter - 1e-9 && row.HeldId is { } other) { _started.Add(other); return false; }
        _pressed[row.Id] = (now, row.HeldAfter);
        return true;
    }

    /// <summary>What the buttons of these rows were pressed on has gone: neither the held action nor the release does anything until the next press.</summary>
    public void Miss(IEnumerable<PromptEntry> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        foreach (var row in rows) if (_pressed.TryGetValue(row.Id, out var held)) _pressed[row.Id] = (-1, held.After);
    }

    /// <summary>Other rows, the same pad: every held action is off, and what is down now starts nothing; the next press counts at once.</summary>
    public void Drop() { _started.Clear(); _ended.Clear(); _active.Clear(); _pressed.Clear(); }

    /// <summary>Another device, scheme or game: every held action is off, and an input still down starts nothing.</summary>
    public void Reset()
    {
        Drop();
        (_down, _left, _right, _stale) = (ControllerButtons.None, false, false, true);
    }

    private static bool Trigger(double value, bool was) => value >= (was ? TriggerRelease : TriggerPress);

    private static bool Acts(PromptEntry row, PromptBindings bindings, PromptContext context, bool target)
    {
        if (!row.HasPadInput) return false;
        if (row.Context == PromptContext.Target) return target;
        return row.Context == context && !(target && bindings.Entries.Any(other => other.Context == PromptContext.Target && other.SameInput(row)));
    }
}
