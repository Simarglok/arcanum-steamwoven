namespace Arcanum.Session;

/// <summary>
/// ARC-WORLD-5697 (ledger WO10): the pixel offset the hero stands at inside its tile (object fields 3 and 4 of the original's player character, saved with the object as any
/// critter's; an NPC's is <see cref="SessionNpcOffset"/>). The values a session holds and a save carries lie inside the tile's 80 by 40 pixel box around its centre.
/// </summary>
public static class SessionHeroOffset
{
    public const int MaxX = 40, MaxY = 20;

    /// <summary>A place inside the tile other than its centre (the centre is no offset, null).</summary>
    public static bool Valid((int X, int Y) offset) => offset != (0, 0) && offset == Inside(offset);

    /// <summary>The nearest place inside the tile's box: a second push cut half way adds to the offset the first one left, so the sum can lie beyond it.</summary>
    public static (int X, int Y) Inside((int X, int Y) offset) => (Math.Clamp(offset.X, -MaxX, MaxX), Math.Clamp(offset.Y, -MaxY, MaxY));
}

public sealed partial class GameSessionOwner
{
    // ARC-WORLD-5697 (schema 115): the hero's pixel offset as the host last recorded it for a save, or null on the tile's centre.
    private (int X, int Y)? _heroOffset;

    /// <summary>ARC-WORLD-5697: the hero's pixel offset the last save or load of this session had, or null for the tile's centre. The live one is the host's actor's: a walk or an action after the save does not
    /// change this value, so a host reads it at a load only.</summary>
    public (int X, int Y)? QueryHeroOffset() { ThrowIfDisposed(); return _heroOffset; }

    /// <summary>
    /// ARC-WORLD-5697: records where in its tile the hero stands, for the save the host is about to make; (0, 0) is the centre. Like the spell college's record, this does not move the session revision.
    /// An offset outside the tile is <see cref="GameSessionFailure.InvalidHeroOffset"/>; the same offset is NoChange.
    /// </summary>
    public GameSessionMutationResult RecordHeroOffset((int X, int Y) offset)
    {
        ThrowIfDisposed();
        (int X, int Y)? kept = offset == (0, 0) ? null : offset;
        if (kept is { } off && !SessionHeroOffset.Valid(off)) return Reject(GameSessionFailure.InvalidHeroOffset);
        if (_heroOffset == kept) return NoChange();
        _heroOffset = kept;
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, new(_identity, _revision));
    }
}
