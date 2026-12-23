using Arcanum.Scripting.Scr;
using Arcanum.Data.Area;
using Arcanum.Data.Characters;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-SCRIPT-4323: the viewer's side of the NPC script hooks that live in Arcanum.World (AreaScriptHooks): the shown map's use-script host, the rows of the NPCs it may run for, the awards and printed
// lines of a run, and the log lines. Nothing here decides a rule; each hook is a call of the use-script host.
public partial class TerrainViewerApp
{
    private AreaScriptHooks? _scriptHooks;
    private AreaScriptHooks ScriptHooks => _scriptHooks ??= new AreaScriptHooks(new ViewerScriptHooksLive(this));

    private sealed class ViewerScriptHooksLive(TerrainViewerApp app) : IScriptHooksLive
    {
        public GameSessionOwner? Session => app._areaSession;
        public int Map => app.CurrentAreaMap;
        public AreaUseScriptHost? Use => app._readyArea is { } area ? app.UseScriptHost(area.Snapshot) : null;
        public AreaDialogFlow Flow => app.DialogFlow;
        public bool ConversationOpen => app.ConversationOpen;
        public string CastCode(string castId) => app.ScriptCodeOfCast(castId);

        // ARC-DEV-371: a critter created at run time runs its prototype's heartbeat too (its row is the session's, the map holds none).
        public Arcanum.Data.Area.AreaObjectRecord? RowOf(string npc) =>
            app._inventoryHost?.Maps.FirstOrDefault(m => m.RuntimeMap == app.CurrentAreaMap) is not { } map ? null
                : map.TryGetRow(npc, out var held) ? held : app.CreatedCrittersRow(npc) ?? app.CompanionRow(npc);

        public AreaObjectRecord? MapRowOf(string entity) =>
            app._inventoryHost?.Maps.FirstOrDefault(m => m.RuntimeMap == app.CurrentAreaMap) is { } map && map.TryGetRow(entity, out var row) ? row : null;

        public void WeaponMissScripts(IReadOnlyList<int> points, ScrObjectRef weapon, ScrObjectRef attacker, ScrObjectRef victim, string label)
        {
            if (app.RunWeaponPoints(points, weapon, attacker, victim, label)) app.RefreshAreaStatus();
        }

        public void QueueTalk(AreaScriptedUse ran) => app.QueueScriptTalk(ran);

        public AreaScriptedUse Taken(AreaUseScriptHost host, AreaScriptedUse ran) => app.EventRun(host, ran);

        public void Trace(string? once, string line)
        {
            if (once is null || app._heartbeatRefusalsLogged.Add(once)) GD.Print(line);
        }

        public void Forget(string once) => app._heartbeatRefusalsLogged.Remove(once);

        public void HeartbeatStarting(string npc, int point, int script) { }

        public void HeartbeatTalk(string npc, int point, AreaScriptedUse ran, ScrDialogStart talk, bool dropped)
        {
            // Logged once per NPC and dialog (the heartbeat repeats every ~110 ms for as long as the conversation stays open).
            var key = $"{npc}|talk-dropped|{talk.Script}";
            if (dropped)
            {
                Trace(key, $"ARC-SCRIPT-2760 heartbeat-talk dropped: a conversation is open npc={npc} script={ran.Run!.Script} dialog={talk.Script}");
                return;
            }
            Forget(key);
            GD.Print($"ARC-SCRIPT-047 heartbeat-talk npc={npc} point={point} script={ran.Run!.Script} dialog={talk.Script} line={talk.Line} node={talk.Node}");
        }

        public void HeartbeatStates(string npc, int point, AreaScriptedUse ran)
        {
            var states = ran.Run!.Effects.ObjectStates;
            app._heartbeatKills += states.Count(s => s.Change == ScrObjectStateChange.Kill);
            app._heartbeatOffs += states.Count(s => s.Change == ScrObjectStateChange.ToggleOff);
            GD.Print($"ARC-WORLD-114 heartbeat npc={npc} point={point} script={ran.Run.Script} outcome={ran.Run.Outcome} states=" + string.Join(",", states.Select(s => $"{s.Change}:{s.Object.Code}")));
        }

        // A skip default (the script's return, or one by rule: a missing script, the end of the script, the line budget) stops the tick's pass; logged once per NPC, point and stop.
        public void HeartbeatSkipped(string npc, int point, AreaScriptedUse ran) =>
            Trace($"{npc}|{point}|skip|{ran.Run!.Script}|{ran.Run.Stop}", $"ARC-WORLD-114 heartbeat-skip npc={npc} point={point} script={ran.Run.Script} stop={ran.Run.Stop}");

        public void CombatScriptRan(string npc, int point, AreaScriptedUse ran) =>
            Trace($"{npc}|{point}|ran|{ran.Run!.Script}", $"ARC-SCRIPT-2820 combat-script npc={npc} point={point} script={ran.Run.Script} outcome={ran.Run.Outcome} stop={ran.Run.Stop}");

