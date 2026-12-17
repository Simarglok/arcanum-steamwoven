using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.World;

namespace Arcanum.Presentation.Scenario;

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

    public int MapNumber => Area.Snapshot.RuntimeMap;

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
        public Arcanum.Data.Area.AreaObjectRecord? MapRowOf(string entity) => world.Map.TryGetRow(entity, out var row) ? row : null;
        public void QueueTalk(AreaScriptedUse ran) { } // the kit holds no use-script conversation

        public void WeaponMissScripts(IReadOnlyList<int> points, ScrObjectRef weapon, ScrObjectRef attacker, ScrObjectRef victim, string label) =>
            world.Flights.RunWeaponPoints(points, weapon, attacker, victim, label);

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
        public AreaScriptedUse Awarded(AreaUseScriptHost host, AreaScriptedUse ran) => ran;
        public int? HomeMapOf(string opener) => world.CompanionHomeMap(opener);
        public void UnlockRan(string entity, string opener, AreaScriptedUse ran) { }
        public Func<ScrTeleport, string?>? DoorTeleportRefusal(Arcanum.Data.Area.AreaObjectRecord door, bool hero) => null;
        public void DoorScriptRan(Arcanum.Data.Area.AreaObjectRecord door, ScrObjectRef opener, bool hero, AreaScriptedUse ran, bool stops) =>
            world.Note(new("door-script", AreaUseScriptHost.EntityId(door), $"{ran.Run?.Script} {ran.Outcome}"));
        public void DangerHookRan(SessionDangerHook hook, int point, AreaScriptedUse ran) => world.Note(new("danger-hook", world.ScriptOf(hook.Attachee), $"{point} {ran.Run!.Outcome}"));
    }

    // The portal's unlock script and a door's use script are the shared hooks too (AreaScriptHooks.Unlock, DoorUseStops); the kit's live side notes the door script as an event.
    private bool? UnlockRefused(string entity, string opener) => ScriptHooks.Unlock(entity, opener);
    private bool DoorUseStops(AreaPortal portal, ScrObjectRef opener) =>
        Area.Snapshot.Objects.FirstOrDefault(o => o.Key == portal.Key) is { } row && ScriptHooks.DoorUseStops(row, opener);
}
