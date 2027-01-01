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
}
