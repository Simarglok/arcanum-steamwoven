using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>Which files a bug report uses: the open owner check it names and the folders it is written into.</summary>
internal static class ViewerBugReportFiles
{
    /// <summary>The owner check the QA page has open (best effort: any problem is "none"); an automated run reads only
    /// the ARC_QA_ACTIVE_CHECK file. A check of a stale list, of a list that no longer has the step, or one already answered is "none".</summary>
    internal static string? ActiveCheck()
    {
        try
        {
            return OwnerQaFiles.CheckForReport(ActiveCheckFile(), DateTime.UtcNow);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }

    internal static string? ActiveCheckFile() => BugReportCheck.FindActiveFile(
        [BugReportLocation.LaunchFolder(OS.GetExecutablePath()), ProjectSettings.GlobalizePath("res://")],
        ViewerAutomatedStorage.Automated, System.Environment.GetEnvironmentVariable(BugReportCheck.FileVariable));

    internal static BugReportPlaces Places()
    {
        // An automated run never writes beside the game or into the player's folder.
        if (ViewerAutomatedStorage.Automated) return new(null, null, System.IO.Path.Combine(ViewerAutomatedStorage.Folder(), BugReportLocation.FolderName));
        return BugReportLocation.Places(OS.HasFeature("steamwoven_package"), OS.GetExecutablePath(),
            ProjectSettings.GlobalizePath("user://" + BugReportLocation.FolderName), OperatingSystem.IsLinux());
    }
}
