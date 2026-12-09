using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Ai;

namespace Arcanum.World;

/// <summary>
/// ARC-SCRIPT-4323 (slice 4, epic #4147): what the shown map's NPC script hooks need from a live side (the Godot viewer, the headless quest kit). The hooks themselves are <see cref="AreaScriptHooks"/>; this is only
/// where they read the shown map and where a run's side effects and traces go, which differ between the two sides (awards, printed lines and the refusal log are the viewer's; the kit notes events).
/// </summary>
public interface IScriptHooksLive
{
    /// <summary>The session of the moment, null while none is running.</summary>
    GameSessionOwner? Session { get; }

    /// <summary>The shown map (runtime number).</summary>
    int Map { get; }

    /// <summary>The use-script host of the shown map, null while none is shown.</summary>
    AreaUseScriptHost? Use { get; }

    /// <summary>The record of an NPC the hooks may run for (the shown map's, a created critter's, a companion's), null when there is none.</summary>
    Arcanum.Data.Area.AreaObjectRecord? RowOf(string npc);

    /// <summary>What a live side takes of a run whose caller shows nothing else of it (awards, float lines, printed lines, creations).</summary>
    AreaScriptedUse Taken(AreaUseScriptHost host, AreaScriptedUse ran);

    /// <summary>The dialog flow that holds a heartbeat's pending conversation.</summary>
    AreaDialogFlow Flow { get; }

    /// <summary>Whether a conversation is open now.</summary>
    bool ConversationOpen { get; }

    /// <summary>The id a script's object handle holds for a cast's object id (a killer of a dying request is a cast id).</summary>
    string CastCode(string castId);

    /// <summary>A trace line. <paramref name="once"/> is a key a live side that dedups its log records (null: always).</summary>
    void Trace(string? once, string line);

    /// <summary>Forgets a key given to <see cref="Trace"/>.</summary>
    void Forget(string once);

    /// <summary>A heartbeat script is about to run for <paramref name="npc"/>.</summary>
    void HeartbeatStarting(string npc, int point, int script);

    /// <summary>A heartbeat's run asked for the NPC's dialog (<paramref name="dropped"/>: a conversation is open, so the start is not kept).</summary>
    void HeartbeatTalk(string npc, int point, AreaScriptedUse ran, ScrDialogStart talk, bool dropped);

    /// <summary>A heartbeat's run changed object states (kills and switch-offs).</summary>
    void HeartbeatStates(string npc, int point, AreaScriptedUse ran);

    /// <summary>A heartbeat's run skipped the default with no state changed.</summary>
    void HeartbeatSkipped(string npc, int point, AreaScriptedUse ran);

    /// <summary>A combat-pass script ran.</summary>
    void CombatScriptRan(string npc, int point, AreaScriptedUse ran);

    /// <summary>A dying script ran (<paramref name="stops"/>: it stops the death).</summary>
    void DyingRan(SessionDyingRequest request, AreaScriptedUse ran, bool stops);

    /// <summary>A danger hook's script ran.</summary>
    void DangerHookRan(SessionDangerHook hook, int point, AreaScriptedUse ran);
}

