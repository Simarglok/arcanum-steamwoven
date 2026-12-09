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

    // The viewer's OpenHeartbeatConversation (ARC-SCRIPT-047) after the frame that ran the tick: the shared flow opens the conversation a heartbeat asked for as a scripted start (AreaDialogFlow.OpenHeartbeatConversation).
    private void OpenHeartbeatTalk() => Dialog.Flow.OpenHeartbeatConversation();

    private int MapNumber => Area.Snapshot.RuntimeMap;

    private Arcanum.Data.Area.AreaObjectRecord? RowOf(string npc) =>
        Map.TryGetRow(npc, out var held) ? held : _bodies.Group?.Companions.FirstOrDefault(c => c.Entity == npc)?.Speaker.Row;

    // ARC-SCRIPT-4323: the four NPC script hooks are the shared AreaScriptHooks (Arcanum.World), the viewer's too; this world's side only notes what a scenario compares.
    private AreaScriptHooks? _scriptHooks;
    private AreaScriptHooks ScriptHooks => _scriptHooks ??= new(new QuestScriptHooksLive(this));
    private bool AiHeartbeat(AiScriptPoint point, string npc) => ScriptHooks.Heartbeat(point, npc);
    private void AiCombatScript(AiScriptPoint point, string npc, string? triggerer) => ScriptHooks.CombatScript(point, npc, triggerer);
    private bool DyingGoesOn(SessionDyingRequest request) => ScriptHooks.DyingGoesOn(request);
    private void RunDangerHook(SessionDangerHook hook) => ScriptHooks.DangerHook(hook);

    private sealed class QuestScriptHooksLive(QuestWorld world) : IScriptHooksLive
    {
        public GameSessionOwner? Session => world.Session;
        public int Map => world.MapNumber;
        public AreaUseScriptHost? Use => world.Use;
        public Arcanum.Data.Area.AreaObjectRecord? RowOf(string npc) => world.RowOf(npc);
        public AreaScriptedUse Taken(AreaUseScriptHost host, AreaScriptedUse ran) => ran; // no awards, printed lines or creations in the kit
        public AreaDialogFlow Flow => world.Dialog.Flow;
        public bool ConversationOpen => world.Dialog.ConversationOpen;
        public string CastCode(string castId) => castId;
        public void Trace(string? once, string line) { }
        public void Forget(string once) { }

        // ARC-SCRIPT-4294: a run of a watched heartbeat script is an event.
        public void HeartbeatStarting(string npc, int point, int script)
        {
            if (point == ScrPoint.Heartbeat && world._watchedHeartbeats.ContainsKey(script)) world.Note(new("heartbeat-run", script.ToString()));
        }

        public void HeartbeatTalk(string npc, int point, AreaScriptedUse ran, ScrDialogStart talk, bool dropped)
        {
            if (world._heartbeatTalks.Add($"{npc}|{talk.Script}")) world.Note(new("heartbeat-talk", world.ScriptOf(npc), $"{talk.Script}:{talk.Line}"));
        }

        public void HeartbeatStates(string npc, int point, AreaScriptedUse ran) { }
        public void HeartbeatSkipped(string npc, int point, AreaScriptedUse ran) { }
        public void CombatScriptRan(string npc, int point, AreaScriptedUse ran) { }
        public void DyingRan(SessionDyingRequest request, AreaScriptedUse ran, bool stops) => world.Note(new("dying", world.ScriptOf(request.Victim), $"{ran.Run!.Script} {ran.Run.Outcome}"));
        public void DangerHookRan(SessionDangerHook hook, int point, AreaScriptedUse ran) => world.Note(new("danger-hook", world.ScriptOf(hook.Attachee), $"{point} {ran.Run!.Outcome}"));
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
