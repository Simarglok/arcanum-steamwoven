using Arcanum.Presentation.Audio;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Sound;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// The effect sounds of the scripts the client runs (docs/scripting/scr-dispatcher-runtime.md, sound actions): "play sound" plays its effect once without a position (volume 127, centre), "play sound on" plays it once on the object's tile
// (the hero or a dialog NPC). Scheme requests went to the session when the run's effects were applied (ARC-SCRIPT-040).
internal sealed partial class ViewerSound
{
    internal int _scriptSoundsPlayed;

    internal void TickScriptSounds()
    {
        // ARC-SCRIPT-3561: the use host's runs (use, placed, dying, combat) leave their effect sounds as the dialog host's do; the original gates no sound by point.
        if (_client.UseScriptHost is { } use)
            foreach (var sound in use.Host.TakeSounds()) PlayScriptSound(sound, target => target == use.Host.Pc ? _client.ActorCell() : use.Host.CellOf(target) is { } cell ? (cell.X, cell.Y) : null);
        if (_client.ConversationHost?.Scripts is not { } scripts) return;
        foreach (var sound in scripts.TakeSounds()) PlayScriptSound(sound, target => PositionInDialog(scripts, target));
    }

    // A speaker stands where it is now (a companion's live cell), else at its loaded cell.
    internal (long X, long Y)? PositionInDialog(Arcanum.World.AreaScriptHost scripts, ScrObjectRef target) =>
        target == scripts.Pc ? _client.ActorCell()
        : scripts.SpeakerOf(target) is { } speaker ? _client.SpeakerCell?.Invoke(speaker) ?? (speaker.WorldX, speaker.WorldY) : ((long X, long Y)?)null;

    internal void PlayScriptSound(ScrSound sound, Func<ScrObjectRef, (long X, long Y)?> where)
    {
        if (_audio is null) return;
        if (sound.Kind == ScrSoundKind.Effect)
        {
            var (_, _, result) = PlaySfx(sound.Id);
            if (result?.Started == true) _scriptSoundsPlayed++;
            _cueNotice = $"script {sound.Id}: {result?.Status.ToString() ?? "not played"}";
            return;
        }
        if (sound.Kind != ScrSoundKind.OnObject || sound.Object is not { } target) return;
        if (where(target) is not { } at) { _cueNotice = $"script {sound.Id}: no position"; return; }
        if (PlayCueAt(new SoundCue(sound.Id), at.X, at.Y, PositionalSize.Large, "script").Result?.Started == true) _scriptSoundsPlayed++;
    }
}
