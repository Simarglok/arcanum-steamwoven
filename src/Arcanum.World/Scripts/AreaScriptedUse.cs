// smoke zones: as src/Arcanum.World/Scripts/AreaUseScriptHost.cs
using Arcanum.Scripting.Scr;

namespace Arcanum.World;

/// <summary>A scripted use: the outcome, the first teleport of the player the run asked for, the printed lines the viewer
/// shows, the dispatcher's result and a detail (identifiers and statuses only).</summary>
public sealed record AreaScriptedUse(AreaScriptedUseOutcome Outcome, ScrTeleport? Teleport, IReadOnlyList<string> Lines, ScrRunResult? Run, string Detail)
{
    /// <summary>ARC-WORLD-110: the trap meeting before the use script (null when the object carries no trap or no trap host is set).
    /// When it cancels the use (<see cref="AreaTrapMeeting.Cancels"/>) the script did not run: the outcome is
    /// <see cref="AreaScriptedUseOutcome.NoTeleport"/> with no run.</summary>
    public AreaTrapMeeting? Trap { get; init; }

    /// <summary>ARC-SCRIPT-4372 (IAD4): whether an immediate run applied something at its line before the finish (a refused run then keeps those effects). False for a run that applied nothing.</summary>
    public bool AppliedAtLine { get; init; }

    /// <summary>ARC-SCRIPT-046: the conversation a tile or sector script asked for (its own or a called script's dialog action, which
    /// the original starts between the PC and the action's attachee, an NPC of the shown map), with the run's other effects applied and
    /// no teleport; the caller opens it. Null for every other run.</summary>
    public ScrDialogStart? Dialog { get; init; }

    /// <summary>ARC-DEV-309 (B21): the lines the run printed (print line, 24) that the original hands to the interface's message window
    /// (ledger IS2, PW1), each with the type the script named (the entry type of the window, ML1–ML2: 4 and 5 are stored, 6 is a transient
    /// text); only for a run that applied (<see cref="AreaScriptedUseOutcome.Teleport"/> or <see cref="AreaScriptedUseOutcome.NoTeleport"/>),
    /// and empty otherwise. <see cref="Lines"/> holds the same texts without the type.</summary>
    public IReadOnlyList<AreaPrintedLine> Printed { get; init; } = [];

    /// <summary>ARC-WORLD-1837 (ledger TT20): the teleports of NPCs the applied run recorded as requests (<see cref="AreaScriptWorld.RequestNpcTeleport"/>), in action order; the run's outcome stays
    /// <see cref="AreaScriptedUseOutcome.NoTeleport"/> (that outcome is the hero's change of place, which no such run asks for).</summary>
    public IReadOnlyList<ScrTeleport> NpcTeleports { get; init; } = [];
}
