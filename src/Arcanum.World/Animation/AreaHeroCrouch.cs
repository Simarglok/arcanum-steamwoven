using Arcanum.Session;

namespace Arcanum.World;

/// <summary>The frame of the crouch ART (animation 5) a concealed critter shows.</summary>
public enum AreaCrouchFrame
{
    /// <summary>Written by the concealment itself (0x45EE90).</summary>
    Last,
    /// <summary>Written by the end node of a run (0x42B090, 0x42B250, 0x42B440).</summary>
    First,
}

/// <summary>
/// The crouch of the local player's critter (ledger R6478-1): concealing itself shows the last frame of animation 5, and after whatever it did since (a walk, an attack, a cast, a stun, a fall)
/// the run's end node shows the first one while the flag is still set. The critter ARTs of the races have one frame, so the two differ only in the body of an elemental.
/// </summary>
public sealed class AreaHeroCrouch
{
    private GameSessionOwnerIdentity? _session;
    private AreaCrouchFrame? _frame;

    /// <summary>One frame of the world.</summary>
    /// <param name="session">The session the hero belongs to; another one starts afresh.</param>
    /// <param name="concealed">The hero's concealment flag.</param>
    /// <param name="acts">The hero steps or shows another pose now.</param>
    /// <returns>The frame of the crouch under the hero's steps and poses, or null when it is not concealed.</returns>
    public AreaCrouchFrame? Observe(GameSessionOwnerIdentity? session, bool concealed, bool acts)
    {
        if (!concealed || _session != session) _frame = null;
        _session = session;
        if (!concealed) return null;
        _frame = _frame is null ? AreaCrouchFrame.Last : acts ? AreaCrouchFrame.First : _frame;
        return _frame;
    }
}
