using System.Globalization;
using Arcanum.Session.Launcher;

namespace Arcanum.Presentation;

public enum LauncherUpdateState
{
    /// <summary>No look, no answer, or no package of this system: nothing is shown.</summary>
    Hidden,
    UpToDate, Offered, Downloading, Unpacking, Ready, Restarting, Failed,
    /// <summary>A newer build is there, but the running one cannot be exchanged where it lies.</summary>
    Blocked,
}

/// <summary>
/// The update line of the launcher screen: what the look found, the download with its progress, how it ended, and the words for each. A look that
/// brings no answer changes nothing. The buttons follow <see cref="State"/>; the host does the work. (ARC-DEV-6399)
/// </summary>
public sealed class LauncherUpdateScreen(ViewerBuildInfo running, LauncherUpdatePlace place)
{
    private long _bytes;

    public LauncherUpdateState State { get; private set; }
    /// <summary>The newer build on offer; null without one.</summary>
    public LauncherUpdateManifest? Build { get; private set; }
    /// <summary>A longer explanation under the buttons: why an update failed, or how the last one ended; empty without one.</summary>
    public string Message { get; private set; } = "";
    public bool MessageIsProblem { get; private set; }

    private LauncherUpdatePackageInfo? Package => Build?.For(place.System);

    /// <summary>The short line beside the buttons.</summary>
    public string Line => State switch
    {
        LauncherUpdateState.UpToDate => "This is the newest build.",
        LauncherUpdateState.Offered or LauncherUpdateState.Blocked or LauncherUpdateState.Failed => $"New build of {Build!.Date}, {Megabytes(Package!.Bytes)} MB",
        LauncherUpdateState.Downloading => $"Downloading: {Megabytes(_bytes)} of {Megabytes(Package!.Bytes)} MB",
        LauncherUpdateState.Unpacking => "Checking and unpacking…",
        LauncherUpdateState.Ready => $"Build of {Build!.Date} is ready.",
        LauncherUpdateState.Restarting => "Restarting…",
        _ => "",
    };

    /// <summary>How much the build on offer downloads; empty without one.</summary>
    public string Size => Package is { } package ? $"{Megabytes(package.Bytes)} MB" : "";

    /// <summary>The button's text; null without a button.</summary>
    public string? Action => State switch
    {
        LauncherUpdateState.Offered => "Download and install",
        LauncherUpdateState.Failed => "Try again",
        LauncherUpdateState.Downloading or LauncherUpdateState.Unpacking => "Cancel",
        LauncherUpdateState.Ready => "Restart now",
        _ => null,
    };

    /// <summary>The button that opens the page of the builds shows: the player has to fetch this one by hand.</summary>
    public bool OffersPage => State is LauncherUpdateState.Blocked or LauncherUpdateState.Failed;

    /// <summary>The share of the package that is here, 0 to 1; null while nothing is downloaded.</summary>
    public double? Progress => State switch
    {
        LauncherUpdateState.Downloading => Math.Clamp((double)_bytes / Package!.Bytes, 0, 1),
        LauncherUpdateState.Unpacking => 1,
        _ => null,
    };

    public bool Working => State is LauncherUpdateState.Downloading or LauncherUpdateState.Unpacking or LauncherUpdateState.Restarting;

