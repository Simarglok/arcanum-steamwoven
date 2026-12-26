using Arcanum.Data.Area;
using Arcanum.Data.Audio;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Presentation;
using Arcanum.Presentation.Audio;
using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Sound;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

// The client's side of the sound: what ViewerSound asks back, and the old names, which only pass on to it. New code of the sound goes into ViewerSound.
public partial class TerrainViewerApp : ISoundPort
{
    ViewerAudioBackend ISoundPort.CreateAudioOutput() => ViewerAudioBackend.Create(this);
    bool ISoundPort.AutomatedVisualRun => AutomatedVisualRun;
    ViewerSoakSettings? ISoundPort.Soak => _soak;
    TerrainViewerArguments? ISoundPort.Arguments => _arguments;
    void ISoundPort.BindAudioPalette() => BindAudioPalette();
    void ISoundPort.RefreshReadyStatus() => RefreshReadyStatus();
    bool ISoundPort.HeroDeathCovering => HeroDeathCovering;
    bool ISoundPort.MovieCovering => MovieCovering;
    bool ISoundPort.MovieActive => _movieActive;
    void ISoundPort.AbortMovies() => AbortMovies();
    AreaMainMenu? ISoundPort.MainMenu => _mainMenu;
    TerrainCameraController? ISoundPort.Camera => _camera;
    (long X, long Y)? ISoundPort.ActorCell() => ActorCell();
    CellCoord? ISoundPort.HeroWorldCell() => HeroWorldCell();
    (long X, long Y) ISoundPort.LiveWorldCell(AreaObjectRecord row) => LiveWorldCell(row);
    AreaObjectRecord? ISoundPort.EntityRow(string entity) => EntityRow(entity);
    AreaCombatHost? ISoundPort.CombatHost => _combatHost;
    AreaAiHost? ISoundPort.AiHost => _aiHost;
    bool ISoundPort.ObserveStealthDraws => _observeStealthDraws;
    (AreaSnapshot Snapshot, GameSessionOwner Session, Arcanum.Data.Scripts.ScriptContent? Content, AreaInventoryHost? Inventory, AreaUseScriptHost Host)? ISoundPort.UseScriptHost => _useScriptHost;
    bool ISoundPort.ConversationOpen => ConversationOpen;
    AreaConversationHost? ISoundPort.ConversationHost => _conversationHost;
    AreaConversationPanel? ISoundPort.ConversationPanel => _conversationPanel;
    AreaConversationStart? ISoundPort.VoiceStart => _voiceStart;
    Func<AreaSpeaker, (long X, long Y)>? ISoundPort.SpeakerCell => SpeakerCell;

    // The output, the volumes and the catalogue.
    internal static IReadOnlyList<int> InterfaceSoundIds => ViewerSound.InterfaceSoundIds;
    private protected ViewerAudioBackend? _audio => _sound._audio;
    private protected AudioVolumes _audioVolumes { get => _sound._audioVolumes; set => _sound._audioVolumes = value; }
    private protected (string Module, ContentStack? Stack, SoundCatalog? Catalog, string Detail)? _soundContent => _sound._soundContent;
    private void ConfigureAudio() => _sound.ConfigureAudio();
    internal static void MuteMasterForTests() => ViewerSound.MuteMasterForTests();
    private void TickAudio() => _sound.TickAudio();
    private void DisposeAudio() => _sound.DisposeAudio();
    private protected SoundCatalog? SoundCatalogFor(string module) => _sound.SoundCatalogFor(module);
    private protected SoundCatalog? AreaSoundCatalog() => _sound.AreaSoundCatalog();
    private protected (SfxResolution? Sfx, SoundPayload? Payload, ViewerAudioResult? Result) PlaySfx(int id) => _sound.PlaySfx(id);
    private ViewerAudioResult? PlaySlideSound(string file, AudioChannel channel, bool loop = false) => _sound.PlaySlideSound(file, channel, loop);
    private protected void StopDeathSound(ref ViewerAudioHandle? handle) => _sound.StopDeathSound(ref handle);
    private void PaletteSoundTest() => _sound.PaletteSoundTest();
    private protected void PaletteVolumeChanged(AudioChannel channel, int setting) => _sound.PaletteVolumeChanged(channel, setting);
    private string AudioSummary() => _sound.AudioSummary();
    private string AudioStatus() => _sound.AudioStatus();
    private string SchemeStatus() => _sound.SchemeStatus();

