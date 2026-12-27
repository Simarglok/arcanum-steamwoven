using Arcanum.Data.Audio;
using Arcanum.Presentation.Audio;
using Godot;

namespace Arcanum.TerrainViewer;

// What the world-map stages check of the sound of a journey: its one song while it runs, and the landing map's schemes after it.
public partial class ViewerToolsApp
{
    /// <summary>The journey's song sounds alone at the music volume, the scheme slots are empty and the AI knows the hero as switched off.</summary>
    private ViewerAudioHandle RequireTravelMusicForSmoke(string when)
    {
        var state = _areaSession!.QuerySound().State;
        if (_sound._travelMusic is not { } song || _audio is null) throw TravelMusicFail(when + ": no travel music");
        if (_audio.Audible && !_audio.IsPlaying(song)) throw TravelMusicFail(when + ": the travel music does not play");
        var expected = AudioVolumeRules.ChannelVolume(_audioVolumes, AudioChannel.Music);
        if (_audio.Volume(song) is not { } volume || Math.Abs(volume - expected) > 1) throw TravelMusicFail($"{when}: volume {_audio.Volume(song)}, the music channel has {expected}");
        if ((state.Slot0, state.Slot1) != (0, 0) || _schemeVoices.Count != 0) throw TravelMusicFail($"{when}: schemes {state.Slot0}/{state.Slot1}, voices {_schemeVoices.Count} beside the travel music");
        if (AreaAiHostNow() is { PcHidden: false }) throw TravelMusicFail(when + ": the AI sees the hero during the journey");
        GD.Print($"native-smoke travel-music plays ({when})");
        return song;
    }

    /// <summary>The song is gone and the slots hold what the opening of the landing's map and its sector ask for (Steamwoven).</summary>
    private void RequireLandingSoundForSmoke(string when)
    {
        if (_sound._travelMusic is not null) throw TravelMusicFail(when + ": the travel music outlived the journey");
        if (AreaAiHostNow() is { PcHidden: true }) throw TravelMusicFail(when + ": the AI still holds the hero for switched off");
        var state = _areaSession!.QuerySound().State;
        if (CurrentSoundSector() is not { } at) throw TravelMusicFail(when + ": no sector");
        var record = SectorSound(at) is { } own && (own.MusicScheme, own.AmbientScheme) != (0, 0) ? (own.MusicScheme, own.AmbientScheme)
            : MapSoundDefault(at.Map) is { } map ? (map.Music, map.Ambient) : (0, 0);
        int Loaded(int id) => id != 0 && AreaSoundCatalog()!.Scheme(id).Status == SoundSchemeStatus.Loaded ? id : 0;
        var expected = new[] { Loaded(record.Item1), Loaded(record.Item2) }.Where(id => id != 0).Distinct().Order().ToArray();
        var found = new[] { state.Slot0, state.Slot1 }.Where(id => id != 0).Order().ToArray();
        if (!state.CombatMusic && !expected.SequenceEqual(found)) throw TravelMusicFail($"{when}: slots {state.Slot0}/{state.Slot1}, the landing asks for {record}");
        GD.Print($"native-smoke travel-music PASS ({when}) slots={state.Slot0}/{state.Slot1} sector={at.Sector}");
    }

    private static InvalidOperationException TravelMusicFail(string why)
    {
        GD.Print("native-smoke travel-music FAIL " + why);
        return new InvalidOperationException("travel music smoke: " + why);
    }
}
