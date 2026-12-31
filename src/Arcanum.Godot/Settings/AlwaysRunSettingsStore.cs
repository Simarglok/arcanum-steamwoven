using Arcanum.Presentation;
using Arcanum.Session.Settings;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>The Always Run option (ARC-WORLD-020): the original's <c>always run</c> line (0 or 1, default 0) of the one settings file
/// (ARC-UI-1130, <see cref="ViewerSettingsConfig"/>, once <c>user://always_run_v1.json</c>). <c>ALWAYS_RUN_TEST_PATH</c> names a settings file
/// for tests; an automated run without it has no file at all.</summary>
public sealed class AlwaysRunSettingsStore
{
    public const string TestVariable = "ALWAYS_RUN_TEST_PATH";
    private readonly string? _path;

    public AlwaysRunSettingsStore(bool automated) => _path = ViewerSettingsFile.Choose(TestVariable, automated);

    public bool Persistent => _path is not null;

    public bool Load() => _path is not null && ViewerSettingsConfig.ReadAlwaysRun(ArcanumConfig.Read(_path));

    public bool Save(bool value) => _path is not null && ArcanumConfig.Save(_path, ViewerSettingsConfig.AlwaysRunChanges(value)) == ArcanumConfigSaveStatus.Saved;
}
