namespace Arcanum.Data.Content;

/// <summary>Names and links of folders on a system that tells upper from lower case (ARC-DEV-7040). Nothing here throws for a path.</summary>
internal static class FolderPaths
{
    private const int MaxLinks = 32, MaxNames = 4096;

    /// <summary>The entry <paramref name="parts"/> below <paramref name="folder"/>, each name as written or else the first one that differs in letter case only; null when a part is not there.
    /// Of a folder at most <see cref="MaxNames"/> names are looked at.</summary>
    public static string? Existing(string folder, params ReadOnlySpan<string> parts)
    {
        try
        {
            foreach (var part in parts)
            {
                var exact = Path.Combine(folder, part);
                if (!Path.Exists(exact))
                {
                    var wanted = ContentMountPlan.AsciiLower(part);
                    var other = Directory.Exists(folder)
                        ? Directory.EnumerateFileSystemEntries(folder).Take(MaxNames).Where(entry => ContentMountPlan.AsciiLower(Path.GetFileName(entry)) == wanted).Order(StringComparer.Ordinal).FirstOrDefault()
                        : null;
                    if (other is null) return null;
                    exact = other;
                }
                folder = exact;
            }
            return folder;
        }
        catch (Exception error) when (SteamLibraries.PathFailure(error)) { return null; }
    }

    /// <summary>The full path with every link in it followed, so that two ways to one folder give one path; the path itself where that fails.</summary>
    public static string Real(string path)
    {
        var links = 0;
        try { return Follow(Path.GetFullPath(path), ref links) ?? path; }
        catch (Exception error) when (SteamLibraries.PathFailure(error)) { return path; }
    }

    private static string? Follow(string path, ref int links)
    {
        if (Path.GetDirectoryName(path) is not { } above) return path;
        if (Follow(above, ref links) is not { } real) return null;
        var here = Path.Combine(real, Path.GetFileName(path));
        if (new DirectoryInfo(here).ResolveLinkTarget(returnFinalTarget: false) is not { } target) return here;
        return ++links > MaxLinks ? null : Follow(Path.GetFullPath(target.FullName), ref links);
    }
}
