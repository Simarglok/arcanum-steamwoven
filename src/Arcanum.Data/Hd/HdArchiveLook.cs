namespace Arcanum.Data.Hd;

/// <summary>Where the bytes of a file are, as far as the system tells without a read of it.</summary>
public enum HdFilePlace
{
    Here,
    /// <summary>A cloud program holds them; a read would fetch them.</summary>
    CloudOnly,
    /// <summary>The disk does not say: a cloud program's own disk, a network folder, a link.</summary>
    Unknown,
}

public enum HdArchiveLookStatus
{
    /// <summary>An archive of a later HD than the installed one.</summary>
    Newer,
    /// <summary>The newest archive is the installed HD or an older one.</summary>
    Current,
    CloudOnly, CannotTell,
    /// <summary>A download is under way, or the file is not whole.</summary>
    Unfinished,
    /// <summary>A file with the archive's name that is none, or is one for another version of the game.</summary>
    Unusable,
    NoArchive, NoFolder,
}

/// <param name="File">The file the status speaks of.</param>
/// <param name="Archive">What it says of itself, when it was read.</param>
/// <param name="Changed">The file's own time, for one that could not be read: a hint, never a reason to offer it.</param>
/// <param name="Place">Where the file of a <see cref="HdArchiveLookStatus.Newer"/> is; not here means that only the description beside it was read.</param>
public sealed record HdArchiveLookResult(HdArchiveLookStatus Status, string? File = null, HdArchiveDescription? Archive = null, DateTimeOffset? Changed = null, HdFilePlace Place = HdFilePlace.Here);

/// <summary>
/// Looks for a newer <see cref="HdArchive"/> in one folder. Of a file whose bytes are here it reads the description and the end of the zip, some kilobytes; any other file is only
/// named, never opened, because a read would fetch gigabytes; the small description beside it tells what it is, when there is one. Whether an archive is newer is decided by its description. (ARC-DEV-6659)
/// </summary>
public static class HdArchiveLook
{
    /// <summary>The name of the archive without its end; a browser adds its own to a second copy or a download under way.</summary>
    public const string Name = "steamwoven-hd";
    private static readonly string[] Partial = [".crdownload", ".part", ".partial", ".download", ".opdownload", ".tmp"];
    private const string Placeholder = ".icloud"; // what older systems leave of a file that iCloud took away: ".NAME.icloud"
    private const int MostNames = 20_000, MostFiles = 32;

