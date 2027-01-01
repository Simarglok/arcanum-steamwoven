using Arcanum.Data;
using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Reaction;

namespace Arcanum.World;

/// <summary>
/// ARC-SCRIPT-4327 (slice 3b of #4292): what the dialog flow needs from the side that shows a conversation, kept narrow. The viewer implements it over its windows, voice, bubbles, interface stack and live reads
/// (<c>ViewerDialogLive</c>); the headless quest kit implements it over a conversation it holds without a window (<c>QuestDialogLive</c>). Nothing here decides a rule: the refusals, the order of the start and the
/// finish are <see cref="AreaDialogFlow"/>'s; this is only what it reads and what it shows.
/// </summary>
public interface IDialogFlowLive
{
    // ---- reads ----

    /// <summary>The conversation host of the shown map (null before a map is bound).</summary>
    AreaConversationHost? Host { get; }
    /// <summary>The host that lists <paramref name="speaker"/> (a speaker's index means something only in the host that holds it); null for a speaker no host lists.</summary>
    AreaConversationHost? HostOf(AreaSpeaker speaker);
    /// <summary>The can-speak test of the original (0x4AD800) over the shown map's session, hosts and companions.</summary>
    AreaCanSpeak CanSpeak { get; }
    /// <summary>The runtime number of the shown map.</summary>
    int ShownMap { get; }
    /// <summary>A dialog window is open now (mode 3).</summary>
    bool ConversationOpen { get; }
    /// <summary>The hero is dead or unconscious: the dialog opener refuses (ARC-UI-2030).</summary>
    bool HeroDownForDialog { get; }
    /// <summary>A panel outside the interface stack (the Esc menu, a save list, a cover, a modal report) holds a programmatic open (ARC-UI-1125).</summary>
    bool ProgrammaticOpenBlocked { get; }
    /// <summary>The hero is held in combat mode by the exit gate (ARC-COMBAT-1935): a talk that waits for it stays pending quietly.</summary>
    bool HeroHeldInCombatMode { get; }
    /// <summary>The speaker is a dead body with no spoken-with-dead spell flag (ARC-COMBAT-005): looted, not talked to.</summary>
    bool SpeakerSilentDead(AreaSpeaker speaker);

    // ---- the start ----

    /// <summary>Whether a talk may start at all: a host and a window to show it (a click also needs no other window open, ARC-DEV-109).</summary>
    bool CanStart(bool replaceWindows);
    /// <summary>Whether the dialog window can open now (it is not on the stack and no other window mode is).</summary>
    bool CanOpenWindow();
    /// <summary>The leave of combat mode that a dialog start ends with (ARC-COMBAT-004): false when the hero must stay in it (under attack).</summary>
    bool LeaveCombatModeForDialog();
    /// <summary>A scripted start that the live side holds or blocks before anything runs (a native smoke that does not observe scripted conversations, a panel outside the stack); true says it did, and logged why.</summary>
    bool ScriptedStartHeld(ScrDialogStart dialog, AreaSpeaker speaker);
    /// <summary>The view goes to the pair, once (<see cref="AreaTalkView"/>); before the window of the talk opens, or before the last line of a talk that ends at its start.</summary>
    void ShowPair(AreaSpeaker speaker);
    /// <summary>Opens the window of a conversation that starts, turning the hero to the speaker first (ARC-UI-2029) and describing the speaker after (ARC-UI-1120); the flow has set its state.</summary>
    void OpenWindow(AreaSpeaker speaker, AreaConversationStart start);
    /// <summary>Closes the dialog window (nothing resumes here: the flow's finish does).</summary>
    void CloseWindow(AreaSpeaker? speaker);
    /// <summary>A programmatic opener (a talk goal, a script) replaces the windows that are open (ARC-UI-1125); false when it must not open.</summary>
    bool ClearWindowsForOpen(string who);
    /// <summary>Listens for the companions standing here as speakers of the host (idempotent; ARC-DEV-081).</summary>
    void AdmitCompanionSpeakers();
    /// <summary>A scripted start is certain to go on: the notice clears and a talk a talk goal had asked for, or an end the AI gate asked for, is dropped (the viewer's pending ones).</summary>
    void ScriptedStarting();
    /// <summary>The speaker's dialog script (or the scripted start) has run: what it queued (the floating lines) may be taken now, before the start is presented.</summary>
    void StartRan();
    /// <summary>The world stops its walk and the held input for the conversation (the viewer's QuarantineWorld).</summary>
    void Quarantine();

    // ---- showing and finishing ----

