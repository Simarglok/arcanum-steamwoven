using Arcanum.Input;
using Arcanum.Data.Hd;
using Arcanum.Presentation;
using Arcanum.Presentation.Audio;
using Arcanum.Presentation.Display;
using Arcanum.Session;
using Arcanum.Session.Settings;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-UI-013: the options window (the original's window 6, ledger OP1–OP8), opened by Options in the main menu and in both in-play
// windows. Each change applies at once, as the original's setters do: the difficulty goes to the session (its skill and experience
// readers), the default combat mode is the turn-based setting Space also toggles (a hero in combat mode starts or ends a round),
// auto attack is the real-time attack repeat's setting, Always Run and the three volumes are the palette's. They are user
// preferences, saved at once in the viewer's preference files (the original writes arcanum.cfg when the game exits) and never in a
// save; Always Run and the volumes keep their own files. ARC-UI-014: the window's Rules line switches the session between the two
// built-in rule modes (owner decision D8); every session the viewer then makes, loads or brings takes the chosen mode. The mode is
// stored in the launcher's settings file (ARC-DEV-046's store), which the launcher screen also writes; each ordinary run starts in it.
public partial class TerrainViewerApp
{
    private protected GameSettingsStore? _gameSettingsStore;
    private protected AreaGameSettings _gameSettings = AreaGameSettings.Defaults;
    private string _gameSettingsOrigin = "default";
    private AreaOptionsTexts? _optionsTexts;
    private protected RuleMode _ruleMode { get => _scene.RuleMode; set => _scene.ChosenRules = _scene.ChosenRules.With(value); }

    private protected void ConfigureGameSettings()
    {
        _gameSettingsStore = new GameSettingsStore(AutomatedVisualRun);
        _gameSettings = _gameSettingsStore.Load();
        _gameSettingsOrigin = !_gameSettingsStore.Persistent ? "default (automated run)" : _gameSettingsStore.HasSaved ? "saved setting" : "default (nothing saved yet)";
        _turnBasedSetting = _gameSettings.TurnBased;
        // ARC-UI-014: the rule mode of the launcher settings (read once a run; a start through the launcher has its Play's).
        LauncherSettingsRead();
        _scene.ChosenRules = GameRules.For(_launcherSettings.Rules).With(_launcherSettings.RuleOptions);
        GD.Print($"ARC-UI-014 rules {RuleModeNames.Name(_ruleMode)} options=[{_scene.ChosenRules.Options}] from {(LauncherSettingsPath() is null ? "default (automated run)" : "launcher settings")}");
        ConfigureControllers(); // ARC-GPAD-1374: the controller scheme choice of the same file
        ApplyDisplayOptions(); // ARC-UI-1737: the brightness and the violence filter apply at the start
        GD.Print($"ARC-UI-013 game settings difficulty={_gameSettings.Difficulty} turnBased={_gameSettings.TurnBased} fastTurnBased={_gameSettings.FastTurnBased} autoAttack={_gameSettings.AutoAttack} floats={_gameSettings.Floats} floatSpeed={_gameSettings.FloatSpeed} hdInterface={_gameSettings.HdInterface} hdPack={HdPackSourceResolver.ModeName(_gameSettings.HdPackSource)} hdPackPath={(_gameSettings.HdPackPath is null ? "none" : "set")} controls={_gameSettings.Control} prompts={_gameSettings.Prompts} from={_gameSettingsOrigin}");
    }

    /// <summary>The values the options window shows: the host's settings as they are now.</summary>
    private AreaGameOptions CurrentGameOptions() => new(_gameSettings.Difficulty, AreaGameSettings.CombatMode(_turnBasedSetting, _gameSettings.FastTurnBased), _gameSettings.AutoAttack, _alwaysRunOption,
        _audioVolumes.Effects, _audioVolumes.Voice, _audioVolumes.Music, _ruleMode, _gameSettings.Floats, _gameSettings.FloatSpeed,
        EvidenceRecording, EvidenceRecording ? _evidenceTask : 0, _gameSettings.Controls, _gameSettings.CombatTaunts, _gameSettings.ViolenceFilter, _gameSettings.Brightness, _gameSettings.AutoSwitchWeapons, _gameSettings.FollowerSkills, _gameSettings.TextDuration);

    private protected AreaBrightnessLayer? _brightnessLayer;

    /// <summary>ARC-UI-1737: the brightness layer shows the saved value (created at the first non-zero value, hidden at 0) and the AI host reads the saved violence filter.</summary>
    private protected void ApplyDisplayOptions()
    {
        if (_brightnessLayer is null && _gameSettings.Brightness > 0) { _brightnessLayer = new AreaBrightnessLayer(); AddChild(_brightnessLayer); }
        _brightnessLayer?.Apply(_gameSettings.Brightness);
        if (_aiHost is { } host) host.ViolenceFilter = _gameSettings.ViolenceFilter;
    }

    /// <summary>The options texts, read once a run (the game's files, or the project's with the reason).</summary>
    private AreaOptionsTexts OptionsTexts()
    {
        if (_optionsTexts is { } read) return read;
        var module = (_arguments ?? _launchArguments)?.ModulePath;
        var texts = SelfTestBootstrap || module is null ? AreaOptionsTexts.Project(module is null ? "no module" : "self-test: no game folder") : AreaOptionsTexts.Load(module);
        GD.Print($"ARC-UI-013 options texts fromGame={texts.FromGame} detail={texts.Detail}");
        return _optionsTexts = texts;
    }

    /// <summary>Before the menu renders the options window: its texts and the values the host has now.</summary>
    private void BindOptionsWindow()
    {
        if (_mainMenu is not { Window: AreaMenuWindow.Options } menu) return;
        menu.OptionsTexts = OptionsTexts();
        menu.SetOptions(CurrentGameOptions());
    }

    /// <summary>Applies a change the options window asked for; null when it took effect, else why the setting stayed.</summary>
    private protected string? ApplyOptionChange(AreaOption option, int value)
    {
        var plan = AreaOptionChange.Plan(_gameSettings, option, value);
        var refused = plan.Refusal;
        switch (plan.Route)
        {
            case AreaOptionRoute.Settings: SaveGameSettings(plan.Settings!); break;
            case AreaOptionRoute.Difficulty:
                SaveGameSettings(plan.Settings!);
                if (_areaSession is { } session) ApplySessionSettings(session);
                break;
            case AreaOptionRoute.CombatMode:
                var turnBased = value >= 1; // ARC-COMBAT-5427: 1 turn-based, 2 fast turn-based
                // The original's setter runs the turn-based switch (OP5): with a hero it is Space's toggle; with none (the main menu over
                // a scene without a hero) the setting changes alone.
                if (turnBased != _turnBasedSetting)
                {
                    if (_areaSession?.QueryHero() is not null && _combatHost is not null && _worldActor.Session is AreaGridSession) HeroCombat.ToggleTurnBased();
                    else _turnBasedSetting = turnBased;
                }
                if (_turnBasedSetting != turnBased) refused = _turnBasedNotice;
                else SaveGameSettings(_gameSettings.ChooseCombatMode(value));
                break;
            case AreaOptionRoute.AlwaysRun: SetAlwaysRun(value == 1); break;
            case AreaOptionRoute.Volume:
                PaletteVolumeChanged(option switch { AreaOption.Effects => AudioChannel.Effects, AreaOption.Voice => AudioChannel.Voice, _ => AudioChannel.Music }, value);
                break;
            case AreaOptionRoute.Rules:
                // The contract's safety rules make a switch in play safe: the next decision of every domain follows it, nothing is converted
                // and nothing is saved (docs/world/rule-modes.md).
                _ruleMode = (RuleMode)value;
                SaveLauncherRules();
                if (_areaSession is { } ruled) ApplySessionSettings(ruled);
                break;
            // ARC-GPAD-1376: the controller test's evidence log and its task marker; this run only, never saved (a chosen task starts the log first).
            case AreaOptionRoute.EvidenceLog: refused = SetEvidenceLog(value > 0) ?? SetEvidenceTask(Math.Max(0, value - 1)); break;
        }
        GD.Print($"ARC-UI-013 option {option}={value} {(refused is null ? "applied" : "refused: " + refused)}");
        return refused;
    }

    /// <summary>A new game begins: which fight it starts with, by the device in hand (<see cref="AreaGameSettings.ForNewGame"/>).</summary>
    private void ChooseNewGameCombat()
    {
        if (_gameSettings.ForNewGame(Controllers.Device == ActiveDevice.Pad) is var mode && mode != _gameSettings) { _turnBasedSetting = mode.TurnBased; SaveGameSettings(mode); }
    }

    /// <summary>What the next start will read for the saved HD pack source (the launcher screen's note, ARC-UI-143).</summary>
    private string HdPackSourceText()
    {
        // An automated run reads no pack folder (ARC-DEV-032); an ordinary run stats every pack file once, no frame is read.
        var text = AutomatedVisualRun
            ? $"HD pack source {HdPackSourceResolver.ModeName(_gameSettings.HdPackSource)}: pack folders are not searched in an automated run"
            : ResolveHdPack(_gameSettings.HdPackSource, _gameSettings.HdPackPath).Notice();
        if (!AutomatedVisualRun && !string.IsNullOrWhiteSpace(System.Environment.GetEnvironmentVariable("ARC_HD_PACK"))) text += " (this run's ARC_HD_PACK overrides it)";
        return text;
    }

    /// <summary>The settings a session takes from the player rather than from a save: the difficulty (its skill and experience readers,
    /// ARC-WORLD-030) and the rules with the player's options (ARC-UI-014). None is saved with it.</summary>
    private protected void ApplySessionSettings(GameSessionOwner session)
    {
        if (session.SelectDifficulty(_gameSettings.SessionDifficulty) == GameSessionDisposition.Rejected)
            GD.Print($"ARC-UI-013 difficulty {_gameSettings.SessionDifficulty} refused by the session");
        if (session.SelectRules(_scene.ChosenRules) == GameSessionDisposition.Changed)
            GD.Print($"ARC-UI-014 rules {session.Rules.Name} options=[{session.Rules.Options}]");
        // The options open over the map too.
        if (session.Rules.Interface.MapQuillUnreachable) _worldMapPanel?.LeaveQuill();
    }

    /// <summary>What the launcher's HD lines ask of the client. (ARC-UI-6534)</summary>
    private LauncherHdPort LauncherHdPort() => new(() => _gameSettings, SaveGameSettings, on =>
        {
            if (_gameSettingsStore is { } store) store.ChosenHd = on;
            SaveGameSettings(_gameSettings with { HdInterface = on });
        }, () => _gameSettingsStore is { Persistent: true } && _gameSettingsOrigin == "not saved", HdPackSourceText, LauncherHdPack, LauncherSettingsPath, () => _launcher?.Folder?.Inputs?.ModuleArchive, SteamwovenWorldScale, () => _launcher is not { Busy: false }, LauncherChange, AutomatedVisualRun);

    private HdPack? LauncherHdPack() => System.Environment.GetEnvironmentVariable("ARC_HD_PACK") is { Length: > 0 } named ? HdPack.Open(named).Pack
        : AutomatedVisualRun ? null : ResolveHdPack(_gameSettings.HdPackSource, _gameSettings.HdPackPath).Chosen?.Result.Pack;

    /// <summary>The saved settings again, for the launcher screen; a run with no file keeps what it has.</summary>
    private void ReloadGameSettings()
    {
        _gameSettingsStore ??= new GameSettingsStore(AutomatedVisualRun);
        if (_gameSettingsStore.Persistent) _gameSettings = _gameSettingsStore.Load();
    }

    private protected void SaveGameSettings(AreaGameSettings settings)
    {
        if (settings == _gameSettings) return;
        _gameSettings = settings;
        ConfigureControllers(); // ARC-GPAD-1374: the prompts follow at once, no window is touched
        ApplyDisplayOptions();
        var saved = _gameSettingsStore?.Save(settings) == true;
        _gameSettingsOrigin = saved ? "saved setting" : _gameSettingsStore?.Persistent == true ? "not saved" : "this run only";
        GD.Print($"ARC-UI-013 game settings difficulty={settings.Difficulty} turnBased={settings.TurnBased} fastTurnBased={settings.FastTurnBased} autoAttack={settings.AutoAttack} floats={settings.Floats} floatSpeed={settings.FloatSpeed} hdInterface={settings.HdInterface} hdPack={HdPackSourceResolver.ModeName(settings.HdPackSource)} hdPackPath={(settings.HdPackPath is null ? "none" : "set")} controls={settings.Control} prompts={settings.Prompts} saved={saved}");
    }
}

/// <summary>The settings of <see cref="AreaGameSettings"/> (ARC-UI-013): the lines of the one settings file (ARC-UI-1130,
/// <see cref="ViewerSettingsConfig"/>, once <c>user://game_settings_v1.json</c>); a missing line reads as the original's default. The store's test
/// variable <c>GAME_SETTINGS_TEST_PATH</c> names a settings file for tests; an automated run without it has no file at all.</summary>
public sealed class GameSettingsStore
{
    public const string TestVariable = "GAME_SETTINGS_TEST_PATH";
    private readonly string? _path;

    public GameSettingsStore(bool automated) => _path = ViewerSettingsFile.Choose(TestVariable, automated);

    public bool Persistent => _path is not null;
    public bool HasSaved => _path is not null && ViewerSettingsConfig.HasGame(ArcanumConfig.Read(_path));

    /// <summary>The HD value of the launcher, the only one the file gets: the switch in the game is for its run alone. (ARC-UI-6534)</summary>
    public bool ChosenHd { get; set; }

    public AreaGameSettings Load()
    {
        var settings = _path is null ? AreaGameSettings.Defaults : ViewerSettingsConfig.ReadGame(ArcanumConfig.Read(_path));
        ChosenHd = settings.HdInterface;
        return settings;
    }

    public bool Save(AreaGameSettings settings) => _path is not null && ArcanumConfig.Save(_path, ViewerSettingsConfig.GameChanges(settings with { HdInterface = ChosenHd })) == ArcanumConfigSaveStatus.Saved;
}
