using Arcanum.Data.Audio;
using Arcanum.Presentation.Audio;
using Arcanum.Session;
using Arcanum.World;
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
        RequireNoWorldLoopForSmoke(when);
        GD.Print($"native-smoke travel-music plays ({when})");
        return song;
    }

    /// <summary>No scenery and no eye candy of the map the hero left loops beside the journey's song.</summary>
    private void RequireNoWorldLoopForSmoke(string when)
    {
        if (_sound._sceneryVoices.Count + _sound._eyeCandyVoices.Count is > 0 and var loops) throw TravelMusicFail($"{when}: {loops} looping sound(s) of the map beside the travel music");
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

    /// <summary>The player stops a journey before its first step, in the Original setting: the hero lands in the sector the journey began in, so nothing asks for a scheme and it is silent.
    /// The map's sound is asked for again afterwards, in the setting before.</summary>
    private async Task RunTravelCancelSmokeAsync()
    {
        var session = _areaSession!;
        var rules = session.Rules;
        session.SelectRules(RuleMode.Original);
        try
        {
            var began = CurrentSoundSector();
            InventoryKey(Key.W);
            if (!WorldMapOpen || _worldMap is not { } map) throw TravelMusicFail("cancel: W did not open the world map: " + _worldMapStatus);
            if (!Enumerable.Range(1, _worldMapData!.Data!.TravelAreas.Count - 1).Any(area => map.AddArea(area) == AreaWorldMapRefusal.None && map.Estimate().Steps > 1)) throw TravelMusicFail("cancel: no area plans from here");
            RenderWorldMap(null);
            InventoryKey(Key.Enter);
            RequireTravelMusicForSmoke("a journey the player will stop");
            CloseWorldMapByPlayer();
            if (_sound._travelMusic is not null) throw TravelMusicFail("cancel: the travel music outlived the journey");
            for (long until = 0; _mapHandoff is not null && SmokeWaiting(ref until, 300_000);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            TickSceneSound();
            var state = session.QuerySound().State;
            if (WorldMapOpen || _mapHandoff is not null || !ReferenceEquals(session, _areaSession) || CurrentSoundSector() != began) throw TravelMusicFail($"cancel: landed in {CurrentSoundSector()}, began in {began}");
            if ((state.Slot0, state.Slot1) != (0, 0) || _schemeVoices.Count != 0) throw TravelMusicFail($"cancel: schemes {state.Slot0}/{state.Slot1} after an Original landing in the same sector");
            GD.Print($"native-smoke travel-music PASS (cancel, Original, silent) sector={began?.Sector}");
        }
        finally
        {
            session.SelectRules(rules);
            if (CurrentSoundSector() is { } at) _sound.EnterAreaMapSound(at.Map);
        }
    }

    private static InvalidOperationException TravelMusicFail(string why)
    {
        GD.Print("native-smoke travel-music FAIL " + why);
        return new InvalidOperationException("travel music smoke: " + why);
    }
}