    /// <summary>The NPC's last line is spoken as the dialog ends (ARC-UI-2028): the voice, and with <paramref name="bubble"/> the line as a bubble (the speaker faces the hero first).</summary>
    void SpeakFinalLine(DialogConversation conversation, bool bubble);
    /// <summary>A generic greeting or an empty line is shown as a floating line over the speaker (ARC-DEV-324, ARC-UI-2029): the old bubble goes for an empty line, an idle speaker turns to the hero.</summary>
    void ShowGreeting(AreaSpeaker speaker, AreaConversationStart start);
    /// <summary>A talk goal ended at a dead NPC (ARC-AI-1320): its old bubble of a generic greeting is replaced by nothing.</summary>
    void DeadTalkEnded(AreaSpeaker speaker, AreaConversationStart start);
    /// <summary>The voice of the conversation stops holding the host (ARC-UI-045).</summary>
    void ReleaseVoice();
    /// <summary>A speaker that joined or left becomes or stops being a companion (the viewer's <c>BindAreaCompanions</c>), before the script resumes.</summary>
    void CompanionsChanged();
    /// <summary>The speaker's line bubble stops being persistent at the dialog's end (ARC-UI-2027).</summary>
    void ExpireBubble(AreaSpeaker? speaker);
    /// <summary>The window a dialog end asks for (a barter, a schematic, the world map, the NPC's sheet, an item service) is queued; the talk does not resume (BT7, NC2, VA5, WN1, WN2).</summary>
    void WindowEnd(DialogConversation conversation, AreaConversationHost host);

    // ---- reports ----

    /// <summary>A line for the log.</summary>
    void Log(string line);
    /// <summary>The notice of the status line (null clears it).</summary>
    void Notice(string? notice);
    /// <summary>The status line and the ready state are refreshed.</summary>
    void Refresh();
    /// <summary>The conversation's outcome, for a side that keeps an event log: <c>dialog-none</c>, <c>dialog-open</c>, <c>dialog-waits</c>, <c>resumed</c>.</summary>
    void Report(string kind, AreaSpeaker speaker, string? detail = null);
}

/// <summary>
/// ARC-SCRIPT-4327: the dialog flow of the game in Arcanum.World, shared by the viewer and the quest kit: a talk request's start and its presentation, a scripted start, the heartbeat's talk and the finish of a conversation
/// with the speaker's script resume. It was the viewer's <c>BeginConversation</c>, <c>PresentTalkStart</c>, <c>BeginScriptedConversation</c>, <c>FinishConversation</c> and the pending heartbeat talk (ARC-SCRIPT-005, 046, 047, 009,
/// 2760, 4143, 4156); the kit's <c>QuestTalk</c> was their twin. The windows, voice, bubbles, barter, schematic, map and sheet window ends and the live reads stay behind <see cref="IDialogFlowLive"/>.
/// </summary>
public sealed class AreaDialogFlow(IDialogFlowLive live)
{
    /// <summary>The speaker of the open conversation, whose dialog script resumes when the DLG returns to it (ARC-SCRIPT-009).</summary>
    public AreaSpeaker? Speaker { get; set; }
    /// <summary>The start of the open conversation: the voice reads it while the conversation is open, smokes read its status.</summary>
    public AreaConversationStart? VoiceStart { get; set; }
    /// <summary>The session party port of the open conversation, for a refused JO/UW's reason (ARC-WORLD-016).</summary>
    public SessionDialogPartyPort? Party { get; set; }
    /// <summary>The open conversation was started by a script's dialog action at another point than the dialog point (ARC-SCRIPT-046).</summary>
    public bool Scripted { get; set; }
    /// <summary>How many dialogs ended at their start on the NPC's last line (read by the self-test and the talk smoke).</summary>
    public int FinalLineStarts { get; set; }
    /// <summary>How many talk goals ended at a dead NPC's script (ARC-AI-1320; the smoke counts it).</summary>
    public int DeadTalkStarts { get; set; }
    /// <summary>The status of the last dead talk's start.</summary>
    public AreaConversationStartStatus? DeadTalkStatus { get; set; }
    /// <summary>The conversation a script asked for (a heartbeat, a deferred call, a used object, a break), opened at the next safe point (ARC-SCRIPT-047); <see cref="AskTalk(ScrDialogStart)"/> sets it.</summary>
    public ScrDialogStart? HeartbeatDialog { get; private set; }
    // The start tests were asked for HeartbeatDialog at the script's own moment and let it go on.
    private bool _accepted;
    private bool _askedOpened;
    /// <summary>The NPC of a talk whose start was accepted and whose window opens after the pump: the hero's conversation partner already, as in the original, where the dialog is open from the script's call on. Its AI pass starts nothing meanwhile.</summary>
    public string? AcceptedPartner => _accepted ? HeartbeatDialog?.Npc?.Code : null;
    /// <summary>The refused talks that wait for their moment (Steamwoven).</summary>
    public AreaWaitingTalks Waiting { get; } = new();

    // ---- refusals ----