    // Sounds with a place.
    private protected SoundPoint? _soundListener => _sound._soundListener;
    private protected (string Module, ContentPrototypes? Prototypes, TileSoundTable? Tiles, string Detail)? _cueContent => _sound._cueContent;
    private protected Dictionary<string, int> _cuePlays => _sound._cuePlays;
    private protected string? _cueNotice => _sound._cueNotice;
    private protected Dictionary<(int Map, string Entity), long?> _dyingBarked => _sound._dyingBarked;
    private protected (ContentPrototypes? Prototypes, TileSoundTable? Tiles) CueContent() => _sound.CueContent();
    private void ForgetSceneTiles() => _sound.ForgetSceneTiles();
    private protected static PositionalProfile Positional(SoundPositionalProfile profile) => ViewerSound.Positional(profile);
    private ObjectSoundFields? PrototypeSounds(int prototype) => _sound.PrototypeSounds(prototype);
    private ObjectSoundFields? EntitySounds(string entity, string? holder = null) => _sound.EntitySounds(entity, holder);
    private protected int? TileSoundAt(long x, long y) => _sound.TileSoundAt(x, y);
    private protected void MoveSoundListener(SoundPoint listener, SoundCatalog catalog) => _sound.MoveSoundListener(listener, catalog);
    private protected (int Id, ViewerAudioResult? Result) PlayCueAt(SoundCue cue, long x, long y, PositionalSize size, string kind, bool loop = false) => _sound.PlayCueAt(cue, x, y, size, kind, loop);
    private protected (int Id, ViewerAudioResult? Result)? PlayHeroFootstep(AreaGridSession grid) => _sound.PlayHeroFootstep(grid);
    private void PlayPickupSound(string item) => _sound.PlayPickupSound(item);
    private void PlayAttackStartSounds(int? attackSoundRoll) => _sound.PlayAttackStartSounds(attackSoundRoll);
    private void PlayAmmunitionRefusalSound(ObjectSoundFields? weapon, long x, long y) => _sound.PlayAmmunitionRefusalSound(weapon, x, y);
    private void PlayHeroAmmunitionRefusalSound(AttackRefusal? refusal) => _sound.PlayHeroAmmunitionRefusalSound(refusal);
    private void PlayNpcAmmunitionRefusalSound(string npc, AttackRefusal? refusal) => _sound.PlayNpcAmmunitionRefusalSound(npc, refusal);
    private void PlayStrikeSounds(string? attacker, AreaStrikeWeapon? weapon, AreaObjectRecord? target, string targetEntity, AttackResolution? resolution, bool flies) => _sound.PlayStrikeSounds(attacker, weapon, target, targetEntity, resolution, flies);
    private void PlayObjectStrikeSounds(string? attacker, AreaStrikeWeapon? weapon, AreaObjectRecord struck, SessionObjectAttackResult result) => _sound.PlayObjectStrikeSounds(attacker, weapon, struck, result);
    private void ForgetDyingBarks() => _sound.ForgetDyingBarks();
    private void PlayDyingBark(string entity, AreaObjectRecord row, int animation, long? deathMs) => _sound.PlayDyingBark(entity, row, animation, deathMs);

    private protected Dictionary<AreaObjectKey, (ActorDiagnosticAction Action, int Frame)> _gaitFrames => _sound._gaitFrames;
    private protected Dictionary<AreaObjectKey, int> _npcFootstepsOf => _sound._npcFootstepsOf;
    private protected Dictionary<AreaObjectKey, (CellCoord Cell, int Id)> _npcFootstepAt => _sound._npcFootstepAt;
    private protected int _sceneryLoopStarts => _sound._sceneryLoopStarts;
    private protected int _sceneryLoopStops => _sound._sceneryLoopStops;
    private protected int _npcFootsteps => _sound._npcFootsteps;
    private protected int _npcBarks => _sound._npcBarks;
    private protected int _breakSounds => _sound._breakSounds;
    private protected int _dropSounds => _sound._dropSounds;
    private void TickSceneryLoopSounds(AreaSceneryHost host) => _sound.TickSceneryLoopSounds(host);
    private void StopSceneryVoices() => _sound.StopSceneryVoices();
    private void PlayObjectBreakSounds(AreaObjectRecord row, SessionObjectHostSteps steps) => _sound.PlayObjectBreakSounds(row, steps);
    private void NoteGaitFrame(AreaObjectKey key, AreaObjectRecord row, ActorDiagnosticAction action, int frame, CellCoord cell) => _sound.NoteGaitFrame(key, row, action, frame, cell);
    private static CellCoord WorldCellCoord(AreaGridSession grid) => ViewerSound.WorldCellCoord(grid);
    private AreaAiNpc? NpcOf(AreaAiHost host, string entity) => _sound.NpcOf(host, entity);
    private int? AiAlertedSound(string entity) => _sound.AiAlertedSound(entity);
    private void PlayNpcFidgetBark(AreaAiHost host, string entity) => _sound.PlayNpcFidgetBark(host, entity);
    private void PlayHeroFidgetSound() => _sound.PlayHeroFidgetSound();
    private void PlayNpcAttackStartSounds(AreaAiHost host, string entity, bool bark) => _sound.PlayNpcAttackStartSounds(host, entity, bark);
    private void PlayNpcSoundId(AreaAiHost host, string entity, int? id, string kind) => _sound.PlayNpcSoundId(host, entity, id, kind);
    private SoundItem? DropSoundFacts(string item) => _sound.DropSoundFacts(item);
    private void PlayDroppedItemSound(SoundItem? sounding) => _sound.PlayDroppedItemSound(sounding);

