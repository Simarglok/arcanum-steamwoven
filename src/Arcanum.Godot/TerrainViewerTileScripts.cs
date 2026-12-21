using Arcanum.Data.Traversal;
using Arcanum.Scripting.Scr;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-SCRIPT-4322 (slice 3a of #4292): the viewer's live side of the shared tile-script passes (MapEntryPass, NpcTileScripts, CompanionTileScripts in Arcanum.World): the passes decide the order and what runs; this
// reports to the status line and the log and opens the conversations a run asked for.
public partial class TerrainViewerApp
{
    private ITileScriptLive? _tileScripts;

    private ITileScriptLive TileScripts => _tileScripts ??= new ViewerTileScriptLive(this);

    private sealed class ViewerTileScriptLive(TerrainViewerApp app) : ITileScriptLive
    {
        public bool ConversationOpen => app.ConversationOpen;

        public void BeforeHeroEntry(MapEntry step)
        {
            if (step.From == step.To) GD.Print($"ARC-DEV-351 hero arrival tile {step.To.X},{step.To.Y} requestsRefused={step.RequestsRefused}");
        }

        // The status line shows a transfer, a refused exit and a run that printed; refusals and silent runs are logged only, and nothing replaces an accepted transfer while it is pending.
        // A jump point's line carries the printed lines of the tile script run with it.
        public void HeroEntered(MapEntry step, AreaMapUseResult entered, bool transferQueued)
        {
            var transfers = app._mapTransfers!;
            var trigger = entered.Site!.Trigger;
            var shown = entered.Outcome is AreaUseOutcome.Accepted or AreaUseOutcome.DestinationUnavailable
                || (entered.Outcome == AreaUseOutcome.ScriptEnded && transfers.LastScripted is { Lines.Count: > 0 });
            if (shown && !transferQueued && (transfers.Pending is null || entered.Outcome == AreaUseOutcome.Accepted))
            {
                app._areaUseStatus = (trigger switch
                {
                    Arcanum.Data.Maps.MapTransitionTrigger.JumpPoint => "jump point: ",
                    Arcanum.Data.Maps.MapTransitionTrigger.SectorEntry => "sector script: ",
                    _ => "tile script: ",
                }) + (entered.Outcome == AreaUseOutcome.ScriptEnded ? "ran" + app.ScriptedLines() : app.DescribeMapUse(entered));
                app.RefreshAreaStatus();
            }
            GD.Print("ARC-WORLD-031 enter " + System.Text.Json.JsonSerializer.Serialize(new { Trigger = trigger.ToString(), Cell = step.To,
                Outcome = entered.Outcome.ToString(), entered.Reason }));
        }

        // ARC-SCRIPT-046: a run that asked for a conversation opens it (a later one is not opened while it is).
        public void HeroScriptDone(AreaMapTransfers transfers)
        {
            app.PostScriptedLines();
            if (transfers.LastScripted?.Dialog is { } talk) app.BeginScriptedConversation(talk);
        }

        public void HeroSectorEntered(MapEntry step, AreaMapUseResult sector, bool transferQueued) => HeroEntered(step, sector, transferQueued);

        public void RunFollowersNewSector() => app.RunFollowersNewSector();

        public void TransferQueued() => app.StopWorldRoute("ROUTE_REPLACED_BY_TRANSFER");

        public void CompanionRan(AreaCompanion companion, AreaStepCell cell, AreaScriptedUse ran)
        {
            if (ran.Outcome != AreaScriptedUseOutcome.NoTeleport || ran.Dialog is not null || ran.Lines.Count > 0)
                GD.Print("ARC-SCRIPT-046 companion-tile " + System.Text.Json.JsonSerializer.Serialize(new { Script = companion.Speaker.ScriptId, Cell = cell,
                    Outcome = ran.Outcome.ToString(), ran.Detail, Dialog = ran.Dialog?.Script, Node = ran.Dialog?.Node }));
            if (ran.Dialog is { } dialog) app.BeginScriptedConversation(dialog);
        }

        public void NpcRan(string npc, int? homeMap, AreaStepCell at, AreaScriptedUse ran)
        {
            app._npcTileRuns.Add((npc, at, ran.Outcome, ran.Detail));
            if (app._npcTileRuns.Count > 64) app._npcTileRuns.RemoveAt(0);
            if (NpcTileScripts.Did(ran) || NpcTileLogAll)
                GD.Print("ARC-DEV-206 npc-tile " + System.Text.Json.JsonSerializer.Serialize(new { Npc = npc, Cell = new { at.X, at.Y },
                    Outcome = ran.Outcome.ToString(), ran.Detail, Dialog = ran.Dialog?.Script, Node = ran.Dialog?.Node,
                    Lines = ran.Run is { } run ? string.Join(' ', run.Trace.Select(t => $"{t.Line}:c{t.Condition}{(t.Held ? '+' : '-')}a{t.Action}")) : null }));
            if (ran.Dialog is { } dialog) app.BeginScriptedConversation(dialog);
        }

        // A companion carried here is the group's (its record may be unresolved for the host, which then reads as dead): its death is the session's.
        public bool NpcGone(string npc, bool carried) => app.AreaAiHostNow() is not { } host || (!carried && host.Gone(npc));
        public bool NpcGoneOrDead(string npc, bool carried) =>
            app.AreaAiHostNow() is not { } host || (carried ? app._areaSession?.QueryNpcDead(npc) == true : host.Gone(npc) || host.DeadCritter(npc));
    }
}
