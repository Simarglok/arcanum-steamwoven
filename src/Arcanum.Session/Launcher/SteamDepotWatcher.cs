using Arcanum.Data.Content;

namespace Arcanum.Session.Launcher;

/// <summary>What the watched folders hold: <see cref="Waiting"/> nothing (or an unfinished download nobody touched since the watch began),
/// <see cref="Earlier"/> a download that looked finished before the watch began and has not changed (it is offered, never imported
/// unasked), <see cref="Downloading"/> a download that changed during the watch, <see cref="Short"/> one that stopped changing and could be imported but holds fewer bytes than the whole depot (offered, never imported
/// unasked: Steam may only have stalled), <see cref="Settled"/> a whole one that stopped changing
/// and is about to be checked as the import checks it, <see cref="Finished"/> it is ready for the import.</summary>
public enum SteamWatchState { Waiting, Earlier, Downloading, Short, Settled, Finished }

/// <param name="Depot">The downloaded depot's folder; null while <see cref="SteamWatchState.Waiting"/>.</param>
/// <param name="Bytes">The bytes of its files.</param>
/// <param name="Quiet">A download that is not finished has not changed for <see cref="SteamWatchOptions.QuietAfter"/>.</param>
public sealed record SteamWatchReport(SteamWatchState State, string? Depot = null, long Bytes = 0, bool Quiet = false);

public sealed record SteamWatchOptions
{
    /// <summary>The pause between two looks.</summary>
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(2);
    /// <summary>How long a download must stay unchanged before it is checked.</summary>
    public TimeSpan SettlePeriod { get; init; } = TimeSpan.FromSeconds(15);
    public TimeSpan QuietAfter { get; init; } = TimeSpan.FromSeconds(60);
    /// <summary>The bytes of the whole depot. The import itself is content with one percent less, which a player who read "Depot download
    /// complete" may ask for; without that word only a whole download is taken.</summary>
    public long FullBytes { get; init; } = SteamDepot.ManifestBytes;
    public int MaxFiles { get; init; } = 20_000;
}

/// <summary>
/// ARC-DEV-3519: notices that the player's <c>download_depot</c> has finished, by looking at the depot folders of
/// <see cref="SteamDepot.Candidates"/> again and again (<see cref="Poll"/>; the host owns the loop and the clock). A download is finished
/// when it changed during the watch, then kept every file's name, size and write time for <see cref="SteamWatchOptions.SettlePeriod"/>, holds
/// <see cref="SteamWatchOptions.FullBytes"/>, and <see cref="SteamDepotImporter.CheckDownload"/> accepts it; a folder that check refuses for a reason waiting cannot change is
/// finished too, so the import names the reason. It only lists and reads files; no Steam call, no network. Not thread-safe: one poll at a
/// time. Godot-independent.
/// </summary>
public sealed class SteamDepotWatcher
{
    /// <summary>The names, sizes and write times of a folder's files, in one number, and their bytes.</summary>
    private readonly record struct Print(int Files, long Bytes, long Mark);

    private sealed class Watched
    {
        public bool Seen;       // read (or found absent) at least once
        public bool Changed;    // it differs from what the watch began with
        public Print? Last;
        public TimeSpan Still;  // how long Last has stood
        public bool Announced;  // reported Settled, so the next poll may run the slow check
        public bool? Fast, Full; // the checks' answers for Last
    }

    private readonly Func<IReadOnlyList<string>> _candidates;
    private readonly SteamDepotImporter _importer;
    private readonly SteamWatchOptions _options;
    private readonly Dictionary<string, Watched> _folders = new(StringComparer.OrdinalIgnoreCase);
    private TimeSpan? _polled;

    public SteamDepotWatcher(Func<IReadOnlyList<string>> candidates, SteamDepotImporter? importer = null, SteamWatchOptions? options = null)
    {
        _candidates = candidates ?? throw new ArgumentNullException(nameof(candidates));
        _importer = importer ?? new SteamDepotImporter();
        _options = options ?? new SteamWatchOptions();
    }