    // What the tests of a dialog start say: it goes on, a refusal whose reason passes, or one that ends the talk.
    private enum StartAnswer { Free, NotNow, Never }

    /// <summary>
    /// ARC-UI-2030, ARC-SCRIPT-4156 (0x567460, the dialog-start callback that only a script's dialog action reaches, SU11): true when the start is refused. In order: the hero dead or unconscious, the NPC that cannot speak
    /// to the hero (<see cref="CannotSpeak"/>), a second dialog (mode 3), then the combat-mode leave (ARC-COMBAT-004: a dialog leaves combat mode first and does not start while the hero is under attack). Every refusal
    /// is silent: nothing is opened, floated or said and the open window stays. A talk request asks none of this before the NPC's dialog script.
    /// </summary>
    public bool StartRefused(AreaSpeaker speaker) => Judge(speaker) != StartAnswer.Free || !live.LeaveCombatModeForDialog();

    // The tests before the combat-mode leave, in their order; quiet for a waiting talk, which asks them every frame.
    private StartAnswer Judge(AreaSpeaker speaker, bool quiet = false)
    {
        if (live.HeroDownForDialog)
        {
            if (!quiet)
            {
                live.Notice("no dialog: the hero is dead or unconscious");
                live.Log($"ARC-UI-2030 dialog start refused: hero down script={speaker.ScriptId}");
            }
            return live.CanSpeak.HeroDead ? StartAnswer.Never : StartAnswer.NotNow;
        }
        var answer = live.CanSpeak.DialogStart(speaker);
        if (answer != CanSpeakRules.Free)
        {
            if (!quiet) TellCannotSpeak(speaker, answer);
            return answer == CanSpeakRules.DeadAnswer ? StartAnswer.Never : StartAnswer.NotNow;
        }
        if (!live.ConversationOpen || SpeakerGone) return StartAnswer.Free;
        if (!quiet) live.Log($"ARC-SCRIPT-4156 dialog start refused: a conversation is open script={speaker.ScriptId}");
        return StartAnswer.Never;
    }

    /// <summary>
    /// The can-speak test at flag 0 (0x4AD800: the NPC's can-speak head, its combat focus or flight, a run that refuses the level-2 interrupt), asked by the dialog start and by the generic greeting (0x4132A0): true, with a
    /// notice, when the NPC cannot speak. The interrupt of the NPC's runs happens inside it.
    /// </summary>
    public bool CannotSpeak(AreaSpeaker speaker)
    {
        var answer = live.CanSpeak.DialogStart(speaker);
        if (answer == CanSpeakRules.Free) return false;
        TellCannotSpeak(speaker, answer);
        return true;
    }

    private void TellCannotSpeak(AreaSpeaker speaker, int answer)
    {
        live.Notice($"no dialog: the NPC cannot speak (answer {answer})");
        live.Log($"ARC-UI-2030 dialog start refused: can-speak answer={answer} script={speaker.ScriptId}");
    }

    // ---- a talk request ----

    /// <summary>
    /// A talk request at <paramref name="speaker"/>. <paramref name="replaceWindows"/> (ARC-UI-1125): a talk the hero's goal 21 asked for (not a click, which the game view's guard keeps out of every window): an open window
    /// other than a dialog leaves first, as the original's dialog opener pops the top mode and pushes mode 3 (0x553320), after the combat tests (0x567460 returns before it pops).
    /// </summary>
    public void BeginConversation(AreaSpeaker speaker, bool replaceWindows = false)
    {
        if (!live.CanStart(replaceWindows)) return;
        // ARC-AI-1320 (GT122): the talk goal's call (0x57CC70) runs the speaker's script point 9 before the dialog start's refusals, and a dead NPC without the spoken-with flag opens no window.
        if (replaceWindows && live.SpeakerSilentDead(speaker)) { BeginDeadTalk(speaker); return; }
        // One conversation is held: with one open the second start only asks the refusals (the NPC's interrupt stays) and runs no script; the talk goal's dialog is dropped before this.
        if (replaceWindows && live.ConversationOpen) { StartRefused(speaker); live.Refresh(); return; }
        live.Quarantine();
        live.Notice(null);
        if (live.HostOf(speaker) is not { } host) { live.Notice($"dialog NPC script {speaker.ScriptId} has no host here"); live.Refresh(); return; }
        // ARC-SCRIPT-4156 (SU15, SU21; 0x57CC70): point 9 runs first with no test. The refusals, the NPC's interrupt and the combat-mode leave are the dialog action's start (0x567460, asked after the run's effects,
        // ARC-SCRIPT-1598); a run-default talk asks only can-speak, for the greeting; a skip default without a dialog action asks nothing.
        AreaConversationStart start;
        try { start = host.Begin(speaker, startRefused: StartRefused, greetingRefused: CannotSpeak); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or DatException)
        {
            start = new(AreaConversationStartStatus.EntryError, null, speaker, exception.GetType().Name);
        }
        live.StartRan();
        // An NPC a change script gave its dialog script talks as the speaker the host listed for it, not as the greeter that was clicked.
        if (start.Speaker is { } talker && talker.Row.Key == speaker.Row.Key) speaker = talker;
        PresentTalkStart(host, speaker, start, replaceWindows);
    }

