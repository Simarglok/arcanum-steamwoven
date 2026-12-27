using Arcanum.Data.Audio;
using Arcanum.Data.Maps;
using Arcanum.Presentation.Audio;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// The session's music and ambient schemes play in the area view (exterior, cave and map mode; docs/audio/scheme-player.md). The client tells the session when a map opens (its default pair from the map info) and when the hero enters another
// sector (its sound record); SchemePlayer turns the session's slots, the game hour and real time into song, ambient and combat commands, which are played here. A quick load keeps the loaded state; only the player starts afresh (ARC-UI-041).
internal sealed partial class ViewerSound
{
    internal SchemePlayer? _schemePlayer;
    internal IAudioRandom _audioRandom = new SystemAudioRandom(new Random());
    internal readonly Dictionary<long, ViewerAudioHandle> _schemeVoices = [];
    internal ViewerAudioHandle? _combatStinger, _combatLoop;
    private (string Module, WorldCatalog? World, MapList? Maps)? _soundWorld;
    private readonly Dictionary<int, SchemeSounds?> _schemeCache = [];
    private readonly Dictionary<(int Map, long Sector), SectorSoundRecord?> _sectorSoundCache = [];
    private readonly Dictionary<string, SoundPayload> _ambientPayloads = new(StringComparer.Ordinal);
    private (int Map, long Sector)? _soundSector;
    private string? _schemeNotice;
    internal int _ambientStarts;

    private sealed class CatalogSchemes(SoundCatalog catalog) : ISessionSoundSchemes
    {
        public bool Loads(int schemeId) => catalog.Scheme(schemeId).Status == SoundSchemeStatus.Loaded;
        public bool StartsTransition(int schemeId) => catalog.Scheme(schemeId).Entries.Any(e => e.Kind == SoundSchemeEntryKind.TransitionSong);
    }

    internal SoundCatalog? AreaSoundCatalog() => _client.Arguments?.ModulePath is { } module ? SoundCatalogFor(module) : null;

    // The universal map catalogue and map list of the module, opened once on the sound catalogue's stack.
    internal (WorldCatalog? World, MapList? Maps) SoundWorld()
    {
        if (_client.Arguments?.ModulePath is not { } module || AreaSoundCatalog() is null || _soundContent?.Stack is not { } stack) return (null, null);
        if (_soundWorld is { } cached && cached.Module == module) return (cached.World, cached.Maps);
        var maps = MapList.Read(stack);
        var world = WorldCatalog.Open(stack);
        _soundWorld = (module, world, maps.Status == MapListStatus.Read ? maps : null);
        _sectorSoundCache.Clear();
        GD.Print($"ARC-UI-041 map catalogue maps={world.Maps.Count} list={maps.Status}");
        return (_soundWorld.Value.World, _soundWorld.Value.Maps);
    }

    private WorldMap? SoundMap(int catalogueMap)
    {
        var (world, maps) = SoundWorld();
        return maps?.ByCatalogue(catalogueMap) is { } entry ? world?.Find(entry.Name) : null;
    }

    /// <summary>The map info's <c>SoundScheme</c> pair of a map, or null without one.</summary>
    internal SessionMapSound? MapSoundDefault(int catalogueMap) =>
        SoundMap(catalogueMap)?.Info is { MusicScheme: { } music } info ? new SessionMapSound(music, info.AmbientScheme ?? 0) : null;

    /// <summary>For a quick load: the default pair of the saved actor's map (the original opens it before loading sound).</summary>
    internal SessionMapSound? MapSoundDefault(ActorPlacement actor) =>
        SoundWorld().Maps?.ByRuntime(actor.Map.RuntimeMap) is { } entry ? MapSoundDefault(entry.Catalogue) : null;

