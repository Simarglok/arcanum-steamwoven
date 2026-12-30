namespace Arcanum.TerrainViewer;

/// <summary>A press that begins an install turns the same button into Cancel, and the end of the install turns it back; the second press of a double click, a double
/// tap or a double A would undo the first. Every such button drops the presses of the first moment after it turned, whatever they came from. (ARC-DEV-6724)</summary>
/// <param name="moment">Another length of the moment, for what is no install.</param>
internal sealed class LauncherSecondPress(TimeProvider clock, TimeSpan? moment = null)
{
    /// <summary>A little more than the longest double click a system lets the player set (0.9 s on Windows).</summary>
    public static readonly TimeSpan Moment = TimeSpan.FromSeconds(1);
    private long? _turned;

    /// <summary>The button means something else from now on: the install began, or it ended.</summary>
    public void Turned() => _turned = clock.GetTimestamp();

    /// <summary>A press now still belongs to the one before the turn.</summary>
    public bool IsNow => _turned is { } turned && clock.GetElapsedTime(turned) < (moment ?? Moment);
}
