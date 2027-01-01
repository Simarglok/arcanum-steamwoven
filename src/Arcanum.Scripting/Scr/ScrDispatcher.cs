using Arcanum.Data.Scripts;

namespace Arcanum.Scripting.Scr;

/// <summary>
/// The SCR dispatcher core (ARC-SCRIPT-008, slice S2 of docs/research/scr-event-dispatcher.md): one entry point per
/// attachment source, each deciding, running and reporting one event. It reads the game through <see cref="IScrHost"/>
/// and changes nothing: the result carries every change, for the caller to apply as one step. A command outside the
/// options' admitted set fails only its own line (ARC-SCRIPT-3527). Contract:
/// docs/scripting/scr-dispatcher-runtime.md.
/// </summary>
public static class ScrDispatcher
{
    /// <summary>The script a mind-controlled NPC's dialog event runs instead of its own (E6).</summary>
    public const int MindControlScript = 2188;

    /// <summary>The trap scripts the trap code runs instead of the interpreter: these numbers with a trap file flag
    /// (original 0x4BCB70).</summary>
    public const int FirstTrapScript = 30000, LastTrapScript = 30007;

    /// <summary>
    /// An event on an object's slot (E2, E3, E4–E6): no slot or script 0 runs default; a use event first gives the
    /// triggerer a trap spot; then the script runs and a changed slot is written back, or a trap object whose script
    /// became 0 is destroyed instead.
    /// </summary>
    [OriginalFunction(0x4449B0, OriginalFunctionScope.Partial)]
    public static ScrRunResult RunObject(ScrObjectEvent e, IScrHost host, ScrRunOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(e);
        ArgumentNullException.ThrowIfNull(host);
        ScrEngineThread.Assert(nameof(ScrDispatcher));
        options ??= new();
        options.Validate(host);
        if (e.Point is < 0 or >= ScrPoint.Count || e.Point == ScrPoint.DialogOverride || e.Line < 0 || e.Attachee.Code is null || e.Triggerer is { Code: null } || e.Extra is { Code: null })
            return Ended(ScrOutcome.SkipDefault, ScrStop.InvalidEvent);
        var slot = SlotOf(host, e.Attachee, e.Point, options.Rules);
        if (slot is not { Script: not 0 } own) return Ended(ScrOutcome.RunDefault, ScrStop.NoScript);
        if (e.Point == ScrPoint.Use && e.Triggerer is { } user && host.CheckTrapBeforeUse(user, e.Attachee) == ScrTrapCheck.Spotted)
            return Ended(ScrOutcome.SkipDefault, ScrStop.TrapSpotted);

        var lookup = host.Script(own.Script);
        if (Unavailable(lookup) is { } missing) return Ended(ScrOutcome.SkipDefault, missing);
        var program = lookup.Program!;
        if (IsTrapScript(own.Script, program)) return Ended(ScrOutcome.SkipDefault, ScrStop.TrapScript);
        if (host.IsMonsterGenerator(e.Attachee)) return Ended(ScrOutcome.RunDefault, ScrStop.MonsterGenerator);

        var number = own.Script;
        // The auto-removal flag is read from the attachment's own script, as in the original.
        var ownFlags = program.FileFlags;
        if (e.Point == ScrPoint.Dialog)
        {
            var state = host.DialogState(e.Attachee);
            if ((state & ScrDialogState.Dead) != 0 && !SpeaksWhenDead(own.Script, program, options.Rules))
                return Ended(ScrOutcome.RunDefault, ScrStop.DeadWithoutSpeech);
            if ((state & ScrDialogState.Surrendered) != 0 && (program.FileFlags & ScrCatalogue.FileFlag.SurrenderSpeech) == 0)
                return Ended(ScrOutcome.RunDefault, ScrStop.SurrenderedWithoutSpeech);
            if ((state & ScrDialogState.MindControlled) != 0)
            {
                number = MindControlScript;
                var swapped = host.Script(number);
                // The original checks the NPC's own file first, then opens the swapped one; a missing swap runs default (X5).
                if (Unavailable(swapped) is { } absent) return Ended(ScrOutcome.RunDefault, absent);
                program = swapped.Program!;
            }
        }

        var run = Execute(program, number, own, e.Line, ownFlags, new(e.Triggerer, e.Attachee, e.Extra), host, options, e.Point);
        var after = run.Slot;
        // A mind-controlled run keeps the NPC's own number whatever 2188 did to its own.
        if (number != own.Script) after = after with { Script = own.Script };
        ScrWriteback? writeback = null; ScrObjectRef? destroy = null;
        if (after != own)
        {
            if (after.Script == 0 && host.IsTrapObject(e.Attachee)) destroy = e.Attachee;
            else writeback = new(ScrSource.Object, e.Attachee, e.Point, after);
        }
        return run.With(writeback, destroy);
    }