    /// <summary>
    /// ARC-AI-1320 (GT122, 0x57CC70 for a body without spell flag 0x2000000): the talk goal reached its last node with the dead NPC: its dialog script (point 9) runs with the hero as the triggerer and its effects apply (0x441980 has no death test).
    /// A dialog action ends at the start callback 0x567460, which refuses silently (no window, no reaction conversation); a script that runs default makes the generic greeting, which for a body is the empty line: the old bubble of
    /// the body is replaced by nothing, no sound plays and the body is neither turned nor interrupted. The hero is not turned either.
    /// </summary>
    private void BeginDeadTalk(AreaSpeaker speaker)
    {
        live.Notice(null);
        if (live.HostOf(speaker) is not { } host) { live.Notice($"dialog NPC script {speaker.ScriptId} has no host here"); live.Refresh(); return; }
        AreaConversationStart start;
        try { start = host.Begin(speaker, deadTarget: true); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or DatException)
        {
            start = new(AreaConversationStartStatus.EntryError, null, speaker, exception.GetType().Name);
        }
        live.StartRan();
        if (start.Status == AreaConversationStartStatus.GenericGreeting) live.DeadTalkEnded(speaker, start);
        DeadTalkStarts++; DeadTalkStatus = start.Status;
        live.Log($"ARC-AI-1320 dead target talk status={start.Status} detail={start.Detail} script={speaker.ScriptId}");
        live.Refresh();
    }

    /// <summary>What a talk request shows after its dialog script ran: nothing (a refused start, a script that skipped default), the generic greeting, or the dialog window.</summary>
    public void PresentTalkStart(AreaConversationHost host, AreaSpeaker speaker, AreaConversationStart start, bool replaceWindows)
    {
        if (start.Status == AreaConversationStartStatus.DialogStartRefused) { live.Report("dialog-none", speaker, start.Status.ToString()); live.Refresh(); return; }
        var shows = AreaTalkPresentation.Of(start);
        // ARC-SCRIPT-4143 (SU15, 0x57CC70): a dialog point that answered skip default without a dialog action ends the talk request: no window opens and an open one stays; what the run did (a floating line) is all the player sees.
        if (shows == AreaTalkShows.Nothing)
        {
            live.Log($"ARC-SCRIPT-005 conversation status={start.Status} detail={start.Detail} phase=");
            live.Report("dialog-none", speaker, start.Status.ToString());
            // The run's effects may have changed the party, as at any dialog end.
            Finish(null, resume: false);
            VoiceStart = start; // smokes read the status; the voice acts only while a conversation is open
            return;
        }
        // ARC-DEV-324 (B24, GT219): a talk whose dialog point ran default shows the generic greeting as a floating line over the NPC (the host queued it on
        // AreaScriptHost.TakeFloats) and opens no window (0x57CC70 calls 0x5681C0 for the text and 0x568540 for the floater).
        if (shows == AreaTalkShows.Greeting)
        {
            VoiceStart = start; // smokes read the status; the voice acts only while a conversation is open
            live.ShowGreeting(speaker, start);
            live.Report("dialog-none", speaker, start.Status.ToString());
            live.Log($"ARC-DEV-324 generic greeting speaker={speaker.ScriptId} line={start.GreetingLine ?? "none"} detail={start.Detail}");
            live.Refresh();
            return;
        }
        if (EndsAtStart(speaker, start, scripted: false)) { live.Report("dialog-none", speaker, "EndsAtStart"); live.Refresh(); return; }
        if (replaceWindows && !live.ClearWindowsForOpen("talk goal dialog")) return;
        OpenConversation(speaker, start);
        live.Report("dialog-open", speaker);
        live.Log($"ARC-SCRIPT-005 conversation status={start.Status} detail={start.Detail} phase={start.Conversation?.Phase}");
        // ARC-WORLD-058: the greeting texts (read at the host's first conversation) and where the first NPC line came from.
        if (host.GreetingTexts is { } texts)
            live.Log($"ARC-WORLD-058 greeting texts status={texts.Status} detail={texts.Detail} line={start.Conversation?.NpcLine?.Origin?.Kind.ToString() ?? "record"}");
        live.Refresh();
    }

    // ---- a scripted start ----

