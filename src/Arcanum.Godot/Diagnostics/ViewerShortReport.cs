using System.Globalization;
using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-7041: what this run tells the short text of a report (<see cref="BugReportShort"/>) about the device, the screen and the driver.</summary>
internal static class ViewerShortReport
{
    private const string Unknown = "not known to the game, please write it";

    internal static string Compose(IReadOnlyList<BugReportLine> log, Vector2 view) => BugReportShort.Compose(new(
        ViewerBuild.Current.Text, SystemText(), Device(), ScreenText(view),
        $"{RenderingServer.GetCurrentRenderingDriverName()} {RenderingServer.GetVideoAdapterApiVersion()}, {RenderingServer.GetCurrentRenderingMethod()}, {RenderingServer.GetVideoAdapterName()}",
        Engine.GetFramesPerSecond().ToString("0", CultureInfo.InvariantCulture) + " frames per second when the key was pressed"), log,
        [(BugReportLocation.LaunchFolder(OS.GetExecutablePath()) ?? "", "<game>"),
            (ProjectSettings.GlobalizePath("user://"), "<user folder>"), (System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile), "~")]);

    private static string SystemText()
    {
        var name = OS.GetDistributionName();
        // Gaming Mode of SteamOS calls itself gamescope, Desktop Mode KDE.
        var desktop = OperatingSystem.IsLinux() ? System.Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") : null;
        return $"{(string.IsNullOrEmpty(name) ? OS.GetName() : name)} {OS.GetVersion()}, {Engine.GetArchitectureName()}" + (string.IsNullOrEmpty(desktop) ? "" : ", desktop " + desktop);
    }

    /// <summary>The maker and the model as Linux names them to everybody (no serial number), and the processor.</summary>
    private static string Device()
    {
        var model = OperatingSystem.IsLinux() ? $"{Board("sys_vendor")} {Board("product_name")}".Trim() : "";
        return $"{(model.Length == 0 ? Unknown : model)}; {OS.GetProcessorName()}, {OS.GetProcessorCount()} threads";
    }

    private static string Board(string name)
    {
        try { return System.IO.File.ReadAllText("/sys/class/dmi/id/" + name).Trim(); }
        catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException) { return ""; }
    }

    private static string ScreenText(Vector2 view)
    {
        var screen = DisplayServer.WindowGetCurrentScreen();
        var (size, window) = (DisplayServer.ScreenGetSize(screen), DisplayServer.WindowGetSize());
        return string.Create(CultureInfo.InvariantCulture, $"{size.X}x{size.Y} at {DisplayServer.ScreenGetRefreshRate(screen):0} Hz, window {window.X}x{window.Y}, game {view.X:0}x{view.Y:0}");
    }
}
