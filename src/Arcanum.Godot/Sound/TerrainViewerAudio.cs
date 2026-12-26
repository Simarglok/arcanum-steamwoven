using Arcanum.Data.Audio;
using Arcanum.Data.Content;
using Arcanum.Presentation.Audio;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// The sound of the client: its output, the three original channel volumes and the original's sound catalogue for the area's module, opened once per module archive through the content root of the scripts (docs/audio/viewer-audio.md).
// The other TerrainViewer*.cs files of this folder and Dialog/TerrainViewerDialogVoice.cs belong to it. They share their state, which nothing else in the game writes (smoke stages do), and read what runs now from ViewerScene.
public partial class TerrainViewerApp
{
    /// <summary>The original's fixed interface sound ids (docs/research/audio-evidence.md SN31), in the order the test plays.</summary>
    internal static IReadOnlyList<int> InterfaceSoundIds { get; } = Array.AsReadOnly(new[] { 3008, 3009, 3010, 3011, 3002, 3003, 3004, 3005, 3006, 3007, 3027, 3028 });
    private protected ViewerAudioBackend? _audio;
    private AudioVolumesStore? _audioStore;
    private protected AudioVolumes _audioVolumes = AudioVolumes.Defaults;
    private string _audioOrigin = "default";
    private protected (string Module, ContentStack? Stack, SoundCatalog? Catalog, string Detail)? _soundContent;
    private string? _audioNotice;
    private int _soundTestCursor = -1;

    private void ConfigureAudio()
    {
        _audioStore = new AudioVolumesStore(AutomatedVisualRun);
        _audioVolumes = _audioStore.Load();
        _audioOrigin = !_audioStore.Persistent ? "default (automated run)" : _audioStore.HasSaved ? "saved setting" : "default (nothing saved yet)";
        _audio = ViewerAudioBackend.Create(this);
        MuteAutomatedRun();
        GD.Print($"ARC-UI-040 audio driver={_audio.Driver} audible={_audio.Audible} volumes={_audioVolumes.Effects}/{_audioVolumes.Voice}/{_audioVolumes.Music} from={_audioOrigin}");
    }

    /// <summary>ARC-DEV-403: an automated run (smoke, self-test) plays into a muted Master bus, so the owner does not hear the
    /// tests all day; the sounds still start and play, so the audio checks hold (the driver stays the real one, not Dummy).
    /// ARC_SMOKE_SOUND=1 (`./arcanum smoke ... --env ARC_SMOKE_SOUND=1`) lets a smoke be heard. ARC-DEV-2279: a soak run (ARC_SOAK_LOG) is automated too and muted the same way.</summary>
    private void MuteAutomatedRun() { if (AutomatedVisualRun || _soak is not null) MuteMasterForTests(); }

    /// <summary>The mute itself, also for the self-test's own audio stage (it makes its own backend and plays real tones).</summary>
    internal static void MuteMasterForTests()
    {
        if (System.Environment.GetEnvironmentVariable("ARC_SMOKE_SOUND") == "1") return;
        AudioServer.SetBusMute(0, true);
        GD.Print("ARC-DEV-403 automated run: Master bus muted (ARC_SMOKE_SOUND=1 unmutes)");
    }

    /// <summary>The sound catalogue of the module archive the area was read from, opened once and kept; null with a detail
    /// when the module is not in a game folder or the catalogue is refused.</summary>
    private protected SoundCatalog? SoundCatalogFor(string module)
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
    private protected (SfxResolution? Sfx, SoundPayload? Payload, ViewerAudioResult? Result) PlaySfx(int id)
    {
        if (_audio is null || _arguments?.ModulePath is not { } module || SoundCatalogFor(module) is not { } catalog) return (null, null, null);
        var sfx = catalog.ResolveSfx(id);
        if (!sfx.Playable) return (sfx, null, null);
        var payload = catalog.OpenPayload(sfx.File!);
        var volume = AudioVolumeRules.StartVolume(AudioVolumeRules.MaxVolume, AudioVolumeRules.ChannelVolume(_audioVolumes, AudioChannel.Effects));
        return (sfx, payload, _audio.Play(payload, AudioChannel.Effects, volume));
    }

    /// <summary>Plays a sound file of the slides (their music, a slide's voice) without a place, at its channel's volume; null without sound output or a catalogue.</summary>
    private ViewerAudioResult? PlaySlideSound(string file, AudioChannel channel, bool loop = false) => _audio is not { } audio || AreaSoundCatalog() is not { } catalog ? null
        : audio.Play(catalog.OpenPayload(catalog.ResolveFile(file)), channel, AudioVolumeRules.ChannelVolume(_audioVolumes, channel), loop);

    private protected void StopDeathSound(ref ViewerAudioHandle? handle)
    {
        if (handle is { } playing) _audio?.Stop(playing);
        handle = null;
    }

    /// <summary>Palette: plays the next of the original's interface sounds and reports what happened.</summary>
    private void PaletteSoundTest()
    {
        _soundTestCursor = (_soundTestCursor + 1) % InterfaceSoundIds.Count;
        var id = InterfaceSoundIds[_soundTestCursor];
        var (sfx, payload, result) = PlaySfx(id);
        _audioNotice = _audio is null ? $"sound {id}: audio off" : sfx is null ? $"sound {id}: no catalogue ({_soundContent?.Detail ?? "no module"})"
            : !sfx.Playable ? $"sound {id}: {sfx.Status}{(sfx.File is { } f ? $" {f.Status}" : "")}"
            : payload!.Status != SoundPayloadStatus.Admitted ? $"sound {id}: {payload.Status}"
            : $"sound {id}: {result!.Value.Status}";
        GD.Print($"ARC-UI-040 sound test {_audioNotice}");
        BindAudioPalette(); RefreshReadyStatus();
    }

    private string AudioSummary() => _audio is null ? "off"
        : $"{(_audio.Audible ? "device " + _audio.Driver : "no output device (" + _audio.Driver + ")")}; effects {_audioVolumes.Effects}, voice {_audioVolumes.Voice}, music {_audioVolumes.Music} ({_audioOrigin})"
          + (_soundContent is { } content ? $"; catalogue {content.Detail}" : "") + (_audioNotice is null ? "" : "; " + _audioNotice);

    private string AudioStatus() => (_audioNotice is null ? "" : $" | sound: {_audioNotice}") + CueStatus() + VoiceStatus();

    private void TickAudio()
    {
        _audio?.Tick();
        // ARC-RENDER-1170: nothing starts under a movie.
        if (!MovieCovering) TickMenuMusic();
        // ARC-UI-026: under the death screen the scene's sounds stand still (only the slides' music and voice play).
        if (_scene.Mode == TerrainViewerMode.Area && !HeroDeathCovering && !MovieCovering) { if (_menuMusic is null) TickSceneSound(); TickPositionalSound(); TickDialogVoice(); TickScriptSounds(); TickInterfaceSounds(); }
    }

    private void DisposeAudio()
    {
        AbortMovies();
        _audio?.Dispose(); _audio = null;
        ReleaseSoundContent();
    }
}