/// <summary>
/// ARC-SCRIPT-4323: the script hooks of the shown map's NPCs the AI host and the session ask: the first-heartbeat and heartbeat script, the start- and end-combat scripts, the dying script and the enter- and
/// exit-combat (danger) scripts. Each is a call of the use-script host (it decides everything); the viewer and the quest kit reach the same code through <see cref="IScriptHooksLive"/>.
/// </summary>
public sealed class AreaScriptHooks(IScriptHooksLive live)
{
    /// <summary>An NPC's first-heartbeat or heartbeat script; true lets the tick go on. A run that is refused or not applied goes on as without a script.</summary>
    public bool Heartbeat(AiScriptPoint point, string npc)
    {
        if (live.Session is not { } session || live.Use is not { } host || live.RowOf(npc) is not { } row) return true;
        var map = live.Map;
        int scrPoint = point == AiScriptPoint.Heartbeat ? ScrPoint.Heartbeat : ScrPoint.FirstHeartbeat;
        if (host.Slot(new(map, npc), scrPoint) is not { Script: > 0 } slot) return true;
        live.HeartbeatStarting(npc, scrPoint, slot.Script);
        var ran = live.Taken(host, host.RunHeartbeat(row, scrPoint, session.Rules.Scripts));
        if (ran.Outcome != AreaScriptedUseOutcome.NoTeleport) return true; // the run-time record has the refusal
        // ARC-SCRIPT-047: a heartbeat that called the NPC's dialog point with the PC asks for the conversation; it opens once the event pump that ran the tick returned.
        // ARC-SCRIPT-2760: a dialog start while a conversation is open returns silently (dropped, not kept); the run's other effects stay.
        if (ran.Dialog is { } talk)
        {
            var dropped = live.ConversationOpen;
            if (!dropped) live.Flow.HeartbeatDialog ??= talk;
            live.HeartbeatTalk(npc, scrPoint, ran, talk, dropped);
        }
        var states = ran.Run!.Effects.ObjectStates;
        if (ran.Run.Outcome != ScrOutcome.RunDefault && states.Count == 0) live.HeartbeatSkipped(npc, scrPoint, ran);
        if (states.Count > 0) live.HeartbeatStates(npc, scrPoint, ran);
        return ran.Run.Outcome == ScrOutcome.RunDefault;
    }

    /// <summary>The start-combat or end-combat script of an NPC in combat mode, its danger source ("pc" for the hero) the triggerer; the callers ignore the answer.</summary>
    public void CombatScript(AiScriptPoint point, string npc, string? triggerer)
    {
        if (live.Session is not { } session || live.Use is not { } host) return;
        var map = live.Map;
        int scrPoint = point == AiScriptPoint.StartCombat ? ScrPoint.StartCombat : ScrPoint.EndCombat;
        if (host.Slot(new(map, npc), scrPoint) is not { Script: > 0 }) return;
        ScrObjectRef? who = triggerer is null ? null : triggerer == AiSchedulerRules.Pc ? host.Pc : new(map, triggerer);
        var ran = live.Taken(host, host.RunCombatPassPoint(scrPoint, npc, who, session.Rules.Scripts));
        if (ran.Outcome == AreaScriptedUseOutcome.NoTeleport && ran.Run is not null) live.CombatScriptRan(npc, scrPoint, ran);
    }

    /// <summary>The dying script (point 12) of an NPC whose life step just killed it, the killer the triggerer; false when the script stops the death. A death on another map than the shown one has no script here.</summary>
    public bool DyingGoesOn(SessionDyingRequest request)
    {
        if (live.Session is not { } owner || request.Map != live.Map || live.Use is not { } host) return true;
        ScrObjectRef? killer = request.Killer is null ? null : new(live.Map, live.CastCode(request.Killer));
        var ran = live.Taken(host, host.RunDying(request.Victim, killer, owner.Rules.Scripts));
        // GT34 step 3: a victim the script destroyed returns before any death processing, as skip default does.
        var stops = AreaUseScriptHost.DyingStops(ran) || host.DestroyedHere(request.Victim);
        if (ran.Run is not null) live.DyingRan(request, ran, stops);
        return !stops;
    }

    /// <summary>The enter-combat (13) or exit-combat (14) script of an NPC the danger setter moved into or out of FIGHT, the setter's target the triggerer; the setter ignores the answer.</summary>
    public void DangerHook(SessionDangerHook hook)
    {
        if (live.Session is not { } owner || hook.Attachee == AiSchedulerRules.Pc || live.Use is not { } host || owner.QueryActor().Map.RuntimeMap != live.Map) return;
        int point = hook.Point == DangerScriptPoint.EnterCombat ? ScrPoint.EnterCombat : ScrPoint.ExitCombat;
        ScrObjectRef? triggerer = hook.Triggerer is not { } target ? null : target.IsHero ? host.Pc : new(live.Map, target.Entity!);
        var ran = live.Taken(host, host.RunDangerPoint(point, hook.Attachee, triggerer, owner.Rules.Scripts));
        if (ran.Run is not null) live.DangerHookRan(hook, point, ran);
    }
}
