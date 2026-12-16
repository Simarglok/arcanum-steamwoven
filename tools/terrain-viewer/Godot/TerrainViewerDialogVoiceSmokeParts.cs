using Arcanum.Data.Audio;
using Arcanum.Presentation.Audio;
using Arcanum.Scripting.Dialog;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerDialogVoice.cs; the game names none of them.
public partial class ViewerToolsApp
{
    /// <summary>ARC-UI-043 native smoke on the original installation (any map): the first installed line voice of the module
    /// plays on the voice channel at the voice volume; a line whose file is missing then stops it and plays nothing.</summary>
    private async Task RunAreaVoiceSmokeAsync()
    {
        static void Require(bool value, string why) { if (value) return; GD.Print("ARC-UI-043 voice smoke: FAIL " + why); throw new InvalidOperationException("ARC-UI-043 voice smoke: " + why); }
        Require(_audio is not null && AreaSoundCatalog() is not null && _soundContent?.Stack is not null, "no backend or catalogue");
        var key = _soundContent!.Value.Stack!.Keys("sound/speech/").FirstOrDefault(k =>
            System.Text.RegularExpressions.Regex.IsMatch(k, @"^sound/speech/[0-9]{5}/v[0-9]+_m\.mp3$"));
        Require(key is not null, "no line voice installed");
        var parts = key!.Split('/');
        var identity = (int.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture) << 16)
            | int.Parse(parts[3][1..parts[3].IndexOf('_')], System.Globalization.CultureInfo.InvariantCulture);
        var played = _voicesPlayed;
        ExecuteVoice(new(DialogVoiceCommandKind.Play, identity));
        Require(_voicesPlayed == played + 1 && _voiceHandle is { } handle, $"the voice started ({_voiceNotice})");
        Require(Math.Abs(_audio!.Volume(_voiceHandle!.Value)!.Value - AudioVolumeRules.ChannelVolume(_audioVolumes, AudioChannel.Voice)) < 0.5, "at the voice channel volume");
        for (var frame = 0; frame < 3; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (_audio.Audible) Require(_audio.IsPlaying(_voiceHandle.Value), "still playing a few frames later");
        var first = _voiceHandle.Value;
        ExecuteVoice(new(DialogVoiceCommandKind.Play, (0x7FFF << 16) | 0xFFFF));
        Require(_audio.Volume(first) is null && _voiceHandle is null && _voiceNotice!.Contains("Missing", StringComparison.Ordinal), "a missing voice stops the old one and plays nothing: " + _voiceNotice);
        // ARC-SCRIPT-3124: a script float line (tile script queue) starts its line's voice with the bubble; a line without a voice (-1) leaves it playing.
        var beforeFloat = _voicesPlayed;
        _tileScriptFloats.Enqueue((HeroFloater, "ARC-SCRIPT-3124 voice smoke", null, identity));
        TickScriptFloats();
        Require(_voicesPlayed == beforeFloat + 1 && _voiceHandle is not null, $"a script float line started its voice ({_voiceNotice})");
        var floatHandle = _voiceHandle;
        _tileScriptFloats.Enqueue((HeroFloater, "ARC-SCRIPT-3124 voice smoke, no voice", null, -1));
        TickScriptFloats();
        Require(_voicesPlayed == beforeFloat + 1 && _voiceHandle == floatHandle, "a float line without a voice leaves the playing voice alone");
        GD.Print($"ARC-UI-043 native-smoke voice PASS identity={identity} channel={AudioVolumeRules.ChannelVolume(_audioVolumes, AudioChannel.Voice)} missing=silent");
    }
}
