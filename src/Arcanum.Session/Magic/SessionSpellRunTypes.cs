using Arcanum.Simulation.Events;
using Arcanum.Simulation.Magic;

namespace Arcanum.Session;

/// <summary>
/// An event-pass host that can process spell runs (ARC-MAGIC-010): the world the run rules ask
/// (<see cref="ISpellRunHost"/>). A pass given another <see cref="ISessionEventWorld"/> consumes due magic-tech events without
/// running them and reports them as not run.
/// </summary>
public interface ISessionSpellWorld : ISessionEventWorld
{
    ISpellRunHost SpellRuns { get; }
}

/// <summary>A magic-tech event that came due in a pass: the event, its run and code, whether the host ran it, and the rules'
/// notes for the host.</summary>
public sealed record SessionSpellRunFiring(GameEvent Event, int Run, SpellRunEventCode Code, bool Ran, IReadOnlyList<SpellRunNote> Notes);

/// <summary>What a host asks of the session's runs (ARC-MAGIC-010): the casting goal's release frame (BEGIN), an animation's
/// CALLBACK or END_CALLBACK, an interrupt (the maintain bar's or the script's stop), a forced end, a free (charged when the goal
/// ended before BEGIN), an end by event, the source detached or cleared — each of one run — and, of an object, the faint's
/// ending of its runs (demaintain), the clearing of its runs' sources or (ARC-DEV-259) the runs' share of its destruction.</summary>
public enum SessionSpellRunActionKind
{
    Begin, Callback, EndCallback, Interrupt, ForceEnd, Free, FreeCharged, EndByEvent, DetachSource, ClearSource, Demaintain, ClearSources, ObjectGone,
    /// <summary>ARC-MAGIC-034 (MA-3): the runs' half of the Dispel (0x451C40) on the object, the run being processed (<see cref="SessionSpellRunAction.Run"/>, -1 none) left alone.</summary>
    Dispel,
}

/// <summary>One action: its kind and the run it names (for <see cref="SessionSpellRunActionKind.ObjectGone"/> and <see cref="SessionSpellRunActionKind.Dispel"/>, the run being processed, left alone; -1 none), or the object for <see cref="SessionSpellRunActionKind.Demaintain"/> and
/// <see cref="SessionSpellRunActionKind.ClearSources"/>.</summary>
public sealed record SessionSpellRunAction(SessionSpellRunActionKind Kind, int Run = -1, string? Object = null)
{
    /// <summary>ARC-MAGIC-6856: how many runs the session had started when the ending was called for (<see cref="GameSessionOwner.SpellRunStarts"/>). The original ends the runs at that moment, so an ending told later
    /// (<see cref="SessionSpellRunActionKind.ObjectGone"/>, <see cref="SessionSpellRunActionKind.Demaintain"/>, <see cref="SessionSpellRunActionKind.Dispel"/>, <see cref="SessionSpellRunActionKind.EndByEvent"/>) leaves a run started since alone. The default touches every run.</summary>
    public long Starts { get; init; } = long.MaxValue;
}

/// <summary>A spell-run change: the disposition, the failure, the creation's answer (a start) and the rules' notes for the
/// host, and the version.</summary>
public sealed record SessionSpellRunResult(GameSessionDisposition Disposition, GameSessionFailure Failure, SpellRunCreation? Creation,
    IReadOnlyList<SpellRunNote> Notes, GameSessionVersion Version);