    /// <summary>The slot an event at <paramref name="point"/> of <paramref name="obj"/> runs: the object's own, but for the few raises and deaths the rules correct (<see cref="ScrRuleProfile.RaiseScriptsMisplaced"/>).</summary>
    public static ScrSlot? SlotOf(IScrHost host, ScrObjectRef obj, int point, ScrRuleProfile rules)
    {
        ArgumentNullException.ThrowIfNull(host); ArgumentNullException.ThrowIfNull(rules);
        return ScrPlacements.SlotOf(host, obj, point, rules);
    }

    /// <summary>Whether a dead NPC with this dialog script runs it when it is spoken to: the file's death speech flag, or a script the rules let speak without it (<see cref="ScrRuleProfile.SpiritWordsUnheard"/>).</summary>
    public static bool SpeaksWhenDead(int number, ScrProgram program, ScrRuleProfile rules)
    {
        ArgumentNullException.ThrowIfNull(program); ArgumentNullException.ThrowIfNull(rules);
        return ScrSpirits.Speaks(number, program, rules);
    }

    /// <summary>A tile script (E3 tile, X3): run for the entering critter; the changed attachment is written back, or
    /// discarded under <see cref="ScrRuleProfile.TileScriptChangesDiscarded"/>.</summary>
    public static ScrRunResult RunTile(ScrTileEvent e, IScrHost host, ScrRunOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(e);
        ScrEngineThread.Assert(nameof(ScrDispatcher));
        options ??= new();
        options.Validate(host);
        if (e.Triggerer.Code is null) return Ended(ScrOutcome.SkipDefault, ScrStop.InvalidEvent);
        if (!options.Rules.TileVicinityKeepsEntryOrder) options = options with { PcFirstInVicinity = true };
        return RunPlaced(ScrSource.Tile, e.Slot, new(e.Triggerer, null, null), host, options, discard: options.Rules.TileScriptChangesDiscarded);
    }

    /// <summary>A sector script on the player's entry (X3 sector): the changed number, flags and counters are written
    /// back in both modes.</summary>
    public static ScrRunResult RunSector(ScrSectorEvent e, IScrHost host, ScrRunOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(e);
        ScrEngineThread.Assert(nameof(ScrDispatcher));
        options ??= new();
        options.Validate(host);
        if (e.Player.Code is null) return Ended(ScrOutcome.SkipDefault, ScrStop.InvalidEvent);
        return RunPlaced(ScrSource.Sector, e.Slot, new(e.Player, null, null), host, options, discard: false);
    }

