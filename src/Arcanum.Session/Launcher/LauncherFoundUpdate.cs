namespace Arcanum.Session.Launcher;

/// <summary>The newer build the last look found, kept in the launcher's settings so that the next start can open the launcher with it.
/// (ARC-DEV-6423)</summary>
/// <param name="Build">The build, with the package of this system only.</param>
/// <param name="Answered">The player saw the offer on the launcher screen and pressed Play or Quit there: it opens the launcher no more.</param>
public sealed record LauncherFoundUpdate(LauncherUpdateManifest Build, bool Answered)
{
    /// <summary>What is remembered after <paramref name="look"/>. A look without an answer changes nothing. An answer without a build newer than the
    /// running one (<paramref name="commit"/>, <paramref name="time"/>) clears the memory: the build was installed or withdrawn. Once the player answered,
    /// only a build newer than the one they saw opens the launcher again, so an older one left behind by a withdrawal does not.</summary>
    public static LauncherFoundUpdate? After(LauncherFoundUpdate? before, LauncherUpdateLook look, LauncherUpdateSystem system, string? commit, DateTimeOffset? time)
    {
        ArgumentNullException.ThrowIfNull(look);
        if (look.Status != LauncherUpdateStatus.Done) return before;
        if (look.Build is not { } build || build.For(system) is not { } package || !build.NewerThan(commit, time)) return null;
        return new(build with { Packages = [package] }, before is { Answered: true } && build.Time <= before.Build.Time);
    }

    /// <summary>Whether a start of the running build opens the launcher for this one.</summary>
    public bool Opens(string? commit, DateTimeOffset? time) => !Answered && Build.NewerThan(commit, time);
}