    /// <summary>
    /// ARC-SCRIPT-046: opens the conversation a tile script (or a script it called) asked for with its dialog action, the PC with <paramref name="speaker"/>, as a talk opens (combat mode left first; none while the hero is under
    /// attack or a window is modal). The run's effects are applied already; the DLG starts at the action's node without a dialog script run.
    /// </summary>
    public void BeginScriptedConversation(AreaSpeaker speaker, ScrDialogStart dialog) => BeginScripted(speaker, dialog, accepted: false);

    // accepted: the tests before the combat-mode leave were asked already, at the script's moment or for a talk that waited. What the rest of the pump may have changed since is asked again, without the interrupt: a hero
    // that fell and an NPC that can no longer speak.
    private void BeginScripted(AreaSpeaker speaker, ScrDialogStart dialog, bool accepted)
    {
        EndTalkOfTheGone();
        if (live.ScriptedStartHeld(dialog, speaker)) return;
        if (live.HostOf(speaker) is not { } host) { live.Notice($"dialog NPC script {speaker.ScriptId} has no host here"); live.Refresh(); return; }
        var answer = accepted && !live.HeroDownForDialog && live.CanSpeak.StillAble(speaker) ? StartAnswer.Free : Judge(speaker);
        if (answer == StartAnswer.Free && !live.LeaveCombatModeForDialog()) answer = StartAnswer.NotNow;
        if (answer != StartAnswer.Free) { TakeRefusal(speaker, dialog, answer); return; }
        live.Quarantine();
        live.ScriptedStarting();
        AreaConversationStart start;
        try { start = host.BeginScripted(speaker, dialog); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or DatException)
        {
            start = new(AreaConversationStartStatus.EntryError, null, speaker, exception.GetType().Name);
        }
        live.StartRan();
        if (EndsAtStart(speaker, start, scripted: dialog.Point != ScrPoint.Dialog)) { live.Report("dialog-none", speaker, "EndsAtStart"); live.Refresh(); return; }
        if (!live.ClearWindowsForOpen("scripted dialog")) return;
        OpenConversation(speaker, start);
        live.Report("dialog-open", speaker);
        // ARC-SCRIPT-047: tells the smoke stages a start at another point than the dialog point (every start resumes the speaker's dialog slot on "return to script", ARC-SCRIPT-2961).
        Scripted = dialog.Point != ScrPoint.Dialog;
        live.Log($"ARC-SCRIPT-046 scripted conversation status={start.Status} detail={start.Detail} phase={start.Conversation?.Phase}");
        live.Refresh();
    }

    /// <summary>ARC-SCRIPT-046: as above for the conversation a tile or sector run asked for: the speaker is the NPC of the shown map the action's attachee names, with or without a dialog script (<see cref="AreaConversationHost.ScriptedTalker"/>); none here is a notice.</summary>
    public void BeginScriptedConversation(ScrDialogStart dialog) => BeginScripted(dialog, accepted: false);

    private void BeginScripted(ScrDialogStart dialog, bool accepted)
    {
        live.AdmitCompanionSpeakers();
        if (live.Host?.ScriptedTalker(dialog.Npc) is { } speaker) { BeginScripted(speaker, dialog, accepted); return; }
        var notice = $"script {dialog.Script} asked for a conversation with {dialog.Npc?.Code ?? "no NPC"}, which is no NPC here";
        live.Notice(notice);
        live.Log("ARC-SCRIPT-046 scripted conversation not opened: " + notice);
        live.Refresh();
    }

    // ---- the talk a script asked for ----

    /// <summary>As <see cref="AskTalk(ScrDialogStart)"/>, for a use script's run (a used object, a door, a container, a use component); nothing when it asked for none.</summary>
    public void AskTalk(AreaScriptedUse? ran)
    {
        if (ran?.Dialog is { } talk) AskTalk(talk);
    }

    /// <summary>
    /// A script outside a talk (a heartbeat, a deferred call, a used object, a door, a container, an object's break) asked for a talk. The original opens it in that call (0x447282 calls 0x567460), so its tests are asked here, before anything else of the tick: a
    /// companion its script has just sent away has its run ended by the leave and is free now, while the AI pass that follows may give it another run (ledger R6729-1). A talk that may start is kept as
    /// <see cref="HeartbeatDialog"/> until the next safe point, its NPC the partner already (<see cref="AcceptedPartner"/>); a refused one is lost or waits (<see cref="Waiting"/>). The first asked stands: in the original its
    /// dialog is open and refuses the next. The leave of combat mode stays with the opening.
    /// </summary>
    public void AskTalk(ScrDialogStart talk)
    {
        if (HeartbeatDialog is not null) return;
        if (talk.Npc is { } asking && Waiting.HoldsBack(asking.Code))
        {
            live.Log($"ARC-SCRIPT-6787 script talk held by a word that waits script={talk.Script} node={talk.Node} npc={asking.Code}");
            return;
        }
        // A companion or a created critter the host does not list yet; an NPC that is still none of its speakers is judged at the opening.
        live.AdmitCompanionSpeakers();
        if (live.Host?.ScriptedTalker(talk.Npc) is { } speaker)
        {
            // A companion from another map stands on the shown one.
            talk = talk with { Npc = new(live.ShownMap, talk.Npc!.Value.Code) };
            var answer = Judge(speaker);
            if (answer == StartAnswer.Free && live.HeroHeldInCombatMode) answer = StartAnswer.NotNow;
            if (answer != StartAnswer.Free) { TakeRefusal(speaker, talk, answer); return; }
            _accepted = true;
        }
        HeartbeatDialog = talk;
    }

