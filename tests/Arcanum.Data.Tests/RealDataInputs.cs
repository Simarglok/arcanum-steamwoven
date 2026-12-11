namespace Arcanum.Data.Tests;

/// <summary>
/// Explicit local inputs of the opt-in Data real-data tests (ARC-DATA-4367). An explicit environment variable wins;
/// without one the input is the pinned installed file under <c>DAT_ROOT</c> (the same roles as <c>GAME_ROLES</c> in
/// <c>tools/local_dev/launch.py</c>). The tests still check each input's pinned size and SHA-256, and a missing
/// input fails, never skips.
/// </summary>
internal static class RealDataInputs
{
    public const string Module = "modules/Arcanum.dat";
    public const string ActorResource = "arcanum1.dat";
    public const string TerrainResource = "arcanum2.dat";
    public const string Prototypes = "data/proto";
    public const string AreaMobile = "modules/Arcanum/maps/qrmvs-420-1zjcnpgn";

    private static readonly Dictionary<string, string> Defaults = new(StringComparer.Ordinal)
    {
        ["ARCANUM_TERRAIN_MODULE"] = Module, ["ARCANUM_TERRAIN_RESOURCE"] = TerrainResource,
        ["ARCANUM_STATIC_MODULE"] = Module, ["ARCANUM_STATIC_RESOURCE"] = TerrainResource, ["ARCANUM_STATIC_PROTOTYPES"] = Prototypes,
        ["ARC_AREA_MODULE"] = Module, ["ARC_AREA_RESOURCE1"] = ActorResource, ["ARC_AREA_RESOURCE2"] = TerrainResource,
        ["ARC_AREA_MOBILE"] = AreaMobile, ["ARC_AREA_PROTOTYPES"] = Prototypes,
    };

    /// <summary>The variable's value, else its pinned installed file under DAT_ROOT; a variable with no installed default (DAT_ROOT itself) is the environment only.</summary>
    public static string Required(string variable)
    {
        if (Defaults.TryGetValue(variable, out var relative)) return Required(variable, relative);
        var value = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrWhiteSpace(value)) Assert.Fail(variable + " is required for this opt-in check (missing inputs fail, not skip).");
        return value!;
    }

    /// <summary>The variable's value, else <c>DAT_ROOT</c>/<paramref name="relativeUnderDatRoot"/>; null when neither is set.</summary>
    public static string? TryResolve(string variable, string relativeUnderDatRoot)
    {
        var explicitPath = Environment.GetEnvironmentVariable(variable);
        if (!string.IsNullOrWhiteSpace(explicitPath)) return explicitPath;
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        return string.IsNullOrWhiteSpace(root) ? null : Path.Combine(root, relativeUnderDatRoot);
    }

    /// <summary>Like <see cref="TryResolve"/>, failing the test with <paramref name="variable"/> and DAT_ROOT named when neither is set.</summary>
    public static string Required(string variable, string relativeUnderDatRoot)
    {
        var path = TryResolve(variable, relativeUnderDatRoot);
        if (path is null) Assert.Fail($"{variable} or DAT_ROOT is required for this opt-in check (missing inputs fail, not skip).");
        return path!;
    }
}
