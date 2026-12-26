using Arcanum.Simulation;

namespace Arcanum.World;

/// <summary>
/// ARC-UI-3740 (ledger IB7, IB9–IB11): the compact interface's message popup, where a message goes while F10 has hidden the interface
/// bar (0x568D20: a 385 × 84 container at (210, 479) of the 800 × 600 screen, filled (5, 5, 5) and outlined (9, 9, 9)). Whatever the
/// message window would draw there is drawn here, shifted by <see cref="ContentOffsetY"/>, without the window's background art or its
/// scroll areas; a hovered object's window and a pane's hover text are drawn here too (ARC-UI-3912). It goes after <see cref="DurationMilliseconds"/> of real time, at a dialog's start, and when the bar is shown again; a
/// draw during a dialog shows nothing and nothing shows it afterwards. Technical fix in both rule modes: the original's timer cancel
/// searches the wrong event kind and never removes anything, so it goes 3 s after the oldest pending draw; here every draw restarts the
/// time. Not saved. Godot-free, one thread.
/// </summary>
public sealed class AreaMessagePopup
{
    /// <summary>The container on the 800 × 600 screen (the window record at 0x5CA198).</summary>
    public static readonly (int X, int Y, int Width, int Height) Window = (210, 479, 385, 84);
    /// <summary>The container's fill and its 1 px outline.</summary>
    public const byte FillLevel = 5, OutlineLevel = 9;
    /// <summary>The time of the timer event the draw adds (0x57D370 with 3000 ms, real-time clock: it runs while paused).</summary>
    public const int DurationMilliseconds = 3000;
    /// <summary>A place of the message window drawn in the popup lies this far from where the bar draws it: the callers subtract (210, 59)
    /// from their place in the bottom strip (at y 441), and the container is at (210, 479).</summary>
    public const int ContentOffsetY = -21;

    /// <summary>A hovered critter's portrait lies one pixel further left than the icon of the same place (0x5561D0 subtracts 211, not 210).</summary>
    public const int PortraitOffsetX = -1;

    private long _until;

    /// <summary>The entry the popup shows; null while it is hidden or shows a pane's text.</summary>
    public AreaMessageEntry? Entry { get; private set; }
    /// <summary>ARC-UI-3912: a pane's hover text the popup shows (the bar mode and the name); null while it is hidden or shows an entry.</summary>
    public (int Mode, string Name)? PaneName { get; private set; }
    /// <summary>Whether the popup shows anything.</summary>
    public bool Up => Entry is not null || PaneName is not null;

    /// <summary>A message was drawn at <paramref name="nowMilliseconds"/> (a real-time clock). While the bar is shown it is the bar's;
    /// during a dialog (0x567400) the popup stays hidden.</summary>
    [OriginalFunction(0x568D20, OriginalFunctionScope.Partial)]
    public void Draw(AreaMessageEntry entry, long nowMilliseconds, bool barHidden, bool dialog)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (!barHidden || dialog) { Hide(); return; }
        Entry = entry;
        PaneName = null;
        _until = nowMilliseconds + DurationMilliseconds;
    }

    /// <summary>ARC-UI-3912 (ledger IB17): a pane's hover text was drawn over a hidden bar: as <see cref="Draw"/>, with the name in the mode's
    /// text area in place of an entry.</summary>
    public void DrawPaneName((int Mode, string Name) pane, long nowMilliseconds, bool barHidden, bool dialog)
    {
        if (!barHidden || dialog) { Hide(); return; }
        Entry = null;
        PaneName = pane;
        _until = nowMilliseconds + DurationMilliseconds;
    }

    /// <summary>The state now: the popup goes when its time is up, when the bar is back (the compact interface is destroyed), while a
    /// dialog runs (the dialog mode's enter hides it) and when the message window no longer shows its entry or pane name (a clear).</summary>
    public void Step(AreaMessageEntry? shown, long nowMilliseconds, bool barHidden, bool dialog, (int Mode, string Name)? shownPane = null)
    {
        if (!Up) return;
        if (!barHidden || dialog || nowMilliseconds >= _until || (Entry is not null ? !ReferenceEquals(shown, Entry) : shownPane != PaneName)) Hide();
    }

    /// <summary>ARC-UI-3912 (0x553A70): the pointer left the hovered object onto nothing: the popup goes at once, whatever it shows.</summary>
    [OriginalFunction(0x553A70, OriginalFunctionScope.Partial)]
    public void ObjectLeft() => Hide();

    /// <summary>Hides the popup (0x568F20).</summary>
    [OriginalFunction(0x568F20, OriginalFunctionScope.Full)]
    public void Hide() { Entry = null; PaneName = null; }
}