    /// <summary>The AI gate ended the hero's conversation with <paramref name="npc"/>, who turned to a fight or fled (0x4A8570), before the accepted talk's window opened: the talk is refused after all.</summary>
    public void EndAccepted(string npc)
    {
        if (AcceptedPartner != npc || HeartbeatDialog is not { } talk || live.Host?.ScriptedTalker(talk.Npc) is not { } speaker) return;
        DropAsked();
        TakeRefusal(speaker, talk, StartAnswer.NotNow);
    }

    // A refused script's talk: the original forgets it (nothing asks again); Steamwoven keeps one whose reason passes.
    private void TakeRefusal(AreaSpeaker speaker, ScrDialogStart talk, StartAnswer answer)
    {
        if (answer == StartAnswer.NotNow && !live.CanSpeak.RefusedScriptTalkIsLost)
        {
            Waiting.Add(talk, live.CanSpeak.WorldMs);
            live.Log($"ARC-SCRIPT-6729 script talk waits script={talk.Script} node={talk.Node} npc={talk.Npc?.Code}");
            live.Report("dialog-waits", speaker);
        }
        else live.Report("dialog-none", speaker, AreaConversationStartStatus.DialogStartRefused.ToString());
        live.Refresh();
    }

    /// <summary>
    /// ARC-SCRIPT-047: opens the conversation a heartbeat script asked for (the NPC's talk with the PC, 1100) after the event pump that ran the tick, then a waiting one whose moment came. The run is applied already (the heartbeat
    /// removed itself), so a talk asked for while a conversation is open is dropped (the original's start callback returns silently in dialog mode, ARC-SCRIPT-2760, audit U5); behind a panel outside the stack, which the original
    /// does not have, it stays pending. An open window does not hold it (ARC-UI-1125: the dialog opener pops the top mode). One for another map than the shown one is dropped.
    /// </summary>
    public void OpenHeartbeatConversation()
    {
        EndTalkOfTheGone();
        if (HeartbeatDialog is { } talk) OpenAsked(talk);
        if (Waiting.Count > 0) OpenWaiting();
    }

    /// <summary>Whether an asked talk was taken to its opening (opened, refused or dropped) since the last call: a teleport its script asked for as well is applied a frame later, with the dialog open (ledger TT20).</summary>
    public bool TakeAskedOpened()
    {
        var opened = _askedOpened;
        _askedOpened = false;
        return opened;
    }

    private void OpenAsked(ScrDialogStart talk)
    {
        if (talk.Npc?.Map != live.ShownMap)
        {
            DropAsked();
            live.Log($"ARC-SCRIPT-047 heartbeat-talk dropped: the NPC {talk.Npc?.Code} is not on the shown map");
            return;
        }
        // ARC-SCRIPT-2760: a conversation that opened since the talk was asked refuses it as the original's start callback does (mode 3): dropped, never queued behind the open one.
        if (live.ConversationOpen)
        {
            DropAsked();
            live.Log($"ARC-SCRIPT-2760 heartbeat-talk dropped: a conversation is open script={talk.Script}");
            return;
        }
        // ARC-UI-1125: an open window does not hold it any more (the dialog opener replaces it); the panels outside the stack still do.
        // The world may go on behind them, so the NPC is held no longer and the tests are asked again at the opening.
        if (live.ProgrammaticOpenBlocked) { _accepted = false; return; }
        var accepted = _accepted;
        DropAsked();
        _askedOpened = true;
        BeginScripted(talk, accepted);
    }

    private void DropAsked() { HeartbeatDialog = null; _accepted = false; }

    /// <summary>Forgets every talk asked and not opened: another map or another game is shown.</summary>
    public void ForgetAsked() { DropAsked(); _askedOpened = false; Waiting.Clear(); }

