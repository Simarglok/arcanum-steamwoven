using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Session.Settings;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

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
