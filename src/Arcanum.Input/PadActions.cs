namespace Arcanum.Input;

/// <summary>The pad's buttons and triggers in one frame.</summary>
public readonly record struct PadFrame(ControllerButtons Buttons, double LeftTrigger = 0, double RightTrigger = 0);

/// <summary>
/// Turns the pad's buttons into the actions of a scheme's table (<see cref="PromptBindings"/>), so the input and the prompt come from the same row and a remap
/// moves both. A row has one button or one trigger, never a chord. A row marked as held is on while its input is down or, with
/// <see cref="PadHoldMode.Toggle"/>, from one press to the next; any other row starts once at the press.
/// </summary>
public sealed class PadActions
{
    /// <summary>A trigger counts as pressed from this deflection and as released below the lower one, so a trembling finger presses once.</summary>
    public const double TriggerPress = .5, TriggerRelease = .3;

    private readonly HashSet<string> _started = new(StringComparer.Ordinal), _ended = new(StringComparer.Ordinal), _active = new(StringComparer.Ordinal);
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

    /// <summary>One frame of the pad in hand. Only the rows of <paramref name="context"/> act, and with <paramref name="target"/> those of the world target
    /// before them on the same input. A held action whose row no longer acts goes off.</summary>
    public void Update(PromptBindings bindings, PadFrame frame, PadHoldMode holds, PromptContext context, bool target = false)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        _started.Clear(); _ended.Clear();
        var (left, right) = (Trigger(frame.LeftTrigger, _left), Trigger(frame.RightTrigger, _right));
        var pressed = _stale ? ControllerButtons.None : frame.Buttons & ~_down;
        var (leftPressed, rightPressed) = (!_stale && left && !_left, !_stale && right && !_right);
        (_down, _left, _right, _stale) = (frame.Buttons, left, right, false);

        HashSet<string>? kept = null;
        foreach (var row in bindings.Entries)
        {
            if (!Acts(row, bindings, context, target)) continue;
            var (down, press) = row.Trigger switch
            {
                PromptTrigger.Left => (left, leftPressed),
                PromptTrigger.Right => (right, rightPressed),
                _ => ((frame.Buttons & row.Button) != 0, (pressed & row.Button) != 0),
            };
            if (!row.Hold) { if (press) _started.Add(row.Id); continue; }
            var was = _active.Contains(row.Id);
            var on = holds == PadHoldMode.Toggle ? was != press : down && (was || press);
            if (on) (kept ??= new(StringComparer.Ordinal)).Add(row.Id);
            if (on && !was) _started.Add(row.Id);
        }
        foreach (var id in _active) if (kept?.Contains(id) != true) _ended.Add(id);
        _active.Clear();
        if (kept is not null) _active.UnionWith(kept);
    }

    /// <summary>Another device, scheme or game: every held action is off, and an input still down starts nothing.</summary>
    public void Reset()
    {
        _started.Clear(); _ended.Clear(); _active.Clear();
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
