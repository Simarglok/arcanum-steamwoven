using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Randomness;

namespace Arcanum.Session;

/// <summary>
/// What every part of a session shares: which session it is and how often it changed, where the hero stands, the random numbers, the rules and the
/// difficulty in force. It knows no state class of the session; a part that needs one (the inventory, the party) is given that one by itself, and so are
/// the session's limits. A part reads each member when it needs it and keeps no copy: a switch of the rules replaces <see cref="Rules"/> at once.
/// Random numbers and the revision are every part's to use; the other members are set by <see cref="GameSessionOwner"/> only (the rule
/// <c>core-write</c> of docs/architecture/code-structure.md).
/// </summary>
internal sealed class SessionCore(long revision, ISessionSettlement settlement)
{
    /// <summary>Tells this session's versions from those of any other session.</summary>
    internal GameSessionOwnerIdentity Identity { get; } = new();

    /// <summary>How many changes the session has taken. At <see cref="long.MaxValue"/> it takes no more: a change asks for this first and is refused.</summary>
    internal long Revision { get; private set; } = revision;

    /// <summary>The session as it is now, for the next call that names the version it expects.</summary>
    internal GameSessionVersion Version => new(Identity, Revision);

    /// <summary>The generator of all game rolls. A step that may still be refused draws on a copy and puts the copy here when it stands.</summary>
    internal required SeededRandom Random { get; set; }

    /// <summary>Where the hero stands.</summary>
    internal required ActorPlacement Actor { get; set; }

    /// <summary>The rules in force. Whatever else will choose them beside the mode takes effect here, and every reader follows.</summary>
    internal required GameRules Rules { get; set; }

    /// <summary>The player's difficulty, which awards and fights follow.</summary>
    internal required GameDifficulty Difficulty { get; set; }

    /// <summary>Whether the session has ended.</summary>
    internal bool Disposed { get; set; }

    /// <summary>Whether nothing has changed since the caller read this version, and it is of this session.</summary>
    internal bool IsCurrent(GameSessionVersion expected) => ReferenceEquals(expected.Owner, Identity) && expected.Revision == Revision;

    /// <summary>Counts a change that has been made and settles what follows from it, in the session's one order.</summary>
    internal void Revise()
    {
        Revision++;
        settlement.Settle();
    }

    /// <summary>Counts a change without settling what follows from it. Only for the two that settle otherwise: new sizes of the item pictures (the grid and
    /// the hotkeys alone) and an item created on the ground (nothing).</summary>
    internal void ReviseWithoutSettling() => Revision++;

    /// <summary>Counts and settles a change, and answers with the version after it.</summary>
    internal GameSessionMutationResult Changed()
    {
        Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, Version);
    }

    /// <summary>The answer to a call that asked for what already is.</summary>
    internal GameSessionMutationResult NoChange() => new(GameSessionDisposition.NoChange, GameSessionFailure.None, Version);

    /// <summary>The answer to a call that was refused and changed nothing.</summary>
    internal GameSessionMutationResult Reject(GameSessionFailure failure) => new(GameSessionDisposition.Rejected, failure, Version);

    /// <summary>Stops a call to an ended session, in the name of the class the caller knows.</summary>
    internal void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(Disposed, typeof(GameSessionOwner));
}

/// <summary>What a change of the session leads to: hotkeys, grid, loads and what the host is told. The session settles it, in one fixed order.</summary>
internal interface ISessionSettlement
{
    void Settle();
}
