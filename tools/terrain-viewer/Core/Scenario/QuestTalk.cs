using Arcanum.Scripting.Dialog;
using Arcanum.World;

namespace Arcanum.TerrainViewer.Core.Scenario;

/// <summary>
/// ARC-SCRIPT-4149: the dialog flow of the viewer without its window: a talk request runs the speaker's dialog point through <see cref="AreaConversationHost.Begin"/>, what the start shows is decided as
/// the viewer's PresentTalkStart does (a script that skipped default or a generic greeting opens no window), a reply is chosen through <see cref="DialogConversation.Select"/> as the panel's Choose does,
/// and a finished conversation resumes the speaker's script as FinishConversation does. The viewer's own flow (TerrainViewerConversation.cs) is the reference; this is its headless twin.
/// </summary>
public sealed class QuestTalk(QuestWorld world)
{
    private AreaSpeaker? _speaker;

    /// <summary>The conversation whose window would be open, or null.</summary>
    public DialogConversation? Open { get; private set; }

    /// <summary>A talk request at the speaker (the hero's talk goal reached its dialog node).</summary>
    public void Request(AreaSpeaker speaker)
    {
        if (Open is not null) return; // the viewer holds one conversation: the second start only asks its refusals, which the kit does not model (it ignores the request)
        var start = world.Talk.Begin(speaker, startRefused: CannotSpeak, greetingRefused: CannotSpeak);
        world.DrainFloats();
        Present(speaker, start);
    }

    /// <summary>A scripted start (a heartbeat's dialog action, the viewer's BeginScriptedConversation): the DLG opens at the action's node with no dialog script run.</summary>
    public void RequestScripted(AreaSpeaker speaker, Arcanum.Scripting.Scr.ScrDialogStart dialog)
    {
        if (Open is not null) return;
        if (CannotSpeak(speaker)) { world.Note(new("dialog-none", speaker.ScriptId.ToString(), AreaConversationStartStatus.DialogStartRefused.ToString())); return; }
        var start = world.Talk.BeginScripted(speaker, dialog);
        world.DrainFloats();
        Present(speaker, start);
    }

    /// <summary>ARC-SCRIPT-4308: the viewer's DialogCannotSpeak, through the one shared test (<see cref="AreaCanSpeak"/>): a refusal opens nothing and says nothing, as the viewer's silent dialog-start refusal. The kit asks only this part of the viewer's DialogStartRefused: the hero's death, a second open dialog and the combat-mode leave are not modelled here (docs/workflow/quest-scenarios.md).</summary>
    private bool CannotSpeak(AreaSpeaker speaker) => world.CanSpeak.DialogStart(speaker) != Arcanum.Simulation.Reaction.CanSpeakRules.Free;

    private void Present(AreaSpeaker speaker, AreaConversationStart start)
    {
        var id = speaker.ScriptId.ToString();
        // The viewer's PresentTalkStart: what the start shows is AreaTalkPresentation's decision.
        var shows = AreaTalkPresentation.Of(start);
        if (start.Status == AreaConversationStartStatus.DialogStartRefused) { world.Note(new("dialog-none", id, start.Status.ToString())); return; }
        if (shows == AreaTalkShows.Nothing) { world.Note(new("dialog-none", id, start.Status.ToString())); Finish(speaker, null, resume: false); return; }
        if (shows == AreaTalkShows.Greeting) { world.Note(new("dialog-none", id, start.Status.ToString())); return; }
        if (start.Conversation is { } ended && AreaConversationText.EndsWithNpcLine(ended)) { world.Note(new("dialog-none", id, "EndsAtStart")); Finish(speaker, ended, resume: true); return; }
        // A window opens, with a conversation or (a start that has none) as the viewer's empty diagnostic view.
        _speaker = speaker; Open = start.Conversation;
        world.Note(new("dialog-open", id));
    }

    /// <summary>The reply with this response id, as the panel's Choose picks it; false when the conversation does not offer it.</summary>
    public bool Choose(int responseId)
    {
        if (Open is not { Phase: DialogConversationPhase.AwaitingSelection } conversation || _speaker is not { } speaker) return false;
        var option = conversation.Options.FirstOrDefault(o => o.Block is null && o.ResponseId.Value == responseId);
        if (option is null) return false;
        var result = conversation.Select(option.Token);
        if (result.Status is not (DialogConversationSelectStatus.Continued or DialogConversationSelectStatus.Ended)) return false;
        world.Note(new("reply", speaker.ScriptId.ToString(), responseId.ToString()));
        if (conversation.Phase == DialogConversationPhase.Ended || AreaConversationText.EndsWithNpcLine(conversation)) { Open = null; _speaker = null; world.Note(new("dialog-end", speaker.ScriptId.ToString())); Finish(speaker, conversation, resume: true); }
        return true;
    }

    private void Finish(AreaSpeaker speaker, DialogConversation? conversation, bool resume)
    {
        world.Talk.EndReaction();
        // The viewer's FinishConversation: a speaker that joined or left becomes or stops being a companion (BindAreaCompanions) before the script is resumed.
        world.CompanionsChanged();
        if (resume && conversation?.End is { Kind: DialogEndKind.ReturnToScript, ScriptLine: { } line })
        {
            var resumed = world.Talk.Resume(speaker, line, startRefused: CannotSpeak);
            world.Note(new("resumed", speaker.ScriptId.ToString(), $"line {line.Value} {resumed.Status}"));
            if (resumed.Status == AreaConversationStartStatus.Started) Present(resumed.Speaker ?? speaker, resumed);
        }
    }
}