        public void DyingRan(SessionDyingRequest request, AreaScriptedUse ran, bool stops) =>
            GD.Print($"ARC-DEV-312 dying victim={request.Victim} killer={request.Killer ?? "-"} outcome={ran.Outcome} run={ran.Run!.Outcome} stop={ran.Run.Stop} stops-death={stops} detail={ran.Detail}");

        public AreaScriptedUse Awarded(AreaUseScriptHost host, AreaScriptedUse ran) => app.Awarded(host, ran);
        public int? HomeMapOf(string opener) => app.CompanionHomeMap(opener);

        public void UnlockRan(string entity, string opener, AreaScriptedUse ran)
        {
            if (ran.Run is not null)
                GD.Print($"ARC-SCRIPT-2860 unlock-script entity={entity} opener={opener} outcome={ran.Outcome} run={ran.Run.Outcome} detail={ran.Detail}");
            foreach (var line in app.ScriptLineEntries(ran.Printed)) app.PostMessage(line, "unlock script line");
        }

        public Func<ScrTeleport, string?>? DoorTeleportRefusal(Arcanum.Data.Area.AreaObjectRecord door, bool hero) =>
            hero && app._mapTransfers is { } transfers ? teleport => transfers.DoorTeleportRefusal(door, teleport) : null;

        public void DoorScriptRan(Arcanum.Data.Area.AreaObjectRecord row, ScrObjectRef opener, bool hero, AreaScriptedUse ran, bool stops)
        {
            var transfers = hero ? app._mapTransfers : null;
            GD.Print($"ARC-WORLD-1668 door-use-script entity={AreaUseScriptHost.EntityId(row)} opener={opener.Code} outcome={ran.Outcome} run={ran.Run?.Outcome.ToString() ?? "-"} stops={stops} detail={ran.Detail}");
            foreach (var entry in app.ScriptLineEntries(ran.Printed)) app.PostMessage(entry, "door script line");
            app.QueueScriptTalk(ran);
            if (transfers is not null && ran.Outcome == AreaScriptedUseOutcome.TeleportRefused)
            { app._areaUseStatus = $"door script teleport refused: {ran.Detail}"; app.RefreshAreaStatus(); }
            if (transfers is not null && ran.Outcome == AreaScriptedUseOutcome.Teleport && ran.Teleport is { } asked)
            {
                var queued = transfers.QueueDoorTeleport(row, ran.Run!.Script ?? 0, asked);
                GD.Print($"ARC-WORLD-1805 door-teleport entity={AreaUseScriptHost.EntityId(row)} outcome={queued.Outcome} to={queued.Site?.DestinationCatalogue} arrival={queued.Site?.Arrival} reason={queued.Reason}");
                if (queued.Outcome == AreaUseOutcome.Accepted) { app._areaUseStatus = $"door script teleport queued to ({queued.Site!.Arrival.X},{queued.Site.Arrival.Y})"; app.RefreshAreaStatus(); }
            }
        }

        public void DangerHookRan(SessionDangerHook hook, int point, AreaScriptedUse ran) =>
            GD.Print($"ARC-AI-1530 danger-hook npc={hook.Attachee} point={point} target={(hook.Triggerer is { } who ? (who.IsHero ? "pc" : who.Entity) : "-")} outcome={ran.Outcome} run={ran.Run!.Outcome} stop={ran.Run.Stop} detail={ran.Detail}");
    }

    // ARC-SCRIPT-4323: the viewer's side of the AI scene's common providers (AreaAiAssembly.Scene in Arcanum.World): its door host, portals, group, dialog state, hero cell and overlay.
    private sealed class ViewerAiSceneLive(TerrainViewerApp app) : IAiSceneLive
    {
        public GameSessionOwner? Session => app._areaSession;
        public AreaDoorHost? Doors => app._areaDoors;
        public AreaPortals? Portals => app._areaPortals;
        public AreaCompanionGroup? Group => app._areaCompanions;
        public AreaConversationState? TalkState => app._conversationHost?.State;
        public CellCoord? HeroCell() => app._worldActor.Session is AreaGridSession hero && hero.Chart.ToWorld(hero.State.CommittedCell) is var cell ? new(checked((int)cell.X), checked((int)cell.Y)) : null;
        public AreaPcOverlay Overlay => app.PcOverlay;
        public AiParameterTable? Parameters => app._companionData?.Data?.Table ?? (app._arguments is { } arguments ? app.MapCompanionData(arguments.ModulePath)?.Table : null);
        public bool HumanTiming => app._worldActor.Session is AreaGridSession grid && grid.Timing is not null;
        public GaitTiming? BodyTiming(string entity) => app.NpcBodyTiming(entity);
        public Func<string, (SessionNpcAdvancement Loaded, Arcanum.Simulation.Character.AdvancementModifiers Modifiers)?>? NpcSheet => app.AreaFollowerSheet;
        public AreaScriptHooks Hooks => app.ScriptHooks;
    }
}
