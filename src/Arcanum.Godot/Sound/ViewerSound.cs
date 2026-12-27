using Arcanum.Data.Area;
using Arcanum.Data.Audio;
using Arcanum.Data.Content;
using Arcanum.Presentation;
using Arcanum.Presentation.Audio;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>What the sound asks the client: where the hero and the objects are, what covers the scene, and whose scripts and lines are to be heard. An answer is asked anew each time and never kept.</summary>
internal interface ISoundPort
{
    /// <summary>Makes the sound output, whose players hang in the client's tree.</summary>
    ViewerAudioBackend CreateAudioOutput();
    /// <summary>Whether a smoke or a self-test runs: it is muted and saves no volume.</summary>
    bool AutomatedVisualRun { get; }
    /// <summary>The settings of a long unattended run; null in any other. It is muted too.</summary>
    ViewerSoakSettings? Soak { get; }
    /// <summary>What the client was started with, the module among it.</summary>
    TerrainViewerArguments? Arguments { get; }
    /// <summary>Writes the volumes and what sounded last into the palette.</summary>
    void BindAudioPalette();
    /// <summary>Writes the status line anew.</summary>
    void RefreshReadyStatus();

    /// <summary>Whether the hero's death covers the scene, whose sounds stand still meanwhile.</summary>
    bool HeroDeathCovering { get; }
    /// <summary>Whether a movie covers the scene.</summary>
    bool MovieCovering { get; }
    /// <summary>Whether a movie runs; the menu's song waits for its end.</summary>
    bool MovieActive { get; }
    /// <summary>Ends the movies, which play through the sound output, before it goes.</summary>
    void AbortMovies();
    /// <summary>The main menu; null while none stands.</summary>
    AreaMainMenu? MainMenu { get; }

    /// <summary>The camera, at the centre of whose view the listener is.</summary>
    TerrainCameraController? Camera { get; }
    /// <summary>The hero's cell in world cells; null without a hero on a map.</summary>
    (long X, long Y)? ActorCell();
    /// <summary>The same cell as the loops of the scenery measure to it.</summary>
    CellCoord? HeroWorldCell();
    /// <summary>The cell where an object of the map stands now.</summary>
    (long X, long Y) LiveWorldCell(AreaObjectRecord row);
    /// <summary>The map row of an entity; null for one that the session made.</summary>
    AreaObjectRecord? EntityRow(string entity);
    /// <summary>The row of a critter wherever its home is: an NPC of the shown map, a follower of the hero, a created critter.</summary>
    AreaObjectRecord? CritterRow(string entity);
    /// <summary>The shown map's objects, which know the ones that are off or gone now; null while no map is ready.</summary>
    AreaObjectTargets? ObjectTargets();
    /// <summary>The host of the fights, which knows what a critter wears.</summary>
    AreaCombatHost? CombatHost { get; }
    /// <summary>The AI host of the shown map, whose list names the NPCs.</summary>
    AreaAiHost? AiHost { get; }
    /// <summary>Whether a smoke counts the footsteps of each body.</summary>
    bool ObserveStealthDraws { get; }

    /// <summary>The host of the scripts of used objects; null until one is made.</summary>
    AreaUseScriptHost? UseScriptHost { get; }
    /// <summary>Whether a dialog is on screen.</summary>
    bool ConversationOpen { get; }
    /// <summary>The host of the dialogs and of their scripts.</summary>
    AreaConversationHost? ConversationHost { get; }
    /// <summary>The window of the dialog, which knows the conversation shown.</summary>
    AreaConversationPanel? ConversationPanel { get; }
    /// <summary>How the dialog began, which names the voice of each line.</summary>
    AreaConversationStart? VoiceStart { get; }
    /// <summary>Where a speaker stands now.</summary>
    Func<AreaSpeaker, (long X, long Y)>? SpeakerCell { get; }
}

// The sound of the client: its output, the three original channel volumes and the original's sound catalogue for the area's module, opened once per module archive through the content root of the scripts (docs/audio/viewer-audio.md).
// The other ViewerSound*.cs files of this folder and Dialog/ViewerSoundDialogVoice.cs are the same class. Nothing else in the game writes its state (smoke stages do). It reads what runs now from the scene, where an eye candy
// is from ViewerEyeCandy, and asks the client through its port; the client's old names for it stand in TerrainViewerSoundPort.cs.
internal sealed partial class ViewerSound(ViewerScene scene, ISoundPort client, ViewerEyeCandy eyeCandy)
{
    private readonly ViewerScene _scene = scene;
    private readonly ISoundPort _client = client;
    private readonly ViewerEyeCandy _eyeCandy = eyeCandy;

