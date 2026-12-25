namespace Arcanum.Session;

public sealed partial class GameSessionOwner
{
    // ARC-MAGIC-5785 (schema 114): the college chosen in the spell pane, or null while the host never recorded one.
    private int? _spellCollege;

    /// <summary>ARC-MAGIC-5785: the last recorded college 0..15 of the spell pane, or null when none was recorded (a new session). A session
    /// loaded from a save of schema 113 or older has college 0.</summary>
    public int? QuerySpellCollege() { ThrowIfDisposed(); return _spellCollege; }

    /// <summary>
    /// ARC-MAGIC-5785: records the college the host's spell pane has chosen (the original keeps it in the interface part of its save, ledger
    /// SPN4). The session only holds it for the save; like the bar lights' record, this does not move the session revision. The college need not
    /// be one the hero knows, as in the original. A number outside 0..15 is <see cref="GameSessionFailure.InvalidSpellCollege"/>; the same
    /// college is NoChange.
    /// </summary>
    public GameSessionMutationResult RecordSpellCollege(int college)
    {
        ThrowIfDisposed();
        if (!SessionValidation.SpellCollege(college)) return Reject(GameSessionFailure.InvalidSpellCollege);
        if (_spellCollege == college) return NoChange();
        _spellCollege = college;
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, new(_identity, _revision));
    }
}