    /// <summary>How the exchange before this start ended.</summary>
    public void LastExchange(LauncherUpdateResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Updated) Say($"The game was updated. The build before is kept in \"{LauncherUpdateExchange.PreviousName}\".", problem: false);
        else if (result.Detail.Contains(LauncherUpdateExchange.PreviousName, StringComparison.Ordinal))
            Say($"The update failed. Some files of the old build lie in \"{Path.Combine(place.Folder, LauncherUpdateExchange.PreviousName)}\": move them back, or unpack a build anew.", problem: true);
        else Say("The update could not be put in place, so the old build was kept. Close other copies of the game and try again.", problem: true);
    }

    /// <summary>The look's answer, or the build an earlier one found. Only a newer build of this system is offered; without an answer the line stays as it is.</summary>
    public void Looked(LauncherUpdateLook look)
    {
        ArgumentNullException.ThrowIfNull(look);
        if (Working || State == LauncherUpdateState.Ready || look.Status != LauncherUpdateStatus.Done) return;
        if (State == LauncherUpdateState.Blocked) Message = ""; // it spoke of the build found before
        (State, Build) = (LauncherUpdateState.Hidden, null);
        if (look.Build is not { } build || build.For(place.System) is null) return;
        if (!build.NewerThan(running.Commit, running.Time)) { State = LauncherUpdateState.UpToDate; return; }
        (State, Build) = (place.Status == LauncherUpdatePlaceStatus.Ready ? LauncherUpdateState.Offered : LauncherUpdateState.Blocked, build);
        if (State == LauncherUpdateState.Blocked)
            Say(place.Status == LauncherUpdatePlaceStatus.Renamed
                ? $"The program was renamed to {place.Program}, so it cannot update itself. Give it its name {place.PackagedProgram} back (and the .pck file beside it), or install the new build by hand."
                : "macOS runs this app from a hidden read-only copy, so it cannot update itself there. Quit, move Arcanum Steamwoven to the Applications folder and start it from there.", problem: true);
    }

    /// <summary>The look was turned off: the line goes, unless the player is already updating.</summary>
    public void TurnedOff()
    {
        if (Working || State == LauncherUpdateState.Ready) return;
        (State, Build, Message) = (LauncherUpdateState.Hidden, null, "");
    }

    /// <summary>The player pressed the button; false when there is nothing to download.</summary>
    public bool Begin()
    {
        if (State is not (LauncherUpdateState.Offered or LauncherUpdateState.Failed)) return false;
        (State, _bytes, Message) = (LauncherUpdateState.Downloading, 0, "");
        return true;
    }

    public void Downloaded(long bytes) { if (State == LauncherUpdateState.Downloading) _bytes = bytes; }
    public void Unpacking() { if (State == LauncherUpdateState.Downloading) State = LauncherUpdateState.Unpacking; }

    /// <summary>The download and the unpacking ended.</summary>
    public void Ended(LauncherUpdateStatus status)
    {
        if (!Working) return;
        State = status switch { LauncherUpdateStatus.Done => LauncherUpdateState.Ready, LauncherUpdateStatus.Cancelled => LauncherUpdateState.Offered, _ => LauncherUpdateState.Failed };
        if (State == LauncherUpdateState.Failed) Say(Describe(status), problem: true);
    }

    public void Restarting() { if (State == LauncherUpdateState.Ready) (State, Message) = (LauncherUpdateState.Restarting, ""); }

    /// <summary>The helper that exchanges the builds did not begin; nothing was changed.</summary>
    public void RestartFailed()
    {
        if (State != LauncherUpdateState.Restarting) return;
        State = LauncherUpdateState.Failed;
        Say("The system did not let the update start. Nothing was changed. You can download the build from its page and install it by hand.", problem: true);
    }

    private string Describe(LauncherUpdateStatus status) => status switch
    {
        LauncherUpdateStatus.NoAnswer => "The download stopped: GitHub did not answer. Nothing was changed. Check the connection and try again.",
        LauncherUpdateStatus.Broken => "The downloaded file is not whole, so it was thrown away. Nothing was changed. Try again.",
        LauncherUpdateStatus.ForeignAddress => "The download led to an address that is not GitHub's, so it was refused. Nothing was changed.",
        LauncherUpdateStatus.NoSpace => $"There is not enough free space for the new build: about {Megabytes(Package!.Bytes * 5)} MB are needed. Nothing was changed.",
        _ => $"The game cannot write into its folder ({place.Folder}). Nothing was changed. Move the game to a folder of your own, for example "
             + place.System switch { LauncherUpdateSystem.WindowsX64 => @"C:\Games", LauncherUpdateSystem.LinuxX64 => "Games in your home folder", _ => "Applications in your home folder" } + ", or install the new build by hand.",
    };

    private void Say(string message, bool problem) => (Message, MessageIsProblem) = (message, problem);

    private static string Megabytes(long bytes) => Math.Ceiling(bytes / 1e6).ToString("0", CultureInfo.InvariantCulture);
}
