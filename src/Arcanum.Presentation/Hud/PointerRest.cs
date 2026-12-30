namespace Arcanum.Presentation.Hud;

/// <summary>
/// The pointer coming to rest (ledger R6452-1), as the original's polled mouse tells it to the in-game filter (0x4FF5A0, mouse event 7): once, when
/// <see cref="RestMilliseconds"/> have passed since the last move, and again only after another move. Times are milliseconds of one real-time clock. Godot-free,
/// caller-serialized.
/// </summary>
public sealed class PointerRest
{
    public const long RestMilliseconds = 36;

    private (long At, int X, int Y)? _moved;

    /// <summary>The time of the last move whose rest was not told yet; null when none is waited for.</summary>
    public long? MovedAt => _moved?.At;

    /// <summary>The pointer moved to (<paramref name="x"/>, <paramref name="y"/>): the wait for its rest starts again.</summary>
    public void Move(long now, int x, int y) => _moved = (now, x, y);

    /// <summary>The place where the pointer has come to rest, told once for each rest; null while it moves, and after the rest was told.</summary>
    public (int X, int Y)? Take(long now)
    {
        if (_moved is not { } moved || now - moved.At < RestMilliseconds) return null;
        _moved = null;
        return (moved.X, moved.Y);
    }

    /// <summary>Forgets a move whose rest was not told yet (the bars were hidden).</summary>
    public void Reset() => _moved = null;
}