    // The waiting talks, asked again every frame. One is dropped when its script would not ask any more (another map, the hero farther than a heartbeat reaches, a dead NPC) and when it is too old. A hero held in combat mode
    // is asked first: the can-speak test ends the walk of an NPC that is free to talk.
    private void OpenWaiting()
    {
        var held = live.ProgrammaticOpenBlocked || live.ConversationOpen || live.HeroHeldInCombatMode;
        Waiting.Pass(live.CanSpeak.WorldMs, held);
        foreach (var (talk, age, from) in Waiting.All)
        {
            if (talk.Npc is not { } npc) continue;
            var speaker = npc.Map == live.ShownMap ? live.Host?.ScriptedTalker(npc) : null;
            // A word handed over waits as long as its companion follows the hero and the hero stays with the one who handed it over: without it the scene cannot go on.
            if (speaker is null || from is not null && !live.CanSpeak.KeepsHandedWord(npc.Code) || from is null && age > AreaWaitingTalks.LimitMs || !live.CanSpeak.HeartbeatNear(from ?? npc.Code)) { DropWaiting(talk, speaker); continue; }
            // A talk opened in this loop holds the next.
            if (held || live.ConversationOpen) continue;
            var answer = Judge(speaker, quiet: true);
            if (answer == StartAnswer.NotNow) continue;
            if (answer == StartAnswer.Never) { DropWaiting(talk, speaker); continue; }
            Waiting.Forget(npc.Code);
            live.Log($"ARC-SCRIPT-6729 waiting script talk opens script={talk.Script} after={age} npc={npc.Code}");
            BeginScripted(speaker, talk, accepted: true);
        }
    }

    private void DropWaiting(ScrDialogStart talk, AreaSpeaker? speaker)
    {
        Waiting.Forget(talk.Npc!.Value.Code);
        live.Log($"ARC-SCRIPT-6729 waiting script talk dropped script={talk.Script} npc={talk.Npc?.Code}");
        if (speaker is not null) live.Report("dialog-none", speaker, AreaConversationStartStatus.DialogStartRefused.ToString());
    }

    // ---- showing and ending ----

    /// <summary>
    /// ARC-UI-2028: a dialog that starts on the NPC's last line (a refusal to talk, a script's start at a final node) opens no window (ledger DF2): the line is said and the dialog is over at once, its consequences applied as any end
    /// applies them. True when it did; the caller opens nothing then.
    /// </summary>
    public bool EndsAtStart(AreaSpeaker speaker, AreaConversationStart start, bool scripted)
    {
        if (start.Conversation is not { } conversation || !AreaConversationText.EndsWithNpcLine(conversation)) return false;
        FinalLineStarts++;
        Scripted = scripted;
        Party = start.Party;
        Speaker = speaker;
        VoiceStart = start;
        if (AreaTalkView.Moves(start)) live.ShowPair(speaker);
        live.SpeakFinalLine(conversation, bubble: true);
        live.Log($"ARC-UI-2028 dialog ended at its start end={conversation.End?.Kind} turns={conversation.Turn} effects={conversation.Effects.Count}");
        Finish(conversation, resume: true);
        return true;
    }

    private void OpenConversation(AreaSpeaker speaker, AreaConversationStart start)
    {
        if (!live.CanOpenWindow()) return;
        // The NPC talks now, whoever asked: its waiting talk would only repeat this one.
        if (Waiting.Count > 0) Waiting.Forget(AreaConversationState.EntityId(speaker.Row));
        Scripted = false;
        Party = start.Party;
        Speaker = speaker;
        VoiceStart = start;
        if (AreaTalkView.Moves(start)) live.ShowPair(speaker);
        live.OpenWindow(speaker, start);
    }

    // The speaker of the open conversation was destroyed, whoever did it. One that died, was switched off or is only silent is still there: its talk goes on to the next reply.
    private bool SpeakerGone => Speaker is { } speaker && live.CanSpeak.Destroyed(speaker);

    /// <summary>
    /// The talk of an NPC that is destroyed ends with it (0x43CCA0 calls 0x5678D0 for its partner and, through the hook 0x4601D0, 0x568830): the window goes and the reaction closes as at any end, but only a picked reply
    /// resumes a script, so none runs. Asked at every safe point where an asked talk may open, so that no destroyer has to know of the talk.
    /// </summary>
    [OriginalFunction(0x568830, OriginalFunctionScope.Partial)]
    private void EndTalkOfTheGone()
    {
        if (!live.ConversationOpen || !SpeakerGone) return;
        live.Log($"the talk ended with its NPC, who was destroyed script={Speaker!.ScriptId}");
        live.Report("dialog-gone", Speaker);
        EndConversation(null, resume: false);
    }

    /// <summary>The close of an open conversation: the window goes, the NPC's last line speaks its voice in the close itself (ARC-UI-2028, the panel floated the line), the finish follows.</summary>
    public void EndConversation(DialogConversation? conversation, bool resume)
    {
        // A reply picked in the frame before the talk of a destroyed NPC is ended reached nobody: it is that end, not the reply's.
        if (conversation?.Unheard == true && SpeakerGone) resume = false;
        live.CloseWindow(Speaker);
        if (conversation is not null && AreaConversationText.EndsWithNpcLine(conversation)) live.SpeakFinalLine(conversation, bubble: false);
        Finish(conversation, resume);
    }

