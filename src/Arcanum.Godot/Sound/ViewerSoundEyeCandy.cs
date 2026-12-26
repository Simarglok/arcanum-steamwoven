using Arcanum.Data.Audio;
using Arcanum.Presentation.Audio;
using Arcanum.Session;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Sound;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-MAGIC-5457 (ledger ES rows): the sounds of the eye candies (every list: a spell's, a script's, a weapon's, a trap's, the blood) and of the spells' missiles. The overlay host decides them: a cast's sound at its play's start and a run's at its
// begin play once at the owner's cell and are never cut by the run's end; an anim_forever run's sound loops while the run is shown, moves to its owner at each cycle and stops with the run. The voices belong to the scene (a map change and a load stop them, StopPositionalSound);
// a looping run shown afterwards (a restored one, a traveller's on the new map) starts its sound again, and a window move keeps the held ones (ARC-MAGIC-5467, KeepAreaSoundAcrossWindowMove). A missile's sound plays once where it leaves. Volume, pan and size (large) are the positional cues'.
internal sealed partial class ViewerSound
{
    // The looping voices by run and entry; a null voice is a sound that could not play (an id without a file: not asked again while the run lasts).
    internal readonly Dictionary<(GoalHandle Run, int Entry), ViewerAudioHandle?> _eyeCandyVoices = [];
    // Smoke seams: the sounds asked for (missiles: entry -1), newest last.
    internal readonly List<(string Owner, int Entry, int Sound, bool Loop)> _eyeCandySoundsForSelfTest = [];

    internal bool EyeCandySoundKnown(int id) => AreaSoundCatalog() is { } catalog && catalog.ResolveSfx(id).Status != SfxStatus.UnknownId;

    /// <summary>Per frame, after the goal steps and the scripts' plays: the one-shots asked for, the ended loops' stop, the new loops' start and the cycling loops' move.</summary>
    internal void ProcessEyeCandySounds()
    {
        var host = _eyeCandy.ShownEyeCandyHost;
        if (host is null || _scene.Session is not { } session || _scene.Mode != TerrainViewerMode.Area) { StopEyeCandyVoices(_ => true); return; }
        foreach (var sound in host.TakeSounds())
            if (_eyeCandy.EyeCandyCell(session, sound.Owner) is { } cell) AskEyeCandySound(sound.Owner, sound.Entry, sound.Sound, cell, loop: false);
        var cycles = host.TakeSoundCycles();
        var loops = host.LoopSounds().ToArray();
        if (_eyeCandyVoices.Count > 0) StopEyeCandyVoices(key => !loops.Any(l => l.Run == key.Run && l.Entry == key.Entry));
        // A cover (the hero's death, a movie) has the scene's sound locked: the loops start again after it.
        if (loops.Length == 0 || _audio is null || AreaSoundCatalog() is not { } catalog || _client.HeroDeathCovering || _client.MovieCovering) return;
        foreach (var loop in loops)
        {
            if (!_eyeCandyVoices.TryGetValue((loop.Run, loop.Entry), out var voice))
            {
                if (_eyeCandy.EyeCandyCell(session, loop.Owner) is { } cell) _eyeCandyVoices[(loop.Run, loop.Entry)] = AskEyeCandySound(loop.Owner, loop.Entry, loop.Sound, cell, loop: true);
            }
            else if (voice is { } held && cycles.Contains(loop.Run) && _eyeCandy.EyeCandyCell(session, loop.Owner) is { } now) MoveEyeCandyVoice(held, now, catalog);
        }
    }

    private ViewerAudioHandle? AskEyeCandySound(string owner, int entry, int sound, CellCoord cell, bool loop)
    {
        var kind = EyeCandyEntryRef.ListOf(entry) switch { EyeCandyList.Spell => "spell eye candy", EyeCandyList.Weapon => "weapon eye candy", EyeCandyList.Anim => "hit eye candy", _ => "script eye candy" };
        var played = PlayCueAt(new SoundCue(sound), cell.X, cell.Y, PositionalSize.Large, kind, loop);
        RecordEyeCandySound(owner, entry, sound, loop);
        GD.Print($"ARC-MAGIC-5457 eye-candy-sound object={owner} entry={entry} sound={sound}{(loop ? " loop" : "")} started={played.Result?.Started ?? false}");
        return played.Result is { Started: true, Handle: { } voice } ? voice : null;
    }

    private void RecordEyeCandySound(string owner, int entry, int sound, bool loop)
    {
        if (_eyeCandySoundsForSelfTest.Count >= 256) _eyeCandySoundsForSelfTest.RemoveAt(0);
        _eyeCandySoundsForSelfTest.Add((owner, entry, sound, loop));
    }

    private void MoveEyeCandyVoice(ViewerAudioHandle voice, CellCoord cell, SoundCatalog catalog)
    {
        var at = _positionalVoices.FindIndex(v => v.Handle == voice);
        var point = PositionalSoundRules.Point(cell.X, cell.Y);
        if (at < 0 || _positionalVoices[at].Point == point) return;
        var moved = _positionalVoices[at] = _positionalVoices[at] with { Point = point };
        if ((_soundListener ?? ViewListener()) is not { } listener) return;
        var level = PositionalSoundRules.Level(point, listener, Positional(catalog.Positional), moved.Size);
        _audio?.Reposition(voice, AudioVolumeRules.AdjustedVolume(level.Volume, AudioVolumeRules.ChannelVolume(_audioVolumes, AudioChannel.Effects)), PositionalSoundRules.Pan(level.Balance));
    }

    private void StopEyeCandyVoices(Func<(GoalHandle Run, int Entry), bool> ended)
    {
        if (_eyeCandyVoices.Count == 0) return;
        foreach (var key in _eyeCandyVoices.Keys.Where(ended).ToArray())
        {
            _eyeCandyVoices.Remove(key, out var stopped);
            if (stopped is not { } voice) continue;
            _audio?.Stop(voice);
            _positionalVoices.RemoveAll(v => v.Handle == voice);
            GD.Print($"ARC-MAGIC-5457 eye-candy-sound-stop run={key.Run.RunId} entry={key.Entry}");
        }
    }

    /// <summary>ARC-MAGIC-5457 (0x458C00): a missile's sound, once, on the tile it leaves.</summary>
    internal void PlaySpellMissileSound(int sound, CellCoord at)
    {
        var played = PlayCueAt(new SoundCue(sound), at.X, at.Y, PositionalSize.Large, "spell missile");
        RecordEyeCandySound("missile", -1, sound, false);
        GD.Print($"ARC-MAGIC-5457 missile-sound sound={sound} at={at.X},{at.Y} started={played.Result?.Started ?? false}");
    }
}
