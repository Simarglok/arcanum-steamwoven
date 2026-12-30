using System.Globalization;
using Arcanum.Data.Hd;
using Arcanum.Presentation.Steamwoven;

namespace Arcanum.Presentation;

public enum LauncherHdArchiveState { Idle, Checking, Unpacking, Exchanging, Stopping }

/// <summary>
/// The archive part of the launcher's HD pack row: which HD is installed, an install under way with its progress, and how it ended in plain sentences.
/// The host does the work and asks <see cref="Installed"/> what the game would read now. (ARC-DEV-6658)
/// </summary>
/// <param name="windows">Names the menu entry of the cloud program's own words.</param>
public sealed class LauncherHdArchiveScreen(bool windows)
{
    /// <summary>So long without a byte the file is said to be waited for.</summary>
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);
    private long _done, _all;
    private TimeSpan _moved;
    private bool _waits;

    public LauncherHdArchiveState State { get; private set; }
    /// <summary>The sentence under the row; empty without one.</summary>
    public string Message { get; private set; } = "";
    public bool MessageIsProblem { get; private set; }
    /// <summary>The date of the installed HD; null when no archive installed it.</summary>
    public DateTimeOffset? InstalledDate { get; private set; }

    public bool Working => State != LauncherHdArchiveState.Idle;
    public string Button => Working ? "Cancel" : "Install from archive…";
    /// <summary>The exchange takes a moment and is not cut off.</summary>
    public bool ButtonEnabled => State is LauncherHdArchiveState.Idle or LauncherHdArchiveState.Checking or LauncherHdArchiveState.Unpacking;
    public double? Progress => State switch
    {
        LauncherHdArchiveState.Idle => null,
        LauncherHdArchiveState.Exchanging => 1,
        _ => _all == 0 ? 0 : Math.Clamp((double)_done / _all, 0, 1),
    };

    /// <summary>The short line at the end of the row.</summary>
    public string Line => State switch
    {
        LauncherHdArchiveState.Checking => "Checking…",
        LauncherHdArchiveState.Unpacking => _waits ? "Waiting…" : $"{Gigabytes(_done)} of {Gigabytes(_all)} GB",
        LauncherHdArchiveState.Exchanging => "Putting in place…",
        LauncherHdArchiveState.Stopping => "Stopping…",
        _ => InstalledDate is { } date ? "HD of " + Date(date) : "",
    };

    /// <summary>The player picked a file; false while another install runs.</summary>
    public bool Begin()
    {
        if (Working) return false;
        (State, _done, _all, _moved, _waits) = (LauncherHdArchiveState.Checking, 0, 0, TimeSpan.Zero, false);
        Say("", problem: false);
        return true;
    }

    /// <summary>What the worker did until <paramref name="now"/>, a clock that only runs on.</summary>
    public void Report(long done, long all, bool exchanging, TimeSpan now)
    {
        if (State is LauncherHdArchiveState.Idle or LauncherHdArchiveState.Stopping) return;
        if (done != _done || _moved == TimeSpan.Zero) _moved = now;
        (_done, _all) = (done, all);
        State = exchanging ? LauncherHdArchiveState.Exchanging : all > 0 ? LauncherHdArchiveState.Unpacking : LauncherHdArchiveState.Checking;
        var waits = !exchanging && now - _moved >= Patience;
        if (waits == _waits) return;
        _waits = waits;
        Say(waits ? "The file gives no data. If it lies in a cloud folder, it may still be downloading. " + Offline + " Cancel stops the install." : "", problem: waits);
    }

    public void Stop() { if (ButtonEnabled && Working) State = LauncherHdArchiveState.Stopping; }

    /// <summary>The install ended. <paramref name="notes"/> are what else the player should know after a success.</summary>
    public void Ended(HdArchiveResult result, IReadOnlyList<string>? notes = null)
    {
        ArgumentNullException.ThrowIfNull(result);
        State = LauncherHdArchiveState.Idle;
        if (result is { Status: HdArchiveStatus.Installed, Archive: { } archive })
        {
            InstalledDate = archive.Created;
            Say(string.Join(" ", [$"The HD of {Date(archive.Created)} is installed and HD is On.", .. notes ?? []]), problem: false);
        }
        else Say(Describe(result), problem: result.Status != HdArchiveStatus.Cancelled);
    }

    /// <summary>The file lies only in the cloud: nothing was begun.</summary>
    public void OnlineOnly() => (State, Message, MessageIsProblem) = (LauncherHdArchiveState.Idle, "This file is only in the cloud, not on this computer. " + Offline + " Then choose it again.", true);

    /// <summary>What the start found: the installed HD, whether this build reads it, and a half-done exchange that was put back or could not be yet.</summary>
    public void Installed(HdArchiveDescription? installed, string? problem, HdArchiveRepair repair)
    {
        InstalledDate = installed?.Created;
        if (repair == HdArchiveRepair.Restored) Say("The last HD install was cut off, so the HD from before it is back. Install the archive again.", problem: true);
        else if (repair == HdArchiveRepair.NotYet) Say(Describe(new(HdArchiveStatus.HalfDone)), problem: true);
        else if (installed is not null && problem is not null) Say($"The installed HD of {Date(installed.Created)} does not fit this build of the game. Install a newer archive, or update the game.", problem: true);
    }

    private string Offline => windows ? "In its folder choose \"Available offline\" (Google Drive) or \"Always keep on this device\" (OneDrive) and wait for the download."
        : "Download it in the Finder (\"Download Now\" or \"Available offline\") and wait until it is here.";

    private static string Describe(HdArchiveResult result) => result.Status switch
    {
        HdArchiveStatus.Empty => "This file is still empty: the download has only begun. Nothing was changed. Wait for its end and choose it again.",
        HdArchiveStatus.NotAnArchive => "This is not an archive of the HD made for the launcher. Nothing was changed. Choose steamwoven-hd.zip.",
        HdArchiveStatus.OtherVersion => "This archive was made for another version of the game. Nothing was changed. Update the game, or make the archive anew.",
        HdArchiveStatus.Damaged => "This archive is not whole: the download is not finished, or the file is damaged. Nothing was changed. Fetch it again.",
        HdArchiveStatus.Refused => "This archive holds things that do not belong to the HD, so it was refused. Nothing was changed.",
        HdArchiveStatus.DoesNotFit => "This HD does not fit this build of the game. Nothing was changed. Update the game, or make the archive anew.",
        HdArchiveStatus.Unreadable => "This file cannot be read now: another program uses it, or its cloud folder does not give it. Nothing was changed. Try again when its download has ended.",
        HdArchiveStatus.NoSpace => $"There is not enough free space: the install needs about {Gigabytes(result.Needed)} GB. Nothing was changed.",
        HdArchiveStatus.Cancelled => "The install was cancelled. Nothing was changed.",
        HdArchiveStatus.Busy => "Another install of the HD is under way, or the last one still waits for its file. Nothing was changed. Try again in a moment.",
        HdArchiveStatus.KeptByTools => "The HD on this computer is kept up to date by the project's own tools, so the launcher does not replace it. Nothing was changed.",
        HdArchiveStatus.InUse => "The old HD is in use, so it was kept. Close other copies of the game and folders that show the HD, then try again.",
        HdArchiveStatus.HalfDone => "The HD folders could not be exchanged. The game does without HD until the old ones are back: close other copies of the game and start it again.",
        _ => "The game cannot write into its own folder of settings and saves, so the HD was not installed. Nothing was changed.",
    };

    private void Say(string message, bool problem) => (Message, MessageIsProblem) = (message, problem);

    private static string Date(DateTimeOffset date) => date.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static string Gigabytes(long bytes) => (bytes / 1e9).ToString("0.0", CultureInfo.InvariantCulture);
}

/// <summary>Whether this build of the game can use the baked sets in a folder, for the install of an archive.</summary>
public static class SteamwovenKitCheck
{
    /// <summary>Null when all four sets read whole; else the first problem.</summary>
    public static string? Problem(string root)
    {
        foreach (var step in new[] { SteamwovenStep.One, SteamwovenStep.TwoThirds, SteamwovenStep.Half, SteamwovenStep.Third })
            if (SteamwovenKitSet.Read(root, step, out var problem) is null || problem is not null) return problem ?? SteamwovenKitSet.FolderName(step);
        return null;
    }
}
