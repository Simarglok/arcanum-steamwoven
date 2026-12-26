using Arcanum.Presentation.Audio;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Sound;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-SCRIPT-040: the effect sounds of the dialog scripts the viewer runs (docs/scripting/scr-dispatcher-runtime.md, sound
// actions). Play sound
// plays its effect once without a position (volume 127, centre), play sound on plays it once on the object's tile (the PC or
// a dialog NPC); scheme requests already went to the session when the run's effects were applied.
public partial class TerrainViewerApp
{
    private protected int _scriptSoundsPlayed;

    private void TickScriptSounds()
    {
        // ARC-SCRIPT-3561: the use host's runs (use, placed, dying, combat) leave their effect sounds as the dialog host's do; the original gates no sound by point.
        if (_useScriptHost is { } use)
            foreach (var sound in use.Host.TakeSounds()) PlayScriptSound(sound, target => target == use.Host.Pc ? ActorCell() : use.Host.CellOf(target) is { } cell ? (cell.X, cell.Y) : null);
        if (_conversationHost?.Scripts is not { } scripts) return;
        foreach (var sound in scripts.TakeSounds()) PlayScriptSound(sound, target => PositionInDialog(scripts, target));
    }

    // A speaker stands where it is now (a companion's live cell), else at its loaded cell.
    private protected (long X, long Y)? PositionInDialog(Arcanum.World.AreaScriptHost scripts, ScrObjectRef target) =>
        target == scripts.Pc ? ActorCell()
        : scripts.SpeakerOf(target) is { } speaker ? SpeakerCell?.Invoke(speaker) ?? (speaker.WorldX, speaker.WorldY) : ((long X, long Y)?)null;

    private protected void PlayScriptSound(ScrSound sound, Func<ScrObjectRef, (long X, long Y)?> where)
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