    /// <summary>Looks at every folder once. <paramref name="now"/> is a clock that never goes back. The folder that is furthest is
    /// reported, of equal ones the largest. Never throws for a folder; cancelling throws.</summary>
    public SteamWatchReport Poll(TimeSpan now, CancellationToken cancel = default)
    {
        // A long gap (the machine slept, or the host paused the watch) proves nothing about the time between.
        var limit = _options.PollInterval * 2;
        var passed = _polled is { } before ? now - before : TimeSpan.Zero;
        if (passed > limit) passed = limit;
        _polled = now;
        var best = new SteamWatchReport(SteamWatchState.Waiting);
        foreach (var folder in _candidates())
        {
            cancel.ThrowIfCancellationRequested();
            var report = Look(folder, passed, cancel);
            if (report.State > best.State || report.State == best.State && report.Bytes > best.Bytes) best = report;
        }
        return best;
    }

    private SteamWatchReport Look(string folder, TimeSpan passed, CancellationToken cancel)
    {
        if (!_folders.TryGetValue(folder, out var watched)) _folders.Add(folder, watched = new Watched());
        if (!Read(folder, cancel, out var print))
        {
            // Unreadable now: whatever stood before no longer counts.
            watched.Still = TimeSpan.Zero;
            watched.Announced = false;
            return watched is { Changed: true, Last: { } last } ? new(SteamWatchState.Downloading, folder, last.Bytes) : new(SteamWatchState.Waiting);
        }
        if (print != watched.Last)
        {
            watched.Changed = watched.Seen && print is not null; // a removed folder starts anew
            (watched.Last, watched.Still, watched.Announced, watched.Fast, watched.Full) = (print, TimeSpan.Zero, false, null, null);
        }
        else watched.Still += passed;
        watched.Seen = true;
        if (print is not { } now) return new(SteamWatchState.Waiting);

        if (!watched.Changed)
            return Finished(watched.Fast ??= Accepts(folder, archives: false, cancel)) ? new(SteamWatchState.Earlier, folder, now.Bytes) : new(SteamWatchState.Waiting);
        var unfinished = new SteamWatchReport(SteamWatchState.Downloading, folder, now.Bytes, watched.Still >= _options.QuietAfter);
        if (watched.Still < _options.SettlePeriod || !Finished(watched.Fast ??= Accepts(folder, archives: false, cancel))) return unfinished;
        if (now.Bytes < _options.FullBytes) return new(SteamWatchState.Short, folder, now.Bytes);
        if (!watched.Announced)
        {
            watched.Announced = true;
            return new(SteamWatchState.Settled, folder, now.Bytes);
        }
        return Finished(watched.Full ??= Accepts(folder, archives: true, cancel)) ? new(SteamWatchState.Finished, folder, now.Bytes) : unfinished;
    }

    private static bool Finished(bool? answer) => answer == true;

    private bool Accepts(string folder, bool archives, CancellationToken cancel)
        => _importer.CheckDownload(folder, archives, cancel) is not { Status: SteamImportStatus.Incomplete };

    /// <summary>False when the folder could not be read; a null print is a folder that does not exist.</summary>
    private bool Read(string folder, CancellationToken cancel, out Print? print)
    {
        print = null;
        try
        {
            var root = new DirectoryInfo(folder);
            if (!root.Exists) return true;
            var files = 0;
            long bytes = 0, mark = 0;
            // Links are not followed (the import refuses them); the Finder's own files are no part of the download.
            foreach (var file in root.EnumerateFiles("*", new EnumerationOptions
                         { RecurseSubdirectories = true, MaxRecursionDepth = 16, IgnoreInaccessible = false, AttributesToSkip = FileAttributes.ReparsePoint }))
            {
                cancel.ThrowIfCancellationRequested();
                if (file.Name == ".DS_Store") continue;
                if (++files > _options.MaxFiles) break;
                bytes += file.Length;
                // Added up, so the order the system lists the files in does not matter.
                unchecked { mark += (long)HashCode.Combine(file.FullName, file.Length, file.LastWriteTimeUtc.Ticks) * 0x9E3779B1L; }
            }
            print = new(files, bytes, mark);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return false; }
    }
}
