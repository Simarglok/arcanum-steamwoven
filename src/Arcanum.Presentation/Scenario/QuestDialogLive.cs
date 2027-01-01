using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.World;

namespace Arcanum.Presentation.Scenario;

/// <summary>
/// ARC-SCRIPT-4327: the scenario kit's live side of the one dialog flow (<see cref="AreaDialogFlow"/>, Arcanum.World, which the viewer uses too): the conversation whose window would be open is held here, with no window, voice,
/// bubble or barter; a reply is chosen through <see cref="DialogConversation.Select"/> as the panel's Choose does. The starts, their refusals (the hero's death, a second open dialog, the combat-mode leave, can-speak), what a start
/// shows, the finish and the script resume are the flow's. This replaces the kit's former twin <c>QuestTalk</c>.
/// </summary>
public sealed class QuestDialogLive : IDialogFlowLive
{
    private readonly QuestWorld _world;

    internal QuestDialogLive(QuestWorld world)
    {
        _world = world;
        Flow = new AreaDialogFlow(this);
    }

    /// <summary>The shared dialog flow.</summary>
    public AreaDialogFlow Flow { get; }

    /// <summary>The conversation whose window would be open, or null.</summary>
    public DialogConversation? Open { get; private set; }

    /// <summary>A talk request at the speaker (the hero's talk goal reached its dialog node, the viewer's ProcessTalkAfterRoute): the viewer's <c>BeginConversation</c> of a talk goal.</summary>
    public void Request(AreaSpeaker speaker)
    {
        Flow.BeginConversation(speaker, replaceWindows: true);
    }

    /// <summary>A scripted start (a heartbeat's dialog action, the viewer's BeginScriptedConversation): the DLG opens at the action's node with no dialog script run.</summary>
    public void RequestScripted(AreaSpeaker speaker, ScrDialogStart dialog)
    {
        Flow.BeginScriptedConversation(speaker, dialog);
    }

    /// <summary>The reply with this response id, as the panel's Choose picks it; false when the conversation does not offer it.</summary>
    public bool Choose(int responseId)
    {
        if (Open is not { Phase: DialogConversationPhase.AwaitingSelection } conversation || Flow.Speaker is not { } speaker) return false;
        var option = conversation.Options.FirstOrDefault(o => o.Block is null && o.ResponseId.Value == responseId);
        if (option is null) return false;
        var result = conversation.Select(option.Token);
        if (result.Status is not (DialogConversationSelectStatus.Continued or DialogConversationSelectStatus.Ended)) return false;
        _world.Note(new("reply", speaker.ScriptId.ToString(), responseId.ToString()));
        if (conversation.Phase == DialogConversationPhase.Ended || AreaConversationText.EndsWithNpcLine(conversation)) Flow.EndConversation(conversation, resume: true);
        return true;
    }

    public AreaConversationHost? Host => _world.Talk;
    public AreaConversationHost? HostOf(AreaSpeaker speaker) => _world.Talk;
    public AreaCanSpeak CanSpeak => _world.CanSpeak;
    public int ShownMap => _world.Area.Snapshot.RuntimeMap;
    public bool ConversationOpen => Open is not null;
    public bool HeroDownForDialog => _world.Session.QueryHeroLife()?.Status is { } life && InterfaceModes.OpenerRefuses(InterfaceMode.Dialog, life.IsDead, life.IsUnconscious);
    public bool ProgrammaticOpenBlocked => false;
    public bool HeroHeldInCombatMode => HeroInCombatMode && !_world.Session.QueryCanExitCombatMode(CombatExit());
    public bool SpeakerSilentDead(AreaSpeaker speaker) => _world.CanSpeak.SilentDead(speaker);

    public bool CanStart(bool replaceWindows) => true;
    public bool CanOpenWindow() => true;
    // The viewer's LeaveCombatModeForDialog: the shared leave over the same facts (the kit has no turn-based rounds and no attack playing).
    public bool LeaveCombatModeForDialog()
    {
        if (!HeroInCombatMode) return true;
        var (proceeds, result) = AreaDialogCombatLeave.Apply(_world.Session, SessionCombatModeContext.RealTime, CombatExit());
        _world.Note(new("combat-leave", "hero", result.Refusal.ToString()));
        return proceeds;
    }

    private bool HeroInCombatMode => _world.Session.QueryHero() is not null && _world.Session.QueryCombatMode(SessionCombatant.Hero);

    private SessionCombatExit CombatExit() => new() { Threats = _world.ThreatsNow() };
    public bool ScriptedStartHeld(ScrDialogStart dialog, AreaSpeaker speaker) => false;
    public void ScriptedStarting() { }
    public void StartRan() => _world.DrainFloats();
    public void ShowPair(AreaSpeaker speaker) { }
    public void OpenWindow(AreaSpeaker speaker, AreaConversationStart start) => Open = start.Conversation;

    public void CloseWindow(AreaSpeaker? speaker)
    {
        Open = null;
        if (speaker is not null) _world.Note(new("dialog-end", speaker.ScriptId.ToString()));
    }

    public bool ClearWindowsForOpen(string who) => true;
    // ARC-SCRIPT-4626: the viewer lists created speakers before a talk; the kit syncs its created critters here.
    public void AdmitCompanionSpeakers() => _world.SyncCreatedCritters();
    public void Quarantine() { }
    public void SpeakFinalLine(DialogConversation conversation, bool bubble) { }
    public void ShowGreeting(AreaSpeaker speaker, AreaConversationStart start) { }
    public void DeadTalkEnded(AreaSpeaker speaker, AreaConversationStart start) { }
    public void ReleaseVoice() { }

    // The viewer's FinishConversation: a speaker that joined or left becomes or stops being a companion (BindAreaCompanions) before the script is resumed.
    public void CompanionsChanged() => _world.CompanionsChanged();

    public void ExpireBubble(AreaSpeaker? speaker) { }
    public void WindowEnd(DialogConversation conversation, AreaConversationHost host) { }
    public void Log(string line) { }
    /// <summary>The last notice the flow showed (null when a start cleared it).</summary>
    public string? LastNotice { get; private set; }

    public void Notice(string? notice) => LastNotice = notice;
    public void Refresh() { }
    public void Report(string kind, AreaSpeaker speaker, string? detail = null) => _world.Note(new(kind, speaker.ScriptId.ToString(), detail ?? ""));
}