    /// <summary>A map opened in play (area start, a cave or map transfer, a journey's landing): the session stops every sound and plays the map's
    /// default pair; every sound of the scene stops; the arrival sector applies.</summary>
    internal void EnterAreaMapSound(int catalogueMap)
    {
        if (_scene.Session is not { } session || _audio is null || AreaSoundCatalog() is not { } catalog) return;
        session.AttachSoundSchemes(new CatalogSchemes(catalog));
        var mapDefault = MapSoundDefault(catalogueMap);
        var landed = TakeJourneyLanding(catalogueMap, out var from);
        var result = session.EnterMapSound(session.Version, mapDefault, landed);
        StopSceneSound();
        // Without a map opening only a change of sector asks for a pair, so the Original setting keeps the sector the journey began in.
        _soundSector = landed && session.Rules.Sound.JourneyLosesSchemes ? from : null; FollowAreaSound();
        var state = session.QuerySound().State;
        GD.Print($"ARC-UI-041 map-sound map={catalogueMap} default={(mapDefault is { } d ? $"{d.Music}/{d.Ambient}" : "none")} result={result.Disposition} slots={state.Slot0}/{state.Slot1}");
    }

    /// <summary>A quick load replaced the session: it already holds the loaded sound state; the scene starts afresh.</summary>
    internal void RebindAreaSound()
    {
        if (_scene.Session is not { } session || AreaSoundCatalog() is not { } catalog) return;
        session.AttachSoundSchemes(new CatalogSchemes(catalog));
        StopTravelMusic(); _travelFrom = null;
        StopSceneSound();
        _soundSector = CurrentSoundSector();
    }

    // The map's sound ends with the map.
    internal void RetireAreaSound()
    {
        StopTravelMusic();
        StopAllSounds(); _schemePlayer = null; _schemeVoices.Clear(); _combatStinger = _combatLoop = null; _soundSector = null;
        StopPositionalSound();
    }

    /// <summary>
    /// ARC-RENDER-3129: the main map's window moved under the same session. The original streams sectors in place, and nothing of that
    /// requests a scheme or stops one (exe read, audio study SN39: the scheme request has no streaming caller; only a map open, the local PC's
    /// sector change, a script, combat and a movie lock do), so the song, its voices and the sector keep playing. Only the cues placed
    /// in the old window's cells (positional one-shots, scenery loops) end: their points are cells of the old chart.
    /// </summary>
    internal void KeepAreaSoundAcrossWindowMove()
    {
        // ARC-MAGIC-5467 (ledger ES10): a looping eye candy's run goes on across the move, and so does the one voice it holds (its point is a world cell).
        var held = _eyeCandyVoices.ToArray();
        var kept = _positionalVoices.Where(v => held.Any(h => h.Value == v.Handle)).ToArray();
        EndPlacedSounds(kept);
        _positionalVoices.AddRange(kept);
        foreach (var (key, voice) in held) _eyeCandyVoices[key] = voice;
    }

    /// <summary>
    /// The scene of a teleport within the map shown ends: the original opens no map (0x4D3460), so the slots, their songs and the sector left behind
    /// stay, and only the new sector's pair is asked for (0x4F2330, <see cref="FollowAreaSound"/>). The sounds placed in the old window end. False, with
    /// nothing done, for the landing of a journey, which has a rule of its own (<see cref="SoundRuleProfile.JourneyLosesSchemes"/>).
    /// </summary>
    internal bool KeepForTeleportWithinMap()
    {
        if (_travelFrom is not null) return false;
        EndPlacedSounds([]);
        return true;
    }

    private void EndPlacedSounds(PositionalVoice[] kept)
    {
        foreach (var voice in _positionalVoices.Except(kept).ToArray()) _audio?.Stop(voice.Handle);
        foreach (var voice in _sceneryVoices.Values.ToArray()) _audio?.Stop(voice);
        StopPositionalSound();
    }

    internal void StopSceneSound()
    {
        StopAllSounds();
        _schemeVoices.Clear(); _combatStinger = _combatLoop = null;
        StopPositionalSound();
        _schemePlayer = new SchemePlayer(WrapReversedWindows, _scene.Session?.QuerySound().CombatStarts ?? 0);
    }

    /// <summary>ARC-UI-3604: every sound stops but combat music (SN10); the scheme player forgets its slots, so the pair the unlock
    /// requests starts its songs again although the slots hold the same schemes as before the movie.</summary>
    internal void SilenceForMovie()
    {
        StopMenuMusic();
        _audio?.StopAllExcept(new[] { _combatStinger, _combatLoop }.OfType<ViewerAudioHandle>());
        _schemeVoices.Clear(); _schemePlayer?.ForgetSchemes();
        StopPositionalSound();
    }

