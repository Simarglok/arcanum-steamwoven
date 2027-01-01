using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.Scr;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-SCRIPT-4327: the viewer's side of the dialog flow that lives in Arcanum.World (AreaDialogFlow): its windows, voice, bubbles, interface stack and live reads, the window ends of a dialog (barter, schematic,
// world map, NPC sheet, item service) and the companion rebind. Nothing here decides a rule; the order of a start and a finish is the flow's.
public partial class TerrainViewerApp
{
    private sealed class ViewerDialogLive(TerrainViewerApp app) : IDialogFlowLive
    {
        public AreaConversationHost? Host => app._conversationHost;
        public AreaConversationHost? HostOf(AreaSpeaker speaker) => app.HostOf(speaker);
        public AreaCanSpeak CanSpeak => app.CanSpeak;
        public int ShownMap => app.CurrentAreaMap;
        public bool ConversationOpen => app.ConversationOpen;
        public bool HeroDownForDialog => app.WindowRefusedForHero(InterfaceMode.Dialog);
        public bool ProgrammaticOpenBlocked => app.ProgrammaticOpenBlocked;
        public bool HeroHeldInCombatMode => app.HeroInCombatMode && !app._areaSession!.QueryCanExitCombatMode(app.CombatExitFacts());
        public bool SpeakerSilentDead(AreaSpeaker speaker) => app.SpeakerDead(speaker) && !app.SpeakerSpokenWith(speaker);

        public bool CanStart(bool replaceWindows) =>
            app._conversationHost is not null && app._conversationPanel is not null && (replaceWindows || app.WindowCanOpen(InterfaceMode.Dialog));

        public bool CanOpenWindow() => app.WindowCanOpen(InterfaceMode.Dialog);
        public bool LeaveCombatModeForDialog() => app.LeaveCombatModeForDialog();

        // ARC-WORLD-118: in a native smoke a conversation a script opens on its own (a companion's or the PC's step onto a script tile, a sector run) would quarantine the world and stop the smoke's own walk, so only a stage
        // that observes it lets it open; the script's run stands, the conversation is logged as held. ARC-UI-1125: an open window does not stop it (the opener replaces it); a panel outside the stack still does (the original
        // knows none of them, so this guard is the viewer's own).
        public bool ScriptedStartHeld(ScrDialogStart dialog, AreaSpeaker speaker)
        {
            if (app._nativeSmoke && !app._smokeTakesScriptedConversations)
            {
                GD.Print($"ARC-WORLD-118 scripted conversation held by the smoke script={dialog.Script} node={dialog.Node} speaker={speaker.ScriptId}");
                return true;
            }
            if (app._conversationHost is null || app._conversationPanel is null || app.ProgrammaticOpenBlocked)
            {
                GD.Print($"ARC-SCRIPT-046 scripted conversation not opened script={dialog.Script} node={dialog.Node}: a panel is open");
                return true;
            }
            return false;
        }

        public void StartRan() { }
        public void ScriptedStarting() { app._conversationNotice = null; app._talkOpenPending = null; app._conversationEndPending = null; }

        public void ShowPair(AreaSpeaker speaker) { if (app._worldActor.Session is AreaGridSession grid) app.CentreGameView(AreaTalkView.Centre(grid.Chart, grid.State.CommittedCell, app.SpeakerPresent(speaker, includeDead: true) ? app.SpeakerCell(speaker) : null)); }
        public void OpenWindow(AreaSpeaker speaker, AreaConversationStart start) => app.OpenConversationWindow(speaker, start);
        public void CloseWindow(AreaSpeaker? speaker) => app.CloseWindowMode(InterfaceMode.Dialog);
        public bool ClearWindowsForOpen(string who) => app.ClearWindowsForProgrammaticOpen(InterfaceMode.Dialog, who);
        public void AdmitCompanionSpeakers() => app.AdmitCompanionSpeakers();
        public void Quarantine() => app.QuarantineWorld();

