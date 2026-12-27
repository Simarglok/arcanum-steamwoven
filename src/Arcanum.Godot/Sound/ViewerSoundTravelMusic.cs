using Arcanum.Data.Audio;
using Arcanum.Presentation.Audio;
using Arcanum.Session;
using Godot;

namespace Arcanum.TerrainViewer;

// The music of a journey over the world map (docs/audio/viewer-audio.md#travel-music, the original's world-map state switch 0x5615D0): the start stops every sound and loops one song, whatever ends the journey cuts it at once,
// and the opening of the landing's map asks for the schemes again. The song goes on over the journey's waypoints and under the in-play menu.
internal sealed partial class ViewerSound
{
    internal ViewerAudioHandle? _travelMusic;
    /// <summary>Whether a journey runs: the hero is switched off, so the critters make no sound (audio study SN24).</summary>
    private bool _travelling;
    /// <summary>The session of the journey with the map and sector it began in, until the landing's map opens. A scene that ended without a landing leaves it behind, so it counts for that session only.</summary>
    private (GameSessionOwnerIdentity Session, (int Map, long Sector) Place)? _travelFrom;

    internal void StartTravelMusic()
    {
        if (_scene.Session is not { } session || _audio is null || AreaSoundCatalog() is not { } catalog) return;
        _travelFrom = CurrentSoundSector() is { } place ? (session.Identity, place) : null;
        session.StartJourneySound(session.Version);
        StopSceneSound();
        _travelling = true;
        // A locked sound refuses the song, but the stop has happened (0x41C450).
        if (session.QuerySound().LockDepth == 0)
            _travelMusic = Play(catalog.OpenPayload(catalog.ResolveSoundFile(SoundCatalog.WorldMapTravelMusicName)), AudioChannel.Music,
                AudioVolumeRules.ChannelVolume(_audioVolumes, AudioChannel.Music), loop: true);
        GD.Print($"travel-music start file={SoundCatalog.WorldMapTravelMusicName} started={_travelMusic is not null}");
    }

    /// <summary>The journey ended, however it did; nothing without one.</summary>
    internal void StopTravelMusic()
    {
        if (!_travelling) return;
        _travelling = false;
        if (_travelMusic is { } song) _audio?.Stop(song);
        _travelMusic = null;
        GD.Print("travel-music stop");
    }

    /// <summary>The session refused the landing, so no map opens: the shown map's schemes are asked for and its scenery loops begin again, as the landing would have done.</summary>
    internal void ResumeAfterRefusedLanding()
    {
        if (_travelFrom is not { } from) return;
        EnterAreaMapSound(from.Place.Map);
        SceneryLoops.BeginAgain();
    }

    /// <summary>Whether the opening of a map is the landing of a journey that began on it. The journey is forgotten.</summary>
    private bool TakeJourneyLanding(int catalogueMap, out (int Map, long Sector)? from)
    {
        from = _travelFrom is { } began && began.Session == _scene.Session?.Identity ? began.Place : null;
        _travelFrom = null;
        return from?.Map == catalogueMap;
    }
}
