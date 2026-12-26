using Arcanum.Presentation.Audio;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// The original's interface sounds on the windows and messages of the area view, and its three volume settings in the palette (docs/audio/interface-sounds.md; checked in the 1.0.7.4 executable, docs/research/audio-evidence.md SN7–SN9,
// SN31). Interface sounds are not positional and play at the plain volume through the effects channel (ARC-UI-044).
internal sealed partial class ViewerSound
{
    internal const int BookOpenSound = 3008, BookCloseSound = 3009, BookPageSound = 3010, BookSwitchSound = 3011, LevelUpSound = 3005, QuestCompleteSound = 3028;
    private (ObjectMark Session, long Revision, IReadOnlySet<int> Completed)? _interfaceWatch;
    internal int _interfaceSoundsPlayed;

    /// <summary>Plays an interface sound; true when it started.</summary>
    internal bool PlayInterfaceSound(int id, string what)
    {
        if (_audio is null) return false;
        var (_, _, result) = PlaySfx(id);
        if (result?.Started == true) _interfaceSoundsPlayed++;
        _cueNotice = $"{what} {id}: {result?.Status.ToString() ?? "not played"}";
        return result?.Started == true;
    }

    /// <summary>Per frame: a quest that became completed for the PC plays the quest sound (checked once per session revision; the
    /// original plays it on every set to completed, which the session does not report). The level-up sound plays with each level-up
    /// message since ARC-UI-046 (<see cref="TerrainViewerApp.ShowLevelUps"/>).</summary>
    private void TickInterfaceSounds()
    {
        if (_scene.Session is not { } session) { _interfaceWatch = null; return; }
        if (_interfaceWatch is { } seen && ReferenceEquals(seen.Session, ObjectMark.Of(session)) && seen.Revision == session.Version.Revision) return;
        IReadOnlySet<int> completed = session.QueryStory().Quests.Where(q => q.Effective == SessionQuestState.Completed).Select(q => q.Quest).ToHashSet();
        if (_interfaceWatch is { } before && ReferenceEquals(before.Session, ObjectMark.Of(session)))
        {
            if (completed.Any(q => !before.Completed.Contains(q))) PlayInterfaceSound(QuestCompleteSound, "quest completed");
        }
        _interfaceWatch = (ObjectMark.Of(session), session.Version.Revision, completed);
    }

    /// <summary>A volume setting changed in the palette (SN8): it is saved, every live sound of its channel takes the bare
    /// channel volume, and an effects change also moves the listener to the PC and recalculates the positional sounds (SN7).</summary>
    internal void PaletteVolumeChanged(AudioChannel channel, int setting)
    {
        if (setting is < 0 or > AudioVolumes.Max) return;
        _audioVolumes = _audioVolumes.With(channel, setting);
        var saved = _audioStore?.Save(_audioVolumes) == true;
        _audioOrigin = saved ? "saved setting" : _audioStore?.Persistent == true ? "not saved" : "this run only";
        var volume = AudioVolumeRules.ChannelVolume(_audioVolumes, channel);
        _audio?.FlattenChannel(channel, volume);
        if (channel == AudioChannel.Effects && _client.ActorCell() is { } pc && AreaSoundCatalog() is { } catalog)
            MoveSoundListener(PositionalSoundRules.Point(pc.X, pc.Y), catalog);
        GD.Print($"ARC-UI-044 volume {channel}={setting} channel={volume} saved={saved}");
        _client.BindAudioPalette(); _client.RefreshReadyStatus();
    }

    /// <summary>An item taken in the inventory window: its pickup sound, not positional (the original plays it when the item is
    /// picked up in its inventory window; the viewer's take is one click).</summary>
    internal void PlayTakenItemSound(string item)
    {
        if (_audio is null || EntitySounds(item) is not { } fields
            || Arcanum.Simulation.Sound.SoundCueRules.Item(Arcanum.Simulation.Sound.ItemSoundAction.Pickup, SessionSoundCues.Item(fields)) is not { } cue) return;
        PlayInterfaceSound(cue.Id, "item taken");
    }
}