    /// <summary>The original's fixed interface sound ids (docs/research/audio-evidence.md SN31), in the order the test plays.</summary>
    internal static IReadOnlyList<int> InterfaceSoundIds { get; } = Array.AsReadOnly(new[] { 3008, 3009, 3010, 3011, 3002, 3003, 3004, 3005, 3006, 3007, 3027, 3028 });
    internal ViewerAudioBackend? _audio;
    private AudioVolumesStore? _audioStore;
    internal AudioVolumes _audioVolumes = AudioVolumes.Defaults;
    private string _audioOrigin = "default";
    internal (string Module, ContentStack? Stack, SoundCatalog? Catalog, string Detail)? _soundContent;
    private string? _audioNotice;
    private int _soundTestCursor = -1;

    internal void ConfigureAudio()
    {
        _audioStore = new AudioVolumesStore(_client.AutomatedVisualRun);
        _audioVolumes = _audioStore.Load();
        _audioOrigin = !_audioStore.Persistent ? "default (automated run)" : _audioStore.HasSaved ? "saved setting" : "default (nothing saved yet)";
        _audio = _client.CreateAudioOutput();
        MuteAutomatedRun();
        GD.Print($"ARC-UI-040 audio driver={_audio.Driver} audible={_audio.Audible} volumes={_audioVolumes.Effects}/{_audioVolumes.Voice}/{_audioVolumes.Music} from={_audioOrigin}");
    }

    /// <summary>ARC-DEV-403: an automated run (smoke, self-test) plays into a muted Master bus, so the owner does not hear the
    /// tests all day; the sounds still start and play, so the audio checks hold (the driver stays the real one, not Dummy).
    /// ARC_SMOKE_SOUND=1 (`./arcanum smoke ... --env ARC_SMOKE_SOUND=1`) lets a smoke be heard. ARC-DEV-2279: a soak run (ARC_SOAK_LOG) is automated too and muted the same way.</summary>
    private void MuteAutomatedRun() { if (_client.AutomatedVisualRun || _client.Soak is not null) MuteMasterForTests(); }

    /// <summary>The mute itself, also for the self-test's own audio stage (it makes its own backend and plays real tones).</summary>
    internal static void MuteMasterForTests()
    {
        if (System.Environment.GetEnvironmentVariable("ARC_SMOKE_SOUND") == "1") return;
        AudioServer.SetBusMute(0, true);
        GD.Print("ARC-DEV-403 automated run: Master bus muted (ARC_SMOKE_SOUND=1 unmutes)");
    }

    /// <summary>The sound catalogue of the module archive the area was read from, opened once and kept; null with a detail
    /// when the module is not in a game folder or the catalogue is refused.</summary>
    internal SoundCatalog? SoundCatalogFor(string module)
    {
        if (_soundContent is { } cached && cached.Module == module) return cached.Catalog;
        ReleaseSoundContent();
        var plan = AreaContentRoot.Discover(module);
        ContentStack? stack = null; SoundCatalog? catalog = null; string detail;
        if (plan.Status != AreaContentRootStatus.Ready) detail = $"{plan.Status}: {plan.Detail}";
        else
        {
            var opened = ContentStack.OpenShared(plan.Plan!);
            if (opened.Status != ContentStackStatus.Ready) detail = $"stack {opened.Status}";
            else
            {
                stack = opened.Stack!;
                var result = SoundCatalog.Open(stack);
                catalog = result.Catalog;
                detail = result.Status == SoundCatalogStatus.Ready
                    ? $"{catalog!.Tables.Count} tables{(catalog.UserTable is null ? "" : " + user table")}, {catalog.SchemeIds.Count} schemes, {catalog.Issues.Count} issues"
                    : $"refused {result.Status}";
                if (catalog is null) { stack.Dispose(); stack = null; }
            }
        }
        GD.Print($"ARC-UI-040 sound catalogue {detail}");
        _soundContent = (module, stack, catalog, detail);
        return catalog;
    }