    /// <summary>
    /// A deferred call firing (ARC-SCRIPT-010, E1 call-in): the named script from its file header (initial local flags
    /// and counters), at the stored line, as a use event with the stored roles. Missing and trap scripts and a monster
    /// generator attachee end it as for an object event; nothing is written back, the other effects are returned.
    /// </summary>
    public static ScrRunResult RunCall(ScrCallEvent e, IScrHost host, ScrRunOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(e);
        ArgumentNullException.ThrowIfNull(host);
        ScrEngineThread.Assert(nameof(ScrDispatcher));
        options ??= new();
        options.Validate(host);
        if (e.Line < 0 || e.Triggerer is { Code: null } || e.Attachee is { Code: null }) return Ended(ScrOutcome.SkipDefault, ScrStop.InvalidEvent);
        if (e.Script == 0) return Ended(ScrOutcome.RunDefault, ScrStop.NoScript);
        var lookup = host.Script(e.Script);
        if (Unavailable(lookup) is { } missing) return Ended(ScrOutcome.SkipDefault, missing);
        var program = lookup.Program!;
        if (IsTrapScript(e.Script, program)) return Ended(ScrOutcome.SkipDefault, ScrStop.TrapScript);
        if (e.Attachee is { } attachee && host.IsMonsterGenerator(attachee)) return Ended(ScrOutcome.RunDefault, ScrStop.MonsterGenerator);
        var run = Execute(program, e.Script, new(e.Script, program.InitialLocalFlags, program.InitialCounters), e.Line, program.FileFlags,
            new(e.Triggerer, e.Attachee, null), host, options, ScrPoint.Use);
        // A call has no attachment, so nothing is written back, with one exception the original has: its dialog action
        // stores the run's flags and counters into the attachee's slot of the run's point (use) before the conversation
        // starts, when they differ (0x447282; flags to flags, X1). The slot keeps its own number. A script this one called stored its
        // own (ARC-SCRIPT-046): only a dialog action of this run, which ends it, stores this run's.
        ScrWriteback? writeback = null;
        if (run.Dialog is not null && run.Result.Stop == ScrStop.Dialog && e.Attachee is { } npc)
        {
            var slot = host.Slot(npc, ScrPoint.Use) ?? new ScrSlot(0, 0, 0);
            if (slot.LocalFlags != run.Slot.LocalFlags || slot.Counters != run.Slot.Counters)
                writeback = new(ScrSource.Object, npc, ScrPoint.Use, slot with { LocalFlags = run.Slot.LocalFlags, Counters = run.Slot.Counters });
        }
        return run.With(writeback, null);
    }

    private static ScrRunResult RunPlaced(ScrSource source, ScrSlot slot, ScrRoles roles, IScrHost host, ScrRunOptions options, bool discard)
    {
        ArgumentNullException.ThrowIfNull(host);
        if (slot.Script == 0) return Ended(ScrOutcome.RunDefault, ScrStop.NoScript);
        var lookup = host.Script(slot.Script);
        if (Unavailable(lookup) is { } missing) return Ended(ScrOutcome.SkipDefault, missing);
        var program = lookup.Program!;
        if (IsTrapScript(slot.Script, program)) return Ended(ScrOutcome.SkipDefault, ScrStop.TrapScript);
        var run = Execute(program, slot.Script, slot, 0, program.FileFlags, roles, host, options, ScrPoint.Use);
        return run.With(!discard && run.Slot != slot ? new ScrWriteback(source, null, ScrPoint.Use, run.Slot) : null, null);
    }

    /// <summary>Whether the dispatcher ends an event of this script before admitting it (a trap script).</summary>
    public static bool IsTrapScript(int number, ScrProgram program) => number is >= FirstTrapScript and <= LastTrapScript &&
        (program.FileFlags & (ScrCatalogue.FileFlag.NonmagicalTrap | ScrCatalogue.FileFlag.MagicalTrap)) != 0;

    internal static ScrStop? Unavailable(ScrScriptLookup lookup) => lookup?.Status switch
    {
        ScrScriptStatus.Found when lookup.Program is not null => null,
        ScrScriptStatus.Unreadable => ScrStop.UnreadableScript,
        ScrScriptStatus.Found => ScrStop.UnreadableScript,
        _ => ScrStop.MissingScript,
    };

    private static ScrRunResult Ended(ScrOutcome outcome, ScrStop stop) => new(outcome, stop, null, null, Array.Empty<ScrTraceStep>(), ScrEffects.None);

    private static Run Execute(ScrProgram program, int number, ScrSlot slot, int line, uint ownFileFlags, ScrRoles roles, IScrHost host, ScrRunOptions options,
        int point)
    {
        var run = new ScrInterpreter(program, number, slot, ownFileFlags, roles, host, options, point).Run(line);
        // ARC-SCRIPT-3555: the one run-time record of failed lines.
        run.Result.Point = point;
        (options.Record ?? ScrRefusalRecord.Shared).NoteRun(run.Result, point);
        return run;
    }

    /// <summary>The objects an event names; any may be absent.</summary>
    internal readonly record struct ScrRoles(ScrObjectRef? Triggerer, ScrObjectRef? Attachee, ScrObjectRef? Extra);

