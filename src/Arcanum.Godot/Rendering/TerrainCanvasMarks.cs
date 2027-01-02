using Arcanum.Data.Area;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// The marks of a fight among the bodies of the world: one child of the canvas that stands between the last shadow and the first standing body.
public partial class TerrainCanvas
{
    private Node2D? _groundMarks;

    /// <summary>What is drawn on the ground, over the shadows and under all that stands (<see cref="AreaDrawLayers.Marks"/>). The canvas frees it with itself.</summary>
    internal Node2D? GroundMarks
    {
        get => _groundMarks;
        set
        {
            if (ReferenceEquals(_groundMarks, value)) return;
            if (_groundMarks is { } old) { RemoveChild(old); old.QueueFree(); }
            _groundMarks = value;
            if (value is null) return;
            AddChild(value);
            InvalidateAreaView();
        }
    }

    /// <summary>How many items of the world are drawn before the marks; for the tests, which ask the real order of the children.</summary>
    internal int ItemsUnderMarksForSelfTest => _groundMarks is not { } marks ? -1 : _areaItems.Take(_areaActive).Count(item => item.GetIndex() < marks.GetIndex());

    /// <summary>The layers of the last submission.</summary>
    internal AreaDrawLayers DrawnLayers { get; private set; }

    // The items keep their places; only the marks go to theirs, when it is another one.
    private void PlaceGroundMarks()
    {
        if (_groundMarks is not { } marks || _areaItems.Count == 0) return;
        var under = Math.Min(DrawnLayers.Marks, _areaItems.Count);
        var (at, place) = (marks.GetIndex(), under < _areaItems.Count ? _areaItems[under].GetIndex() : _areaItems[^1].GetIndex() + 1);
        // Taken out of its old place, what follows it moves down by one.
        if (at < place) place--;
        if (at != place) MoveChild(marks, place);
    }

    /// <summary>Told after each submission, when the items have their bodies and the marks of the ground their place.</summary>
    internal Action? BodiesDrawn { get; set; }

    /// <summary>The item that draws an object among the bodies, standing or lying, in the last submission; null when none does.</summary>
    internal AreaDrawItem? DrawnBody(AreaObjectKey key)
    {
        for (var index = DrawnLayers.MaskEnd; index < StandingEnd; index++) if (_areaItems[index].Command is { Shadow: false } command && command.Identity == key) return _areaItems[index];
        return null;
    }

    private int StandingEnd => Math.Min(DrawnLayers.ShadowEnd + DrawnLayers.Standing, Math.Min(_areaActive, _areaItems.Count));

    /// <summary>What stands, from the farthest to the nearest.</summary>
    /// <param name="after">Only what is drawn after this item; null: all.</param>
    internal IEnumerable<AreaDrawItem> StandingBodies(AreaDrawItem? after = null)
    {
        for (var index = after is null ? DrawnLayers.ShadowEnd : Math.Max(DrawnLayers.ShadowEnd, _areaItems.IndexOf(after) + 1); index < StandingEnd; index++) yield return _areaItems[index];
    }

    /// <summary>Puts a mark right after the item, over what it draws; null: over all that stands. The last one that is put to an item is the lowest.</summary>
    internal void PutOver(Node2D mark, AreaDrawItem? item)
    {
        if ((item ?? (StandingEnd > 0 ? _areaItems[StandingEnd - 1] : null)) is not { } under) return;
        if (mark.GetParent() is null) AddChild(mark);
        var (at, place) = (mark.GetIndex(), under.GetIndex());
        if (at > place) place++;
        if (at != place) MoveChild(mark, place);
    }

    /// <summary>Puts a mark right before the item, under what it draws.</summary>
    internal void PutUnder(Node2D mark, AreaDrawItem item)
    {
        if (mark.GetParent() is null) AddChild(mark);
        var (at, place) = (mark.GetIndex(), item.GetIndex());
        if (at < place) place--;
        if (at != place) MoveChild(mark, place);
    }
}