    private void ReleaseSoundContent()
    {
        _soundContent?.Stack?.Dispose();
        _soundContent = null;
        _soundWorld = null; _schemeCache.Clear(); _sectorSoundCache.Clear(); _ambientPayloads.Clear();
        ReleaseCueContent();
    }

    /// <summary>The original's non-positional effect (SN6: the plain play call uses volume 127 and the centre pan), scaled by
    /// the effects channel at start.</summary>
    internal (SfxResolution? Sfx, SoundPayload? Payload, ViewerAudioResult? Result) PlaySfx(int id)
    {
        if (_audio is null || _client.Arguments?.ModulePath is not { } module || SoundCatalogFor(module) is not { } catalog) return (null, null, null);
        var sfx = catalog.ResolveSfx(id);
        if (!sfx.Playable) return (sfx, null, null);
        var payload = catalog.OpenPayload(sfx.File!);
        var volume = AudioVolumeRules.StartVolume(AudioVolumeRules.MaxVolume, AudioVolumeRules.ChannelVolume(_audioVolumes, AudioChannel.Effects));
        return (sfx, payload, _audio.Play(payload, AudioChannel.Effects, volume));
    }

    /// <summary>Plays a sound file of the slides (their music, a slide's voice) without a place, at its channel's volume; null without sound output or a catalogue.</summary>
    internal ViewerAudioResult? PlaySlideSound(string file, AudioChannel channel, bool loop = false) => _audio is not { } audio || AreaSoundCatalog() is not { } catalog ? null
        : audio.Play(catalog.OpenPayload(catalog.ResolveFile(file)), channel, AudioVolumeRules.ChannelVolume(_audioVolumes, channel), loop);

    internal void StopDeathSound(ref ViewerAudioHandle? handle)
    {
        if (handle is { } playing) _audio?.Stop(playing);
        handle = null;
    }

    /// <summary>Palette: plays the next of the original's interface sounds and reports what happened.</summary>
    internal void PaletteSoundTest()
    {
        _soundTestCursor = (_soundTestCursor + 1) % InterfaceSoundIds.Count;
        var id = InterfaceSoundIds[_soundTestCursor];
        var (sfx, payload, result) = PlaySfx(id);
        _audioNotice = _audio is null ? $"sound {id}: audio off" : sfx is null ? $"sound {id}: no catalogue ({_soundContent?.Detail ?? "no module"})"
            : !sfx.Playable ? $"sound {id}: {sfx.Status}{(sfx.File is { } f ? $" {f.Status}" : "")}"
            : payload!.Status != SoundPayloadStatus.Admitted ? $"sound {id}: {payload.Status}"
            : $"sound {id}: {result!.Value.Status}";
        GD.Print($"ARC-UI-040 sound test {_audioNotice}");
        _client.BindAudioPalette(); _client.RefreshReadyStatus();
    }

    internal string AudioSummary() => _audio is null ? "off"
        : $"{(_audio.Audible ? "device " + _audio.Driver : "no output device (" + _audio.Driver + ")")}; effects {_audioVolumes.Effects}, voice {_audioVolumes.Voice}, music {_audioVolumes.Music} ({_audioOrigin})"
          + (_soundContent is { } content ? $"; catalogue {content.Detail}" : "") + (_audioNotice is null ? "" : "; " + _audioNotice);

    internal string AudioStatus() => (_audioNotice is null ? "" : $" | sound: {_audioNotice}") + CueStatus() + VoiceStatus();

    internal void TickAudio()
    {
        _audio?.Tick();
        // ARC-RENDER-1170: nothing starts under a movie.
        if (!_client.MovieCovering) TickMenuMusic();
        // ARC-UI-026: under the death screen the scene's sounds stand still (only the slides' music and voice play).
        if (_scene.Mode == TerrainViewerMode.Area && !_client.HeroDeathCovering && !_client.MovieCovering) { if (_menuMusic is null) TickSceneSound(); TickPositionalSound(); TickDialogVoice(); TickScriptSounds(); TickInterfaceSounds(); }
    }

    internal void DisposeAudio()
    {
        _client.AbortMovies();
        _audio?.Dispose(); _audio = null;
        ReleaseSoundContent();
    }
}