    // Music and ambient sound of the map and of the main menu.
    private protected SchemePlayer? _schemePlayer => _sound._schemePlayer;
    private protected Dictionary<long, ViewerAudioHandle> _schemeVoices => _sound._schemeVoices;
    private protected ViewerAudioHandle? _combatStinger => _sound._combatStinger;
    private protected ViewerAudioHandle? _combatLoop => _sound._combatLoop;
    private protected IAudioRandom _audioRandom { get => _sound._audioRandom; set => _sound._audioRandom = value; }
    private protected int _ambientStarts { get => _sound._ambientStarts; set => _sound._ambientStarts = value; }
    private protected ViewerSound.MenuMusicState? _menuMusic => _sound._menuMusic;
    private protected bool WrapReversedWindows => _sound.WrapReversedWindows;
    private protected (WorldCatalog? World, MapList? Maps) SoundWorld() => _sound.SoundWorld();
    private protected SessionMapSound? MapSoundDefault(int catalogueMap) => _sound.MapSoundDefault(catalogueMap);
    private SessionMapSound? MapSoundDefault(ActorPlacement actor) => _sound.MapSoundDefault(actor);
    private void EnterAreaMapSound(int catalogueMap) => _sound.EnterAreaMapSound(catalogueMap);
    private void RebindAreaSound() => _sound.RebindAreaSound();
    private void RetireAreaSound() => _sound.RetireAreaSound();
    private void KeepAreaSoundAcrossWindowMove() => _sound.KeepAreaSoundAcrossWindowMove();
    private protected void StopSceneSound() => _sound.StopSceneSound();
    private void SilenceForMovie() => _sound.SilenceForMovie();
    private protected (int Map, long Sector)? CurrentSoundSector() => _sound.CurrentSoundSector();
    private protected SectorSoundRecord? SectorSound((int Map, long Sector) key) => _sound.SectorSound(key);
    private protected SchemeSounds? SchemeContent(int id) => _sound.SchemeContent(id);
    private protected void TickSceneSound() => _sound.TickSceneSound();
    private protected void Execute(SchemeCommand command, SoundCatalog catalog, Dictionary<long, ViewerAudioHandle> voices, int hour, GameSessionOwner? session) => _sound.Execute(command, catalog, voices, hour, session);
    private void StartMenuMusic() => _sound.StartMenuMusic();
    private void StopMenuMusic() => _sound.StopMenuMusic();

    // The windows, the scripts, the eye candy and the voices of a dialog.
    public const int BookOpenSound = ViewerSound.BookOpenSound, BookCloseSound = ViewerSound.BookCloseSound, BookPageSound = ViewerSound.BookPageSound, BookSwitchSound = ViewerSound.BookSwitchSound,
        LevelUpSound = ViewerSound.LevelUpSound, QuestCompleteSound = ViewerSound.QuestCompleteSound;
    private protected int _interfaceSoundsPlayed => _sound._interfaceSoundsPlayed;
    private protected int _scriptSoundsPlayed => _sound._scriptSoundsPlayed;
    private protected Dictionary<(GoalHandle Run, int Entry), ViewerAudioHandle?> _eyeCandyVoices => _sound._eyeCandyVoices;
    private protected List<(string Owner, int Entry, int Sound, bool Loop)> _eyeCandySoundsForSelfTest => _sound._eyeCandySoundsForSelfTest;
    private protected ViewerAudioHandle? _voiceHandle => _sound._voiceHandle;
    private protected string? _voiceNotice => _sound._voiceNotice;
    private protected int _voicesPlayed => _sound._voicesPlayed;
    private protected bool PlayInterfaceSound(int id, string what) => _sound.PlayInterfaceSound(id, what);
    private void PlayTakenItemSound(string item) => _sound.PlayTakenItemSound(item);
    private void TickScriptSounds() => _sound.TickScriptSounds();
    private protected (long X, long Y)? PositionInDialog(Arcanum.World.AreaScriptHost scripts, ScrObjectRef target) => _sound.PositionInDialog(scripts, target);
    private protected void PlayScriptSound(ScrSound sound, Func<ScrObjectRef, (long X, long Y)?> where) => _sound.PlayScriptSound(sound, where);
    private bool EyeCandySoundKnown(int id) => _sound.EyeCandySoundKnown(id);
    private void ProcessEyeCandySounds() => _sound.ProcessEyeCandySounds();
    private void PlaySpellMissileSound(int sound, CellCoord at) => _sound.PlaySpellMissileSound(sound, at);
    private protected void TickDialogVoice() => _sound.TickDialogVoice();
    private void VoiceFinalLine(DialogConversation conversation) => _sound.VoiceFinalLine(conversation);
    private void ReleaseDialogVoice() => _sound.ReleaseDialogVoice();
    private protected void ExecuteVoice(DialogVoiceCommand command, SpeechGender? listenerGender = null) => _sound.ExecuteVoice(command, listenerGender);
}