    // Steamwoven runs a reversed hour window past midnight; the Original setting keeps the original's silence (SN14).
    internal bool WrapReversedWindows => _scene.Session?.Rules.Sound.HourWindowsNeverWrap != true;

    internal (int Map, long Sector)? CurrentSoundSector()
    {
        if (_scene.Area is not { } area || _scene.Actor.Session is not AreaGridSession grid) return null;
        var cell = grid.Chart.ToWorld(grid.State.CommittedCell);
        return (area.Snapshot.CatalogueMap, new WorldSectorCoordinate((int)(cell.X / 64), (int)(cell.Y / 64)).Id);
    }

    /// <summary>The PC entered another sector: its sound record's pair plays unless both ids are 0.</summary>
    private void FollowAreaSound()
    {
        if (_scene.Session is not { } session || CurrentSoundSector() is not { } current || current == _soundSector) return;
        _soundSector = current;
        if (SectorSound(current) is not { } record) return;
        var result = session.EnterSectorSound(session.Version, record.MusicScheme, record.AmbientScheme);
        if (result.Disposition == GameSessionDisposition.Changed)
            GD.Print($"ARC-UI-041 sector-sound sector={current.Sector} pair={record.MusicScheme}/{record.AmbientScheme}");
    }

    internal SectorSoundRecord? SectorSound((int Map, long Sector) key)
    {
        if (_sectorSoundCache.TryGetValue(key, out var cached)) return cached;
        SectorSoundRecord? record = null;
        if (SoundMap(key.Map) is { } map && WorldSectorCoordinate.TryFromId(key.Sector, out var coordinate) && map.HasSectorFile(coordinate)
            && SoundWorld().World!.ReadSector(map, coordinate).Sector is { } sector)
            record = SoundCatalog.SectorSound(sector);
        _sectorSoundCache[key] = record;
        return record;
    }

    internal SchemeSounds? SchemeContent(int id)
    {
        if (id == 0 || AreaSoundCatalog() is not { } catalog) return null;
        if (_schemeCache.TryGetValue(id, out var cached)) return cached;
        var scheme = catalog.Scheme(id);
        SchemeSounds? content = scheme.Status != SoundSchemeStatus.Loaded ? null : new(id, scheme.Entries.Select(e => new SchemeSound(e.ListNumber,
            e.Kind switch
            {
                SoundSchemeEntryKind.LoopSong => SchemeSoundKind.LoopSong,
                SoundSchemeEntryKind.AnchorSong => SchemeSoundKind.AnchorSong,
                SoundSchemeEntryKind.TransitionSong => SchemeSoundKind.TransitionSong,
                _ => SchemeSoundKind.Ambient,
            }, e.File.Status == SoundFileStatus.Found ? e.File.Key : null, e.Frequency, e.HourStart, e.HourEnd, e.VolumeMin, e.VolumeMax,
            e.BalanceLeft, e.BalanceRight)).ToArray());
        _schemeCache[id] = content;
        return content;
    }

    /// <summary>One frame of scheme sound: the PC's sector, then the player's commands.</summary>
    internal void TickSceneSound()
    {
        if (_scene.Session is not { } session || _audio is null || _schemePlayer is null || AreaSoundCatalog() is not { } catalog) return;
        FollowAreaSound();
        // Song voices the backend released (a finished one-shot, a faded loop) leave the map.
        foreach (var (voice, handle) in _schemeVoices.ToArray()) if (_audio.Volume(handle) is null) _schemeVoices.Remove(voice);
        var view = session.QuerySound();
        var state = view.State;
        var input = new SchemeInput(SchemeContent(state.Slot0), SchemeContent(state.Slot1), state.RestorePending, view.CombatStreams, view.CombatStarts);
        var commands = _schemePlayer.Update(input, (long)Time.GetTicksMsec(), session.QueryClockSnapshot().Hour,
            voice => _schemeVoices.TryGetValue(voice, out var handle) && _audio.IsPlaying(handle), _audioRandom);
        foreach (var command in commands) Execute(command, catalog, _schemeVoices, session.QueryClockSnapshot().Hour, session);
    }

