namespace Arcanum.Presentation.Hud;

/// <summary>
/// The pointer coming to rest (ledger R6452-1), as the original's polled mouse tells it to the in-game filter (0x4FF5A0, mouse event 7): once, when
/// <see cref="RestMilliseconds"/> have passed since the last move, and again only after another move. The poll that finds a move tells no rest, however late it
/// comes: a frame that stalls between the move and its poll is no rest. Times are milliseconds of one real-time clock. Godot-free,
/// caller-serialized.
/// </summary>
public sealed class PointerRest
{
    public const long RestMilliseconds = 36;

    private (long At, int X, int Y)? _moved;
    private bool _found;

    /// <summary>The time of the last move whose rest was not told yet; null when none is waited for.</summary>
    public long? MovedAt => _moved?.At;

    /// <summary>The pointer moved to (<paramref name="x"/>, <paramref name="y"/>): the wait for its rest starts again.</summary>
    public void Move(long now, int x, int y) => (_moved, _found) = ((now, x, y), false);

    /// <summary>One poll, made once a frame: the place where the pointer has come to rest, told once for each rest; null while it moves (the first poll after a move only finds
    /// that move), and after the rest was told.</summary>
    public (int X, int Y)? Take(long now)
    {
        if (_moved is not { } moved) return null;
        if (!_found) { _found = true; return null; }
        if (now - moved.At < RestMilliseconds) return null;
        _moved = null;
        return (moved.X, moved.Y);
    }

    /// <summary>Forgets a move whose rest was not told yet (the bars were hidden).</summary>
    public void Reset() => _moved = null;
}
