namespace Arcanum.TerrainViewer;

/// <summary>A press that begins an install turns the same button into Cancel, so the second press of a double click, a double tap or a double A would cancel it
/// at once. Every such button drops the presses of this first moment, whatever they came from. (ARC-DEV-6724)</summary>
internal sealed class LauncherSecondPress(TimeProvider clock)
{
    /// <summary>A little more than the longest double click a system lets the player set (0.9 s on Windows).</summary>
    public static readonly TimeSpan Moment = TimeSpan.FromSeconds(1);
    private long? _began;

    /// <summary>The install began and the button shows Cancel.</summary>
    public void Began() => _began = clock.GetTimestamp();

    /// <summary>A press now still belongs to the one that began the install.</summary>
    public bool IsNow => _began is { } began && clock.GetElapsedTime(began) < Moment;
}