    /// <summary>Blocks as long as the folder's disk does, so it belongs on a worker.</summary>
    /// <param name="installed">The HD an archive installed here; null when none did.</param>
    public static HdArchiveLookResult In(string folder, HdArchiveDescription? installed, Func<string, HdFilePlace> place, HdArchiveLimits? limits = null, CancellationToken cancel = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentNullException.ThrowIfNull(place);
        List<HdArchiveLookResult> seen;
        try
        {
            if (!Directory.Exists(folder)) return new(HdArchiveLookStatus.NoFolder);
            var options = new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = true };
            seen = [.. new DirectoryInfo(folder).EnumerateFileSystemInfos("*", options).Take(MostNames).Where(file => IsOurs(file.Name) || IsZip(file.Name) && file is FileInfo)
                .OrderByDescending(file => IsOurs(file.Name)).ThenByDescending(file => file.LastWriteTimeUtc).Take(MostFiles)
                .Select(file => { cancel.ThrowIfCancellationRequested(); return Look(file, place, limits ?? new()); }).OfType<HdArchiveLookResult>()];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return new(HdArchiveLookStatus.NoFolder); }
        // Only the newest counts: when that is the installed HD again, the ones before it are no news.
        var newest = seen.Where(look => look.Archive is not null && look.Status == HdArchiveLookStatus.Newer)
            .OrderByDescending(look => look.Archive!.Created).ThenBy(look => look.Place != HdFilePlace.Here).FirstOrDefault();
        if (newest is not null && !IsNewer(newest.Archive!, installed)) newest = newest with { Status = HdArchiveLookStatus.Current };
        if (newest is { Status: HdArchiveLookStatus.Newer }) return newest;
        foreach (var status in new[] { HdArchiveLookStatus.Unfinished, HdArchiveLookStatus.CloudOnly, HdArchiveLookStatus.CannotTell })
            if (seen.Find(look => look.Status == status) is { } waiting) return waiting;
        return newest ?? seen.FirstOrDefault() ?? new(HdArchiveLookStatus.NoArchive);
    }

    /// <summary>A later date and another content: the same HD packed again is no news.</summary>
    public static bool IsNewer(HdArchiveDescription archive, HdArchiveDescription? installed)
    {
        ArgumentNullException.ThrowIfNull(archive);
        return installed is null || archive.Created > installed.Created
            && (archive.PackId, archive.ManifestSha256, archive.FontsSha256, archive.KitSha256) != (installed.PackId, installed.ManifestSha256, installed.FontsSha256, installed.KitSha256);
    }

    private static bool IsZip(string name) => name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
    private static bool IsOurs(string name)
    {
        var bare = name.StartsWith('.') && name.EndsWith(Placeholder, StringComparison.OrdinalIgnoreCase) ? name[1..^Placeholder.Length] : name;
        return bare.StartsWith(Name, StringComparison.OrdinalIgnoreCase) && (IsZip(bare) || IsPartial(bare));
    }
    private static bool IsPartial(string name) => Partial.Any(end => name.EndsWith(end, StringComparison.OrdinalIgnoreCase));

    /// <summary>One file; <see cref="HdArchiveLookStatus.Newer"/> stands for any readable archive here. Null for a file that is none of ours.</summary>
    private static HdArchiveLookResult? Look(FileSystemInfo entry, Func<string, HdFilePlace> place, HdArchiveLimits limits)
    {
        // Another zip is only worth a word when it is an archive of the HD.
        var ours = IsOurs(entry.Name);
        HdArchiveLookResult? Say(HdArchiveLookStatus status) => ours ? new(status, entry.FullName, null, new DateTimeOffset(entry.LastWriteTimeUtc, TimeSpan.Zero)) : null;
        if (entry.Name.EndsWith(Placeholder, StringComparison.OrdinalIgnoreCase)) return Say(HdArchiveLookStatus.CloudOnly);
        if (entry is not FileInfo info || IsPartial(entry.Name)) return Say(HdArchiveLookStatus.Unfinished);
        switch (place(entry.FullName))
        {
            case HdFilePlace.CloudOnly: return Beside(HdFilePlace.CloudOnly) ?? Say(HdArchiveLookStatus.CloudOnly);
            case HdFilePlace.Unknown: return Beside(HdFilePlace.Unknown) ?? Say(HdArchiveLookStatus.CannotTell);
        }
        // The description may arrive before its archive: until the sizes agree the archive is not the one it speaks of.
        HdArchiveLookResult? Beside(HdFilePlace where) => !ours || HdArchive.ReadBeside(entry.FullName, limits) is not { } beside ? null
            : beside.ArchiveBytes != info.Length ? Say(HdArchiveLookStatus.Unfinished) : new(HdArchiveLookStatus.Newer, entry.FullName, beside.Description, null, where);
        if (info.Length == 0) return Say(HdArchiveLookStatus.Unfinished);
        try
        {
            using var file = new FileStream(entry.FullName, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 1);
            var (_, description) = HdArchive.ReadDescription(file, limits);
            if (description is null) return Say(HdArchiveLookStatus.Unusable);
            // The end is written last; a file with room made for it beforehand has zeros there.
            if (file.Length < description.Bytes) return new(HdArchiveLookStatus.Unfinished, entry.FullName);
            HdArchive.CheckDirectory(file, description.Files + 2);
            return new(HdArchiveLookStatus.Newer, entry.FullName, description);
        }
        catch (InvalidDataException) { return Say(HdArchiveLookStatus.Unfinished); }
        catch (HdFormatException) { return Say(HdArchiveLookStatus.Unusable); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return Say(HdArchiveLookStatus.Unfinished); } // a program that still writes it keeps it to itself
    }
}
