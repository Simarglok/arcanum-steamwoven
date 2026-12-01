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

    /// <summary>
    /// Sound requests in action order (no point, PC or conversation gate in the original, ARC-SCRIPT-3561): a scheme pair is the session's request (the session drops
    /// it when sound is locked, as the original does, or refuses a negative id: nothing changes and nothing stops); every other sound waits in <paramref name="outputs"/> for the viewer.
    /// </summary>
    public static void ApplySounds(GameSessionOwner session, ScrEffects effects, ScrEffectOutputs outputs)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(effects); ArgumentNullException.ThrowIfNull(outputs);
        foreach (var sound in effects.Sounds)
            if (sound.Kind == ScrSoundKind.Scheme) session.PlaySoundScheme(session.Version, sound.Id, sound.Ambient);
            else outputs.Sounds.Add(sound);
    }

    /// <summary>
    /// Readings, fades and end game of a run (ARC-UI-049, ARC-SCRIPT-1241, ARC-RENDER-1171; actions 64/65, 103, 132 carry no point gate, ARC-SCRIPT-3561): a reading goes to the viewer only
    /// when the PC is its viewer; each fade's clock jump is the session's, its movie waits for the viewer, and a fade without a movie plays its sound as an effect sound; the end-game
    /// request is kept even when a later clock jump is refused (the original runs 132 inline). False when the session's clock refused a jump: the later steps stop, the earlier stay.
    /// </summary>
    public static bool ApplyShow(GameSessionOwner session, ScrEffects effects, Func<ScrObjectRef, bool> isPc, ScrEffectOutputs outputs)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(effects); ArgumentNullException.ThrowIfNull(isPc); ArgumentNullException.ThrowIfNull(outputs);
        foreach (var request in effects.Readings)
            if (isPc(request.Viewer)) outputs.Readings.Add(request);
        var asked = new List<AreaScriptFade>();
        outputs.FadeClears += effects.Fades.Count;
        var fadesApplied = AreaScriptFades.Apply(session, effects, asked);
        foreach (var fade in asked)   // the fades before a refused jump keep their movie or sound, as their clock jumps stay
            if (fade.Movie != 0) outputs.Fades.Add(fade); else outputs.Sounds.Add(new(ScrSoundKind.Effect, fade.Sound));
        if (effects.Slides.Any(request => request.Kind == ScrSlideKind.EndGame)) outputs.EndGame = true;
        return fadesApplied;
    }
}
