using Arcanum.Simulation.Goals;

namespace Arcanum.Presentation;

/// <summary>
/// ARC-UI-5598 (ledger ALP16, CHW29): the press records on a scroll bar outside its arrows (0x580B10), Godot-free. The widget reads every raw press record, the repeats of a held button (0x4FF5A0) included, while no thumb drag is on: over the thumb it
/// starts the drag, above or below it pages towards the pointer. A page can pass the pointer: the original's next repeat pages back, and so on in turn; Steamwoven pages no more until the release.
/// </summary>
public sealed class AreaScrollTrackHold
{
    private int _direction;
    private bool _passed;

    /// <summary>A press record at (<paramref name="x"/>, <paramref name="y"/>): <paramref name="first"/> the press itself, else a repeat. <paramref name="turnsBack"/>: a held track pages back when a page passed the pointer (the Original rules).
    /// True when the point is on the thumb or the track.</summary>
    [OriginalFunction(0x580B10, OriginalFunctionScope.Partial)]
    public bool Record(AreaSheetScrollBar bar, int x, int y, bool first, bool turnsBack)
    {
        ArgumentNullException.ThrowIfNull(bar);
        if (first) (_direction, _passed) = (0, false);
        if (bar.Dragging) return true;
        var part = bar.PartAt(x, y);
        if (part == AreaSheetScrollBar.Part.Thumb) { bar.BeginDrag(y); return true; }
        if (part is not (AreaSheetScrollBar.Part.AboveThumb or AreaSheetScrollBar.Part.BelowThumb)) return false;
        var direction = part == AreaSheetScrollBar.Part.AboveThumb ? -1 : 1;
        _passed |= _direction == -direction;
        if (_passed && !turnsBack) return true;
        _direction = direction;
        bar.PressTrack(above: direction < 0);
        return true;
    }
}
