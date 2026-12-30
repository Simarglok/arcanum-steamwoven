using Arcanum.Presentation;
using Arcanum.Session.Launcher;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>What a run that may look for a newer build looks with: the running build, its place, the user folder (where the last exchange left its answer) and the look itself. (ARC-DEV-6399, ARC-DEV-6423)</summary>
internal sealed record LauncherUpdateHost(ViewerBuildInfo Running, LauncherUpdatePlace Place, string UserFolder, Func<CancellationToken, Task<LauncherUpdateLook>> Look)
{
    /// <summary>The self-test's stand-in for the download and the unpacking.</summary>
    internal Func<CancellationToken, Task<(LauncherUpdateStatus, string?)>>? PrepareForSelfTest { get; init; }

    /// <summary>The host of a player's package; null for a source run, an automated run, a candidate and a profiling package, which are never
    /// exchanged and never ask.</summary>
    public static LauncherUpdateHost? Player()
    {
        var players = OS.HasFeature("steamwoven_package") && ViewerBuild.Current.IsPackage && !ViewerAutomatedStorage.Automated
                      && !ProjectSettings.GetSetting("arcanum/candidate", false).AsBool()
                      && ProjectSettings.GetSettingWithOverride("application/config/name").AsString() == LauncherUpdateExchange.Product;
        var place = LauncherUpdateExchange.Locate(players, OS.GetExecutablePath());
        return place.Status == LauncherUpdatePlaceStatus.NoPackage ? null : new(ViewerBuild.Current, place, OS.GetUserDataDir(), LookAsync);
    }

    private static async Task<LauncherUpdateLook> LookAsync(CancellationToken cancel)
    {
        using var source = new LauncherUpdateSource();
        return await source.LookAsync(cancel).ConfigureAwait(false);
    }

    public LauncherFoundUpdate? After(LauncherFoundUpdate? before, LauncherUpdateLook look) => LauncherFoundUpdate.After(before, look, Place.System, Running.Commit, Running.Time);

    /// <summary>Writes <paramref name="found"/> to the settings file when it differs from what lies there; the file is read again, so nothing else in it changes.</summary>
    public static void Remember(string? settings, LauncherFoundUpdate? found)
    {
        if (settings is null || LauncherSettingsFile.Load(settings).Settings is var stored && stored.FoundUpdate == found) return;
        var saved = LauncherSettingsFile.Save(settings, stored with { FoundUpdate = found });
        GD.Print($"ARC-DEV-6423 found update={found?.Build.Tag ?? "none"} answered={found?.Answered ?? false} save={saved}");
    }
}
