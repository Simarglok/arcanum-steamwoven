using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.World;

namespace Arcanum.TerrainViewer.Core.Scenario;

/// <summary>
/// ARC-SCRIPT-4298: the script hooks of the shown map's NPCs that a fight needs, wired as the viewer wires them (<c>TerrainViewerAi.cs</c>: <c>AiHeartbeat</c>, <c>AiCombatScript</c>, <c>DyingGoesOn</c>,
/// <c>RunDangerHook</c>), each only a call of the use-script host (it decides everything). Thinner than the viewer's: no refusal log, no heartbeat conversation (ARC-SCRIPT-047), no awards, printed lines or
/// creations of a run; listed in docs/workflow/quest-scenarios.md.
/// </summary>
public sealed partial class QuestWorld
{
    private readonly HashSet<string> _heartbeatTalks = new(StringComparer.Ordinal);

    private ScrDialogStart? _heartbeatDialog;

    // The viewer's OpenHeartbeatConversation (ARC-SCRIPT-047) after the frame that ran the tick: the conversation a heartbeat asked for opens as a scripted start (BeginScriptedConversation). No panel guard,
    // no combat-mode exit gate (the kit has no combat mode of the hero), no smoke hold; a talk for an NPC that is no speaker here, or an open conversation, drops it.
    private void OpenHeartbeatTalk()
    {
        if (_heartbeatDialog is not { } talk) return;
        _heartbeatDialog = null;
        if (talk.Npc is not { } npc || npc.Map != MapNumber || Dialog.Open is not null) return;
        if (Talk.Speakers.FirstOrDefault(s => AreaConversationState.EntityId(s.Row) == npc.Code) is { } speaker) Dialog.RequestScripted(speaker, talk);
    }

    private int MapNumber => Area.Snapshot.RuntimeMap;

    private Arcanum.Data.Area.AreaObjectRecord? RowOf(string npc) =>
        Map.TryGetRow(npc, out var held) ? held : _kit.Group?.Companions.FirstOrDefault(c => c.Entity == npc)?.Speaker.Row;

    // The viewer's AiHeartbeat: the NPC's first-heartbeat or heartbeat script; true lets the tick go on.
    private bool AiHeartbeat(AiScriptPoint point, string npc)
    {
        if (RowOf(npc) is not { } row) return true;
        var scrPoint = point == AiScriptPoint.Heartbeat ? ScrPoint.Heartbeat : ScrPoint.FirstHeartbeat;
        if (Use.Slot(new(MapNumber, npc), scrPoint) is not { Script: > 0 } slot) return true;
        // ARC-SCRIPT-4294: a run of a watched heartbeat script is an event.
        if (scrPoint == ScrPoint.Heartbeat && _watchedHeartbeats.ContainsKey(slot.Script)) Note(new("heartbeat-run", slot.Script.ToString()));
        var ran = Use.RunHeartbeat(row, scrPoint, Session.Rules.Scripts);
        if (ran.Outcome != AreaScriptedUseOutcome.NoTeleport) return true;
        if (ran.Dialog is { } talk)
        {
            if (_heartbeatTalks.Add($"{npc}|{talk.Script}")) Note(new("heartbeat-talk", ScriptOf(npc), $"{talk.Script}:{talk.Line}"));
            // ARC-SCRIPT-2760: a dialog start while a conversation is open returns silently (dropped, not kept); else the talk waits for OpenHeartbeatTalk.
            if (Dialog.Open is null) _heartbeatDialog ??= talk;
        }
        return ran.Run!.Outcome == ScrOutcome.RunDefault;
    }

    // The viewer's AiCombatScript: the start-combat or end-combat script of an NPC in combat mode.
    private void AiCombatScript(AiScriptPoint point, string npc, string? triggerer)
    {
        var scrPoint = point == AiScriptPoint.StartCombat ? ScrPoint.StartCombat : ScrPoint.EndCombat;
        if (Use.Slot(new(MapNumber, npc), scrPoint) is not { Script: > 0 }) return;
        ScrObjectRef? who = triggerer is null ? null : triggerer == AiSchedulerRules.Pc ? Use.Pc : new(MapNumber, triggerer);
        Use.RunCombatPassPoint(scrPoint, npc, who, Session.Rules.Scripts);
    }

    // The viewer's DyingGoesOn (ARC-DEV-312): the dying script (point 12) of an NPC whose life step killed it, the killer as the triggerer; false when the script stops the death.
    private bool DyingGoesOn(SessionDyingRequest request)
    {
        if (request.Map != MapNumber) return true;
        ScrObjectRef? killer = request.Killer is null ? null : new(MapNumber, request.Killer);
        var ran = Use.RunDying(request.Victim, killer, Session.Rules.Scripts);
        if (ran.Run is not null) Note(new("dying", ScriptOf(request.Victim), $"{ran.Run.Script} {ran.Run.Outcome}"));
        return !(AreaUseScriptHost.DyingStops(ran) || Use.DestroyedHere(request.Victim));
    }

    // The viewer's RunDangerHook (ARC-AI-1530): the enter-combat (13) or exit-combat (14) script of an NPC the danger setter moved into or out of FIGHT.
    private void RunDangerHook(SessionDangerHook hook)
    {
        if (hook.Attachee == AiSchedulerRules.Pc || Session.QueryActor().Map.RuntimeMap != MapNumber) return;
        var point = hook.Point == DangerScriptPoint.EnterCombat ? ScrPoint.EnterCombat : ScrPoint.ExitCombat;
        ScrObjectRef? triggerer = hook.Triggerer is not { } target ? null : target.IsHero ? Use.Pc : new(MapNumber, target.Entity!);
        var ran = Use.RunDangerPoint(point, hook.Attachee, triggerer, Session.Rules.Scripts);
        if (ran.Run is not null) Note(new("danger-hook", ScriptOf(hook.Attachee), $"{point} {ran.Run.Outcome}"));
    }

    // The viewer's PortalUnlockScript (ARC-SCRIPT-2860): the portal's unlock script with the opener as the triggerer; null when the run did not finish.
    private bool? UnlockRefused(string entity, string opener)
    {
        var who = opener == AreaHeroRunsHost.Hero ? Use.Pc : new ScrObjectRef(CompanionHomeMap(opener) ?? MapNumber, opener);
        return AreaUseScriptHost.UnlockRefused(Use.RunUnlock(entity, who, Session.Rules.Scripts));
    }

    // The viewer's DoorUseScriptStops (ARC-WORLD-1668, TT18) without the door trap (the kit has no trap host): the door's use script, the opener the triggerer and the extra object; true when the use stops.
    private bool DoorUseStops(AreaPortal portal, ScrObjectRef opener)
    {
        if (Area.Snapshot.Objects.FirstOrDefault(o => o.Key == portal.Key) is not { } row) return false;
        var ran = Use.RunUseScript(AreaUseScriptHost.EntityId(row), opener, opener, Session.Rules.Scripts);
        if (ran.Run is null && ran.Outcome == AreaScriptedUseOutcome.NoTeleport) return false;
        Note(new("door-script", portal.Entity, $"{ran.Run?.Script} {ran.Outcome}"));
        return AreaUseScriptHost.UseStops(ran);
    }
}
