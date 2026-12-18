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

    /// <summary>The record of an object of the shown map itself (no created critter, no companion), null when there is none.</summary>
    Arcanum.Data.Area.AreaObjectRecord? MapRowOf(string entity);

    /// <summary>A missed swing or instant shot's weapon scripts, run through the path of the shot ends; <paramref name="label"/> starts its trace lines.</summary>
    void WeaponMissScripts(IReadOnlyList<int> points, ScrObjectRef weapon, ScrObjectRef attacker, ScrObjectRef victim, string label);

    /// <summary>A use script's run may have asked for a dialog (the live side queues it).</summary>
    void QueueTalk(AreaScriptedUse ran);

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

    /// <summary>What a live side takes of a run that prints nothing of its own: the awards, float lines and creations (<see cref="Taken"/> without the printed lines).</summary>
    AreaScriptedUse Awarded(AreaUseScriptHost host, AreaScriptedUse ran);

    /// <summary>The home map of a companion opener carried from another map (null: the opener is of the shown map).</summary>
    int? HomeMapOf(string opener);

    /// <summary>A portal's unlock script ran or was refused (called whether it ran or not; the run is null-safe through <see cref="AreaScriptedUse.Run"/>).</summary>
    void UnlockRan(string entity, string opener, AreaScriptedUse ran);

    /// <summary>The refusal a hero's door script gives to a teleport it asks for (null: the opener is not the hero, or the live side takes none).</summary>
    Func<ScrTeleport, string?>? DoorTeleportRefusal(Arcanum.Data.Area.AreaObjectRecord door, bool hero);

    /// <summary>A door's use script ran (<paramref name="stops"/>: it stops the use); the live side takes its printed lines, talk, teleport and notes.</summary>
    void DoorScriptRan(Arcanum.Data.Area.AreaObjectRecord door, ScrObjectRef opener, bool hero, AreaScriptedUse ran, bool stops);
}

/// <summary>
/// ARC-SCRIPT-4323: the script hooks of the shown map's NPCs the AI host and the session ask: the first-heartbeat and heartbeat script, the start- and end-combat scripts, the dying script and the enter- and
/// exit-combat (danger) scripts. Each is a call of the use-script host (it decides everything); the viewer and the quest kit reach the same code through <see cref="IScriptHooksLive"/>.
/// </summary>
public sealed partial class AreaScriptHooks(IScriptHooksLive live)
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
        if (ran.Outcome != AreaScriptedUseOutcome.NoTeleport)
            // the run-time record has the refusal; ARC-SCRIPT-4463 (IAT33): a run refused after a line applied still has its script's answer (run default lets the tick go on, skip default ends it)
            return RefusedHeartbeatGoesOn(ran);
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

    /// <summary>ARC-SCRIPT-4463 (IAT33): whether the tick goes on after a heartbeat run that was not applied whole: a run refused after a line applied at its line still has its script's answer (run default goes on, skip default ends the tick, as the original's dispatcher returns it); a run that applied nothing goes on as without a script.</summary>
    public static bool RefusedHeartbeatGoesOn(AreaScriptedUse ran) => !AreaUseScriptHost.AnswerStands(ran) || ran.Run is not { } run || run.Outcome == ScrOutcome.RunDefault;

    /// <summary>The start-combat or end-combat script of an NPC in combat mode, its danger source ("pc" for the hero) the triggerer; the callers ignore the answer.</summary>
    public void CombatScript(AiScriptPoint point, string npc, string? triggerer)
    {
        if (live.Session is not { } session || live.Use is not { } host) return;
        var map = live.Map;
        int scrPoint = point == AiScriptPoint.StartCombat ? ScrPoint.StartCombat : ScrPoint.EndCombat;
        ScrObjectRef? who = triggerer is null ? null : triggerer == AiSchedulerRules.Pc ? host.Pc : new(map, triggerer);
        // ARC-SCRIPT-2852: the host's own slot check is the one early-out of the pass; a run that never began (no script, the nesting guard) has nothing to take.
        var ran = host.RunCombatPassPoint(scrPoint, npc, who, session.Rules.Scripts);
        if (ran.Outcome == AreaScriptedUseOutcome.NoTeleport && ran.Run is null) return;
        ran = live.Taken(host, ran);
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

    /// <summary>A portal's unlock script (point 3) through the shown map's use-script host, the opener (the hero is "pc") the triggerer. True when the script answered 0 (the open attempt refuses), false when it has none or answered "run default", null when the run did not finish.</summary>
    public bool? Unlock(string entity, string opener)
    {
        if (live.Session is not { } session || live.Use is not { } host) return null;
        var who = opener == AreaHeroRunsHost.Hero ? host.Pc : new ScrObjectRef(live.HomeMapOf(opener) ?? live.Map, opener);
        var ran = live.Awarded(host, host.RunUnlock(entity, who, session.Rules.Scripts));
        live.UnlockRan(entity, opener, ran);
        return AreaUseScriptHost.UnlockRefused(ran);
    }

    /// <summary>A door's use script (point 1) through the object entry point: the opener the triggerer and the extra object (the trap meeting was asked before). True when the answer is "skip default" (the use stops).</summary>
    public bool DoorUseStops(Arcanum.Data.Area.AreaObjectRecord door, ScrObjectRef opener, bool hero = false)
    {
        if (live.Session is not { } session || live.Use is not { } host) return false;
        var ran = live.Awarded(host, host.RunUseScript(AreaUseScriptHost.EntityId(door), opener, opener, session.Rules.Scripts, live.DoorTeleportRefusal(door, hero)));
        if (ran.Run is null && ran.Outcome == AreaScriptedUseOutcome.NoTeleport) return false;
        var stops = AreaUseScriptHost.UseStops(ran);
        live.DoorScriptRan(door, opener, hero, ran, stops);
        return stops;
    }
}
