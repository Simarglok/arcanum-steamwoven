using Arcanum.Data.Audio;
using Arcanum.Presentation;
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
    /// The map's sound is asked for again afterwards, in the setting before. The stop is the key W, then the Travel button, then each view button, which in the Steamwoven setting does nothing.</summary>
    private async Task RunTravelCancelSmokeAsync()
    {
        foreach (var button in new AreaWorldMapArtButton?[] { null, AreaWorldMapArtButton.Travel, AreaWorldMapArtButton.Zoom, AreaWorldMapArtButton.Whole }) await RunTravelCancelSmokeAsync(button);
    }

    private async Task RunTravelCancelSmokeAsync(AreaWorldMapArtButton? button)
    {
        void Click(AreaWorldMapArtButton pressed)
        {
            var view = _worldMapPanel!.ArtView;
            var (art, x, y) = AreaWorldMapArtLayout.Button(pressed);
            if (view._look is not { } look) throw TravelMusicFail($"cancel: no window art to press {pressed} in");
            var centre = new Vector2(x, y) + look.Art[art][0].GetSize() / 2;
            if (view.ButtonAt(centre) != pressed) throw TravelMusicFail($"cancel: {pressed} is not at {centre}");
            view.LeftForSelfTest(centre, true); view.LeftForSelfTest(centre, false);
        }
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
            var ahead = map.Waypoints.Count;
            if (button is AreaWorldMapArtButton.Zoom or AreaWorldMapArtButton.Whole)
            {
                session.SelectRules(RuleMode.Steamwoven);
                Click(button.Value);
                if (!WorldMapOpen || !map.Travelling || _worldMapPanel!.ArtView.Kind != AreaWorldMapKind.Map) throw TravelMusicFail($"{button} touched the journey in the Steamwoven setting");
                session.SelectRules(RuleMode.Original);
            }
            _worldMapPanel!.Confirm();
            if (!map.Travelling) throw TravelMusicFail("Enter stopped the journey it began");
            if (button is { } stop) Click(stop); else CloseWorldMapByPlayer();
            if (map.Travelling || map.Waypoints.Count != ahead) throw TravelMusicFail($"cancel by {button}: travelling={map.Travelling}, {map.Waypoints.Count} of {ahead} waypoint(s) stay");
            if (_sound._travelMusic is not null) throw TravelMusicFail("cancel: the travel music outlived the journey");
            for (long until = 0; _mapHandoff is not null && SmokeWaiting(ref until, 300_000);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            TickSceneSound();
            var state = session.QuerySound().State;
            if (WorldMapOpen || _mapHandoff is not null || !ReferenceEquals(session, _areaSession) || CurrentSoundSector() != began) throw TravelMusicFail($"cancel: landed in {CurrentSoundSector()}, began in {began}");
            if ((state.Slot0, state.Slot1) != (0, 0) || _schemeVoices.Count != 0) throw TravelMusicFail($"cancel: schemes {state.Slot0}/{state.Slot1} after an Original landing in the same sector");
            GD.Print($"native-smoke travel-music PASS (cancel by {button?.ToString() ?? "W"}, Original, silent) sector={began?.Sector}");
        }
        finally
        {
            _keptWorldRoute.Clear(); // the journey broken off here is not the next stage's
            session.SelectRules(rules);
            if (CurrentSoundSector() is { } at) _sound.EnterAreaMapSound(at.Map);
        }
    }

    /// <summary>The area portal lands three times within the start map, and each landing loads the window again: in the hero's own sector and in one whose sound record is 0/0 the same songs play on (the same player and
    /// voices, the slots untouched, the map's default pair not asked for); in a sector with a pair of its own that pair replaces them (0x4D3460 opens no map here, 0x4F2330 asks for the sector's pair alone).</summary>
    private async Task RunTeleportMusicSmokeAsync()
    {
        if (_areaSession is not { } session || session.QueryHero() is null) return;
        if (_worldMapData?.Data is not { } data || CurrentAreaMap != data.StartRuntime || _worldActor.Session is not AreaGridSession grid || CurrentSoundSector() is not { } began)
        { GD.Print("native-smoke teleport-music SKIP (not on the start map)"); return; }
        (int Map, long Sector) Sector(Arcanum.Simulation.Travel.TravelLocation at) => (began.Map, new Arcanum.Data.Maps.WorldSectorCoordinate((int)(at.X / 64), (int)(at.Y / 64)).Id);
        int Loaded(int id) => id != 0 && AreaSoundCatalog()!.Scheme(id).Status == SoundSchemeStatus.Loaded ? id : 0;
        int[] Pair(int music, int ambient) => [.. new[] { Loaded(music), Loaded(ambient) }.Where(id => id != 0).Distinct().Order()];
        int[] Slots() => session.QuerySound().State is var state ? [.. new[] { state.Slot0, state.Slot1 }.Where(id => id != 0).Order()] : [];
        var places = data.TravelAreas.Skip(1).Where(area => area.Location != default && Sector(area.Location) != began)
            .Select(area => (area.Location, Record: SectorSound(Sector(area.Location)))).Where(place => place.Record is not null)
            .Select(place => (place.Location, Pair: (Music: place.Record!.MusicScheme, Ambient: place.Record.AmbientScheme))).ToArray();
        var silent = places.Where(place => place.Pair == (0, 0)).ToArray();
        var map = MapSoundDefault(began.Map) is { } pair ? Pair(pair.Music, pair.Ambient) : [];
        // The songs that play before the first landing are neither the map's default pair nor the last sector's.
        var own = places.Where(place => Pair(place.Pair.Music, place.Pair.Ambient) is { Length: > 0 } found && !found.Intersect(map).Any()).ToArray();
        // The first of them with a song at this hour, so that a voice is there to be kept (loops start on the player's 250 ms tick).
        var start = own.FirstOrDefault();
        foreach (var place in own.DistinctBy(place => place.Pair))
        {
            start = place;
            session.PlaySoundScheme(session.Version, place.Pair.Music, place.Pair.Ambient);
            for (var since = System.Diagnostics.Stopwatch.StartNew(); since.ElapsedMilliseconds < 600;) { TickSceneSound(); if (_schemeVoices.Count > 0) break; await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
            if (_schemeVoices.Count > 0) break;
        }
        if (_schemeVoices.Count == 0) throw TeleportMusicFail("no pair of an area has a song at this hour");
        var playing = Pair(start.Pair.Music, start.Pair.Ambient);
        var others = own.Where(place => !Pair(place.Pair.Music, place.Pair.Ambient).Intersect(playing).Any()).ToArray();
        if (silent.Length == 0 || playing.Length == 0 || others.Length == 0)
            throw TeleportMusicFail($"the start map has no areas to test with: {silent.Length} with 0/0, {own.Length} with a pair of their own, {others.Length} with another");
        var other = others[0];
        if (!Slots().SequenceEqual(playing)) throw TeleportMusicFail($"slots {string.Join('/', Slots())}, asked for {start.Pair}");
        var cell = grid.Chart.ToWorld(grid.State.CommittedCell);
        var player = _schemePlayer; var voices = _schemeVoices.ToArray();
        await Land(new(cell.X, cell.Y), "the hero's own sector"); RequireKept("the hero's own sector");
        await Land(silent[0].Location, "a sector with 0/0"); RequireKept("a sector with 0/0");
        await Land(other.Location, "a sector with its own pair");
        if (!Slots().SequenceEqual(Pair(other.Pair.Music, other.Pair.Ambient))) throw TeleportMusicFail($"a sector with its own pair {other.Pair}: slots {string.Join('/', Slots())}");
        GD.Print($"native-smoke teleport-music PASS songs={voices.Length} kept={string.Join('/', playing)} then={other.Pair}");

        async Task Land(Arcanum.Simulation.Travel.TravelLocation to, string where)
        {
            var load = _lastLoad;
            PortalTeleport(SessionSpellCaster.Hero, new(to.X, to.Y));
            if (ReferenceEquals(load, _lastLoad)) throw TeleportMusicFail(where + ": the portal loaded no window: " + _worldMapStatus);
            for (long until = 0; _mapHandoff is not null && SmokeWaiting(ref until, 180_000);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            TickSceneSound();
            if (_mapHandoff is not null || !ReferenceEquals(session, _areaSession) || CurrentSoundSector() != Sector(to)) throw TeleportMusicFail($"{where}: stands in {CurrentSoundSector()}, asked for {Sector(to)}");
            if (session.QueryActor().Cell is var stands && (stands.X, stands.Y) != ((int)to.X, (int)to.Y)) throw TeleportMusicFail($"{where}: the portal set the hero on {stands}, not on ({to.X},{to.Y})");
        }

        void RequireKept(string where)
        {
            if (!Slots().SequenceEqual(playing)) throw TeleportMusicFail($"{where}: slots {string.Join('/', Slots())}, {string.Join('/', playing)} played before");
            if (!ReferenceEquals(player, _schemePlayer)) throw TeleportMusicFail(where + ": the scheme player began anew");
            if (!voices.All(voice => _schemeVoices.TryGetValue(voice.Key, out var now) && now.Equals(voice.Value) && _audio!.Volume(now) is not null)) throw TeleportMusicFail(where + ": a song of before ended or began anew");
            GD.Print($"native-smoke teleport-music kept ({where}) slots={string.Join('/', playing)} songs={voices.Length}");
        }
    }

    private static InvalidOperationException TeleportMusicFail(string why)
    {
        GD.Print("native-smoke teleport-music FAIL " + why);
        return new InvalidOperationException("teleport music smoke: " + why);
    }

    private static InvalidOperationException TravelMusicFail(string why)
    {
        GD.Print("native-smoke travel-music FAIL " + why);
        return new InvalidOperationException("travel music smoke: " + why);
    }
}
