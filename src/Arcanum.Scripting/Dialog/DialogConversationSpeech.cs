namespace Arcanum.Scripting.Dialog;

/// <summary>Whether the NPC can speak to the PC now, asked at every picked reply.</summary>
public readonly record struct DialogSpeechQuery(DialogParticipantId Npc, DialogParticipantId PlayerCharacter);

/// <summary>
/// The can-speak test (0x4AD800, mode 0) as the reply step 0x413130 asks it, before anything of the reply. The owner reads the NPC's state and, as the original's test does, ends the NPC's low runs when it can speak.
/// A thrown exception fails the conversation (<see cref="DialogConversationFailureKind.QueryException"/>). Without the port every NPC can speak.
/// </summary>
public interface IDialogSpeechPort
{
    bool CanSpeak(DialogSpeechQuery query);
}

public sealed partial class DialogConversation
{
    /// <summary>The talk ended because the NPC could no longer speak when a reply was picked: nothing of the reply ran.</summary>
    public bool Unheard { get; private set; }

    /// <summary>
    /// The first test of the reply step (0x413130, ledger R6888-3): a reply picked from an NPC that can no longer speak (dead, unconscious, asleep, stunned, fighting, busy) runs no action and brings no line; the talk ends as
    /// a reply with the response 0 ends it (state 1: 0x567E30 closes the dialog and 0x568480 runs the dialog script from the line after its dialog action). A reply of a generated screen is asked too. False when the talk ended or failed.
    /// </summary>
    private bool NpcStillSpeaks()
    {
        if (_ports.Speech is not { } port) return true;
        bool speaks;
        try
        {
            speaks = port.CanSpeak(new DialogSpeechQuery(_request.Participants.Npc, _request.Participants.PlayerCharacter));
        }
        catch (Exception)
        {
            Fail(new DialogConversationFailure(DialogConversationFailureKind.QueryException, CurrentNode));
            return false;
        }
        Unheard = !speaks;
        if (!speaks) Finish(new DialogConversationEnd(DialogEndKind.ReturnToScript, new DialogScriptLine(_request.CallerLine.Value + 1)));
        return speaks;
    }
}
