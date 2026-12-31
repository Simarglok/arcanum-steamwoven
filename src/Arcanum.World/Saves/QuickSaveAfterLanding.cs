namespace Arcanum.World;

/// <summary>What the host does this frame about a quick save that waits for a landing (<see cref="QuickSaveAfterLanding.Take"/>).</summary>
public enum LandingSaveStep { None, Wait, Save, Drop }

/// <summary>
/// The player's quick save pressed on a journey of the world map (R6918-3, R6918-4). The original closes the map, which asks for a teleport of the party to its place on the map, and
/// runs one whole frame, in which the teleport happens, before it saves; so the save holds the party landed. Here the landing loads a window of the start map over several frames, so the
/// save waits until it is there. It belongs to the session it was asked in and is host state: no save holds it.
/// </summary>
public sealed class QuickSaveAfterLanding
{
    private ObjectMark? _session;

    /// <summary>A save waits for its landing.</summary>
    public bool Waits => _session is not null;

    public void Ask(object session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = ObjectMark.Of(session);
    }

    /// <summary>One frame's answer; <see cref="LandingSaveStep.Save"/> and <see cref="LandingSaveStep.Drop"/> end the wait.</summary>
    /// <param name="session">The running session; it may be away while a map loads, so it is asked for only once nothing lands.</param>
    /// <param name="landing">A change of place or a map load is still under way.</param>
    public LandingSaveStep Take(object? session, bool landing)
    {
        if (_session is not { } asked) return LandingSaveStep.None;
        if (landing) return LandingSaveStep.Wait;
        _session = null;
        return ReferenceEquals(asked, ObjectMark.Of(session)) ? LandingSaveStep.Save : LandingSaveStep.Drop;
    }
}