    /// <param name="voices">The song voices of the player whose command this is (the scene's, or the main menu's: ARC-UI-139).</param>
    /// <param name="hour">The hour the player ticked at (for the log).</param>
    /// <param name="session">The session that hears a finished transition song; null for the menu's player (no session, no restore).</param>
    internal void Execute(SchemeCommand command, SoundCatalog catalog, Dictionary<long, ViewerAudioHandle> voices, int hour, GameSessionOwner? session)
    {
        var music = AudioVolumeRules.ChannelVolume(_audioVolumes, AudioChannel.Music);
        switch (command.Kind)
        {
            case SchemeCommandKind.StartSong:
                ViewerAudioHandle? songHandle = command.Sound!.File is { } song ? Play(catalog.OpenPayload(catalog.ResolveFile(song)), AudioChannel.Music,
                    AudioVolumeRules.StartVolume(command.Volume, music), command.Loop) : null;
                if (songHandle is { } started) voices[command.Voice] = started;
                // ARC-RES-075: every song start and fade is in the log, so a report of silence shows whether a song was due.
                GD.Print($"ARC-UI-041 song start entry={command.Sound.ListNumber} file={command.Sound.File ?? "none"} "
                    + $"window={command.Sound.HourStart}-{command.Sound.HourEnd} hour={hour} loop={command.Loop} started={songHandle is not null}");
                break;
            case SchemeCommandKind.FadeOut:
                var faded = voices.Remove(command.Voice, out var fading);
                if (faded) _audio!.FadeOut(fading, command.FadeMs);
                GD.Print($"ARC-UI-041 song fade entry={command.Sound?.ListNumber} hour={hour} faded={faded}");
                break;
            case SchemeCommandKind.PlayAmbient:
                if (command.Sound!.File is { } ambient)
                {
                    if (!_ambientPayloads.TryGetValue(ambient, out var payload))
                        _ambientPayloads[ambient] = payload = catalog.OpenPayload(catalog.ResolveFile(ambient));
                    var effects = AudioVolumeRules.ChannelVolume(_audioVolumes, AudioChannel.Effects);
                    if (Play(payload, AudioChannel.Effects, AudioVolumeRules.StartVolume(command.Volume, effects), false, (command.Balance - 64) / 64.0) is not null)
                        _ambientStarts++;
                }
                break;
            case SchemeCommandKind.TransitionFinished:
                voices.Remove(command.Voice);
                session?.FinishSoundTransition(session.Version);
                break;
            case SchemeCommandKind.StartCombat:
                if (_combatStinger is { } oldStinger) _audio!.Stop(oldStinger);
                if (_combatLoop is { } oldLoop) _audio!.Stop(oldLoop);
                _combatStinger = Play(catalog.OpenPayload(catalog.ResolveSoundFile(SoundCatalog.CombatStingerName(command.Stinger))), AudioChannel.Music, music, false);
                _combatLoop = Play(catalog.OpenPayload(catalog.ResolveSoundFile(SoundCatalog.CombatLoopName)), AudioChannel.Music, music, true);
                _schemeNotice = $"combat music (stinger {command.Stinger})";
                break;
            case SchemeCommandKind.StopCombat:
                if (_combatStinger is { } stinger) _audio!.Stop(stinger);
                if (_combatLoop is { } loop) _audio!.Stop(loop);
                _combatStinger = _combatLoop = null; _schemeNotice = null;
                break;
        }
    }

    private ViewerAudioHandle? Play(SoundPayload payload, AudioChannel channel, int volume, bool loop, double pan = 0) =>
        _audio!.Play(payload, channel, volume, loop, pan) is { Started: true, Handle: { } handle } ? handle : null;

    internal string SchemeStatus()
    {
        if (_scene.Session is not { } session || _schemePlayer is null) return "";
        var state = session.QuerySound().State;
        return $" | music/ambient: slots {state.Slot0}/{state.Slot1}{(state.CombatMusic ? ", combat" : "")}, voices {_schemeVoices.Count}"
            + (_schemeNotice is null ? "" : "; " + _schemeNotice);
    }
}