    /// <summary>A finished run before its writeback is decided.</summary>
    internal sealed record Run(ScrRunResult Result, ScrSlot Slot, IReadOnlyList<ScrFlagWrite>? Flags = null, int? Story = null, ScrDialogStart? Dialog = null,
        IReadOnlyList<ScrCallRequest>? Calls = null, IReadOnlyList<ScrPrintLine>? Lines = null, IReadOnlyList<ScrSound>? Sounds = null,
        IReadOnlyList<ScrTeleport>? Teleports = null, IReadOnlyList<ScrSchemeRequest>? Schemes = null, IReadOnlyList<ScrSchematicRequest>? Schematics = null,
        IReadOnlyList<ScrReadingRequest>? Readings = null, IReadOnlyList<ScrSkillUse>? SkillUses = null, IReadOnlyList<ScrStateRequest>? States = null,
        IReadOnlyList<ScrEffectRequest>? EffectChanges = null, IReadOnlyList<ScrEyeCandy>? EyeCandies = null, IReadOnlyList<ScrWriteback>? SlotWrites = null,
        IReadOnlyList<ScrCreateRequest>? Creations = null, IReadOnlyList<ScrObjectStateRequest>? ObjectStates = null, IReadOnlyList<ScrFloatLine>? Floats = null,
        ScrStoreWrites? Stores = null, IReadOnlyList<int>? TownMaps = null, IReadOnlyList<ScrAmmoUse>? AmmoUses = null, IReadOnlyList<ScrFade>? Fades = null,
        IReadOnlyList<ScrWorldRequest>? WorldChanges = null, IReadOnlyList<ScrSlideRequest>? Slides = null, IReadOnlyList<ScrNewspaperRequest>? Newspapers = null)
    {
        /// <summary>ARC-SCRIPT-4217: the lines behind the collected requests.</summary>
        public IReadOnlyDictionary<object, ScrRequestOrigin>? Origins { get; init; }

        // ARC-SCRIPT-4377: a dispatch a call ended collects no effects; the slot the run had reached travels apart from them (ScrRunResult.StoppedSlot).
        internal ScrRunResult With(ScrWriteback? writeback, ScrObjectRef? destroy)
        {
            if (Result.Stop is not (ScrStop.UnreadableScript or ScrStop.CallDepth or ScrStop.CallExPoint)) return Build(writeback, destroy);
            var stopped = Build(null, null);
            stopped.StoppedSlot = writeback;
            return stopped;
        }

        private ScrRunResult Build(ScrWriteback? writeback, ScrObjectRef? destroy) => new(Result.Outcome, Result.Stop, Result.Script, Result.StopLine, Result.Trace,
            writeback is null && destroy is null && (Flags?.Count ?? 0) == 0 && Story is null && Dialog is null && (Calls?.Count ?? 0) == 0 && (Lines?.Count ?? 0) == 0
                && (Sounds?.Count ?? 0) == 0 && (Teleports?.Count ?? 0) == 0 && (Schemes?.Count ?? 0) == 0 && (Schematics?.Count ?? 0) == 0 && (Readings?.Count ?? 0) == 0
                && (SkillUses?.Count ?? 0) == 0 && (States?.Count ?? 0) == 0 && (EffectChanges?.Count ?? 0) == 0 && (EyeCandies?.Count ?? 0) == 0 && (SlotWrites?.Count ?? 0) == 0
                && (Creations?.Count ?? 0) == 0 && (ObjectStates?.Count ?? 0) == 0 && (Floats?.Count ?? 0) == 0 && (Stores?.IsEmpty ?? true)
                && (TownMaps?.Count ?? 0) == 0 && (AmmoUses?.Count ?? 0) == 0 && (Fades?.Count ?? 0) == 0 && (WorldChanges?.Count ?? 0) == 0 && (Slides?.Count ?? 0) == 0 && (Newspapers?.Count ?? 0) == 0
                ? ScrEffects.None
                : new ScrEffects(writeback, destroy, Array.AsReadOnly((Flags ?? Array.Empty<ScrFlagWrite>()).ToArray()), Story, Dialog, Calls, Lines, Sounds, Teleports, Schemes,
                    Schematics, Readings, SkillUses, States, EffectChanges, EyeCandies, SlotWrites, Creations, ObjectStates, Floats, Stores, TownMaps, AmmoUses, Fades, WorldChanges, Slides, Newspapers) { Origins = Origins }) { Point = Result.Point, LineFailures = Result.LineFailures };
    }
}