        public void SpeakFinalLine(DialogConversation conversation, bool bubble) => app.SpeakFinalLine(conversation, bubble);

        public void ShowGreeting(AreaSpeaker speaker, AreaConversationStart start)
        {
            var owner = AreaConversationState.EntityId(speaker.Row);
            // ARC-SCRIPT-4156: a refused can-speak is an empty line: it replaces the NPC's bubble.
            if (start.EmptyLine && app._floaters is { } shown && shown.Bubbles.Remove(owner)) shown.Redraw();
            // ARC-UI-2029 (TB26): the greeting is a speech display with the hero as listener (0x5681C0): the NPC turns to it when idle.
            if (start.GreetingLine is not null || start.EmptyLine) app.AreaAiHostNow()?.FaceListener(owner, Arcanum.Simulation.Ai.AiSchedulerRules.Pc);
        }

        public void DeadTalkEnded(AreaSpeaker speaker, AreaConversationStart start)
        {
            if (app._floaters is { } layer && layer.Bubbles.Remove(AreaConversationState.EntityId(speaker.Row))) layer.Redraw();
        }

        public void ReleaseVoice() => app.ReleaseDialogVoice();

        public void CompanionsChanged()
        {
            if (app._areaSession is { } party) app._areaCompanions?.Refresh(party);
            // ARC-WORLD-037: in map mode a speaker that joined (or left) becomes (or stops being) a moving companion.
            if (app._readyMapName is not null && app._areaSession is not null && app._conversationHost is { PartyWired: true }) { app.RecordAreaCompanions("dialog"); app.BindAreaCompanions(); }
        }

        public void ExpireBubble(AreaSpeaker? speaker) => app.ExpireDialogLineBubble(speaker);

        public void WindowEnd(DialogConversation conversation, AreaConversationHost talkHost)
        {
            // ARC-TECHNOLOGY-006: SU ended the talk; the window opens with the NPC as crafter and the talk does not resume (NC2).
            if (conversation.End is { Kind: DialogEndKind.SchematicWindow } && talkHost.TakeSchematicCrafter() is { } crafter && app._areaSession is not null)
                app.QueueDialogSchematics(crafter);
            // ARC-UI-050: b: ended the talk; the barter window opens with the speaker as merchant and the talk does not resume (BT7).
            if (conversation.End is { Kind: DialogEndKind.BarterWindow } && talkHost.TakeBarterMerchant() is { } merchant && app._areaSession is not null)
                app.QueueDialogBarter(talkHost, merchant);
            // ARC-SCRIPT-1358: l: ended the talk; the world map opens as for the bar's Map button and the talk does not resume (ledger VA5).
            if (conversation.End is { Kind: DialogEndKind.WorldMapWindow } && talkHost.TakeWorldMapRequest() == true && app._areaSession is not null)
                app.QueueDialogWorldMap();
            // ARC-UI-088: c-e ended the talk; the NPC's character sheet opens and the talk does not resume (WN2).
            if (conversation.End is { Kind: DialogEndKind.NpcSheetWindow } && talkHost.TakeNpcSheetSpeaker() is { } sheetSpeaker && app._areaSession is not null)
                app.QueueDialogNpcSheet(talkHost, sheetSpeaker);
            // ARC-UI-1731: ii or ri ended the talk; the item identify or repair window opens and the talk does not resume (WN1, WN2).
            if (conversation.End is { Kind: DialogEndKind.ItemIdentifyWindow or DialogEndKind.ItemRepairWindow } && talkHost.TakeItemServiceRequest() is { } serviceRequest && app._areaSession is not null)
                app.QueueDialogItemService(talkHost, serviceRequest);
        }

        public void Log(string line) => GD.Print(line);
        public void Notice(string? notice) => app._conversationNotice = notice;
        public void Refresh() => app.RefreshReadyStatus();
        public void Report(string kind, AreaSpeaker speaker, string? detail = null) { }
    }
}
