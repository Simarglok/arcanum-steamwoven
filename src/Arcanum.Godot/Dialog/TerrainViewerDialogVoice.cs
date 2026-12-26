using Arcanum.Data.Audio;
using Arcanum.Presentation.Audio;
using Arcanum.Scripting.Dialog;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-UI-043: the dialogue voice in the AREA viewer (docs/audio/dialogue-voice.md). Each NPC line shown plays its voice once
// on the voice channel at the voice channel's volume, the file chosen by the PC's gender with the female → male fallback;
// a line without a voice leaves the previous one playing, picking a reply stops it, closing the dialog does not. A missing
// voice changes nothing in the dialog.
public partial class TerrainViewerApp
{
    private readonly DialogVoicePlayer _dialogVoice = new();
    private protected ViewerAudioHandle? _voiceHandle;
    private protected string? _voiceNotice;
    private protected int _voicesPlayed;

    private protected void TickDialogVoice()
    {
        if (_audio is null) return;
        if (!ConversationOpen || _conversationPanel?.Conversation is not { } conversation || _voiceStart is not { } start
            || !ReferenceEquals(start.Conversation, conversation))
        {
            _dialogVoice.Release();
            return;
        }
        var identity = start.VoiceIdentity(conversation.NpcLine);
        foreach (var command in _dialogVoice.Update(conversation, conversation.Turn, identity)) ExecuteVoice(command);
    }

    /// <summary>The dialog ends on a line of the NPC: its voice starts here, no frame of the dialog follows that would start it.</summary>
    private void VoiceFinalLine(DialogConversation conversation)
    {
        if (_audio is not null && _voiceStart is { } start && ReferenceEquals(start.Conversation, conversation))
            foreach (var command in _dialogVoice.Update(conversation, conversation.Turn, start.VoiceIdentity(conversation.NpcLine))) ExecuteVoice(command);
    }

    /// <summary>The dialog is over: the player of its voices forgets it; a voice still playing plays on.</summary>
    private void ReleaseDialogVoice() => _dialogVoice.Release();

    private protected void ExecuteVoice(DialogVoiceCommand command, SpeechGender? listenerGender = null)
    {
        if (_voiceHandle is { } playing) { _audio!.Stop(playing); _voiceHandle = null; }
        if (command.Kind != DialogVoiceCommandKind.Play) return;
        if (AreaSoundCatalog() is not { } catalog) { _voiceNotice = "no catalogue"; return; }
        // ARC-AI-1640 (0x5688D0): the listener's gender picks the file; the conversation's own lines are addressed to the hero.
        var gender = listenerGender ?? (_conversationHost?.Profile.Pc.Gender == DialogPcGender.Female ? SpeechGender.Female : SpeechGender.Male);
        var speech = catalog.ResolveSpeech(command.Identity, gender);
        if (speech.File is not { } file) { _voiceNotice = $"voice {speech.Folder}/{speech.Line}: {speech.Status}"; return; }
        var payload = catalog.OpenPayload(file);
        var result = _audio!.Play(payload, AudioChannel.Voice, AudioVolumeRules.ChannelVolume(_audioVolumes, AudioChannel.Voice));
        _voiceHandle = result.Handle;
        if (result.Started) _voicesPlayed++;
        _voiceNotice = $"voice {speech.Folder}/{speech.Line}: {result.Status}";
        GD.Print($"ARC-UI-043 voice identity={command.Identity} status={speech.Status} play={result.Status}");
    }

    private string VoiceStatus() => _voiceNotice is null ? "" : $" | voice: {_voiceNotice} ({_voicesPlayed} played)";
}