    /// <summary>The end of a conversation after its window is gone (or never opened): the reaction closes, the speaker's consequences are applied, a follow-up window or script opens.</summary>
    public void Finish(DialogConversation? conversation, bool resume)
    {
        // ARC-WORLD-043: every exit closes the NPC's reaction conversation (the original's dialog end), before a resumed script may start the next one; the NPC now remembers the PC.
        if (live.Host is { } talk && !talk.EndReaction() && talk.ReactionFailure != GameSessionFailure.None)
            live.Notice($"the session refused to end the NPC's reaction conversation ({talk.ReactionFailure})");
        // ARC-UI-045 (ARC-UI-043 voice): the voice plays on after a close, but the conversation must not outlive it: its ports reach the area host and its snapshot, which a reload or map change would otherwise keep alive.
        VoiceStart = null; live.ReleaseVoice();
        // ARC-WORLD-016: a refused follow names its reason (the generated refusal line text is not loaded).
        if (Party?.LastRefusal is { } refused) live.Notice($"follow refused: {refused}");
        Party = null;
        // ARC-WORLD-037: a speaker that joined (or left) becomes (or stops being) a moving companion.
        live.CompanionsChanged();
        // ARC-SCRIPT-009: a "return to script" end resumes the speaker's dialog script through the dispatcher; a new dialog action opens the next conversation, anything else is a notice.
        var speaker = Speaker; Speaker = null;
        // ARC-UI-2027 (0x5678D0 → 0x4D6160 −1): the NPC's line bubble stops being persistent.
        live.ExpireBubble(speaker);
        var talkHost = live.Host;
        Scripted = false;
        if (conversation is not null && talkHost is not null) live.WindowEnd(conversation, talkHost);
        // ARC-SCRIPT-2961 (ledger TG10, 0x567E30 → 0x568480): the resume is the speaker's dialog point (9) whichever script or point started the talk; a use, tile or call-script start resumes it too.
        if (resume && conversation?.End is { Kind: DialogEndKind.ReturnToScript, ScriptLine: { } line } && speaker is not null && talkHost is not null)
        {
            AreaConversationStart resumed;
            // ARC-SCRIPT-2760: the resumed script may name a carried companion as the next speaker; admission is on demand (as BeginScriptedConversation's).
            live.AdmitCompanionSpeakers();
            var refusal = StartAnswer.Free;
            bool Refused(AreaSpeaker asked)
            {
                refusal = Judge(asked);
                if (refusal == StartAnswer.Free && !live.LeaveCombatModeForDialog()) refusal = StartAnswer.NotNow;
                return refusal != StartAnswer.Free;
            }
            try { resumed = talkHost.Resume(speaker, line, startRefused: Refused); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or DatException)
            {
                resumed = new(AreaConversationStartStatus.EntryError, null, speaker, exception.GetType().Name);
            }
            live.Log($"ARC-SCRIPT-009 script resumed line={line.Value} status={resumed.Status} detail={resumed.Detail}");
            live.Report("resumed", speaker, $"line {line.Value} {resumed.Status}");
            // ARC-UI-2028: a resumed script that lands on the NPC's last line ends at its start as well (no window).
            // ARC-SCRIPT-2760: the resumed script may have called another NPC's dialog point (the dialog action's attachee), and the conversation opens with that NPC; its own "return to script" end resumes its slot.
            if (resumed.Status == AreaConversationStartStatus.Started)
            {
                var next = resumed.Speaker ?? speaker;
                if (!EndsAtStart(next, resumed, scripted: false)) { OpenConversation(next, resumed); live.Report("dialog-open", next); }
                live.Refresh();
                return;
            }
            if (resumed.Status == AreaConversationStartStatus.DialogStartRefused && resumed.Speaker is { } handed && handed.Row.Key != speaker.Row.Key && refusal == StartAnswer.NotNow
                && talkHost.LastRun?.Effects.Dialog is { Npc: { } to } word && live.CanSpeak.KeepsHandedWord(to.Code))
            {
                Waiting.Add(word with { Npc = new(live.ShownMap, to.Code) }, live.CanSpeak.WorldMs, AreaConversationState.EntityId(speaker.Row));
                live.Log($"ARC-SCRIPT-6787 handed word waits script={word.Script} node={word.Node} npc={to.Code}");
                live.Report("dialog-waits", handed);
            }
            live.Notice($"script continued: {resumed.Status}: {resumed.Detail}");
        }
        live.Quarantine(); live.Refresh();
    }
}
