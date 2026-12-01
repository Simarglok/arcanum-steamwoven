using Arcanum.Scripting.GlobalFlags;
using Arcanum.Scripting.Scr;
using Arcanum.Session;

namespace Arcanum.World;

/// <summary>
/// ARC-SCRIPT-3525 (slice 2a of epic #3523): the one applier of a script run's session-state effects (global flags, stores, story and quest
/// requests, newspaper queue, deferred calls; sound-scheme requests stay in the hosts), shared by the use host (<see cref="AreaUseScriptHost"/>) and the dialog
/// host (<see cref="AreaScriptHost"/>), so the two cannot drift apart. The steps keep the original's apply-as-it-goes order: a step that fails
/// leaves the earlier steps applied and stops the later ones. Each method returns null on success, else the reason the session refused.
/// </summary>
internal static class ScrEffectApplier
{
    /// <summary>Global flags, global variables and the hero's variables and flags, story state and quest/area/rumor/reputation requests, newspaper queue, in action order.</summary>
    public static string? ApplyState(GameSessionOwner session, ScrEffects effects, Func<ScrObjectRef, bool> isPc, Action<SessionExperienceAward> award,
        Func<SessionBlessingKind, int, SessionEffectDefinition?>? blessingEffect, Func<ScrObjectRef, int, int, bool>? adjustOther)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(effects);
        foreach (var write in effects.GlobalFlags)
        {
            var flags = session.Flags;
            var receipt = flags.Write(new GlobalFlagWriteRequest(new GlobalFlagRequestId(Guid.NewGuid()), flags.Version, new FlagId(write.Index), write.Value));
            if (receipt.Disposition is not (GlobalFlagWriteDisposition.Applied or GlobalFlagWriteDisposition.NoChange)) return "a global flag write was rejected";
        }
        // ARC-DEV-100: the global variables and the hero's variables and flags.
        if (!session.ApplyScriptStores(effects)) return "the session refused the stores";
        // ARC-SCRIPT-019: the story-state number and the quest, area, rumor and reputation requests, for the PC.
        if (!AreaScriptStory.Apply(session, effects, isPc, award, blessingEffect, adjustOther)) return "the session refused the story step";
        // ARC-SCRIPT-1764 (NP9): the queue newspaper requests, in action order, by the rule of the original's queue (0x4BF140).
        if (!AreaScriptNewspaper.Queue(session, effects)) return "the session refused the newspaper request";
        return null;
    }

    /// <summary>Deferred-call requests (schedule and remove) go to the session's queue in action order; a refused request stops the later steps.</summary>
    public static string? ApplyCalls(GameSessionOwner session, ScrEffects effects)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(effects);
        foreach (var request in effects.Calls)
        {
            var queued = request.Kind == ScrCallKind.Schedule
                ? session.ScheduleScriptCall(session.Version, new(request.Script, request.Line, AreaScriptHost.Role(request.Triggerer), AreaScriptHost.Role(request.Attachee)), request.DelayMs)
                : session.RemoveScriptCall(session.Version, request.Script, AreaScriptHost.Role(request.Attachee));
            if (queued.Disposition == GameSessionDisposition.Rejected) return "the session rejected a queued request";
        }
        return null;
    }
}
