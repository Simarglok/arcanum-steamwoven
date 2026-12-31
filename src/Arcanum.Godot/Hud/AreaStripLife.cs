using Arcanum.Presentation.Hud;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// The beat of a living bottom strip: once a drawn frame it gives the strip's glow, the liquids and the experience line the time and how far it moved on. It follows the real time of the frames, also while the game is paused, as
/// nothing of the world depends on it; with <see cref="StripGlow.Clock"/> set, the time is what that clock says, so a check draws the same picture again. It stands still while the animation is off or the strip is not seen.
/// (ARC-UI-6780)
/// </summary>
internal sealed partial class AreaStripLife : Node
{
    /// <summary>The time in seconds, and the seconds since the last beat.</summary>
    internal event Action<double, double>? Beat;

    internal double Now { get; private set; }

    public AreaStripLife() => Name = "Life";

    public override void _Ready() => SetProcess(_runs);

    private bool _runs;

    internal bool Runs
    {
        get => _runs;
        set { _runs = value; SetProcess(value); }
    }

    public override void _Process(double delta)
    {
        if (GetParent() is CanvasItem strip && !strip.IsVisibleInTree()) return;
        if (StripGlow.Clock is { } clock) { var now = clock(); (delta, Now) = (Math.Max(now - Now, 0), now); }
        else Now += delta;
        Beat?.Invoke(StripMotionRules.Place(Now), delta);
    }
}
