using System.Text;
using System.Text.RegularExpressions;

namespace Arcanum.Presentation;

/// <summary>ARC-DEV-7041: what the short text of a report names, each a one-line text the host composes; an empty one is left out.</summary>
public sealed record BugReportShortFacts(string Build, string System, string Device, string Screen, string Driver, string FrameRate);

/// <summary>
/// ARC-DEV-7041: the short text of a report, the only part of it a player may post in public. It names the build, the device, the screen, the drawing
/// driver, the frame rate and the last errors of the log's window, and nothing else of the game: no picture, save, map, hero, log line or event.
/// In the errors every quoted text is taken out (it may be a text of the original game or a name the player typed), and every folder that may hold
/// the name of a person.
/// </summary>
public static partial class BugReportShort
{
    public const string FileName = "short.txt";
    public const int MaxErrors = 5;
    private const int MaxErrorChars = 240;
    private const int MaxFactChars = 200;

    /// <param name="folders">Folders of this run and the words that stand for them, such as the game's own folder; the longest path goes first.</param>
    public static string Compose(BugReportShortFacts facts, IReadOnlyList<BugReportLine> log, IReadOnlyList<(string Path, string Word)> folders)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(log);
        ArgumentNullException.ThrowIfNull(folders);
        var known = folders.Where(folder => folder.Path.Trim().Length > 1).OrderByDescending(folder => folder.Path.Length).ToArray();
        var builder = new StringBuilder();
        foreach (var (label, value) in new[] { ("Build", facts.Build), ("System", facts.System), ("Device", facts.Device), ("Screen", facts.Screen),
            ("Drawing driver", facts.Driver), ("Frame rate", facts.FrameRate) })
            if (BugReportLog.Clean(Nameless(value, known), MaxFactChars) is { Length: > 0 } text) builder.Append(label).Append(": ").Append(text).Append('\n');
        var errors = log.Where(line => line.Kind == BugReportLineKind.Error).Select(line => BugReportLog.Clean(Nameless(Textless(line.Text), known), MaxErrorChars))
            .GroupBy(text => text, StringComparer.Ordinal).Select(group => group.Count() == 1 ? group.Key : $"{group.Key} (x{group.Count()})").ToArray();
        builder.Append("Last errors: ").Append(errors.Length == 0 ? "none\n" : "\n");
        foreach (var error in errors.TakeLast(MaxErrors)) builder.Append("- ").Append(error).Append('\n');
        return builder.ToString();
    }

    /// <summary>Without what stands in quotes. A path in single quotes stays, as .NET and the engine write the file they could not open; an apostrophe inside a word opens nothing.</summary>
    private static string Textless(string text) => SingleQuoted().Replace(Quoted().Replace(text, "\"...\""), match => PathStart().IsMatch(match.Value) ? match.Value : "'...'");

    private static string Nameless(string text, IReadOnlyList<(string Path, string Word)> known)
    {
        foreach (var (path, word) in known)
            foreach (var form in new[] { path, path.Replace('\\', '/'), path.Replace('/', '\\') }.Distinct())
                text = text.Replace(form.TrimEnd('/', '\\'), word, StringComparison.OrdinalIgnoreCase);
        return PersonalFolder().Replace(text, "<folder>");
    }

    // From the first double quote to the last one, as a text may hold quotes itself; a quote that is never closed (the line was cut) hides the rest.
    [GeneratedRegex("\"(?:.*\"|.*$)|\u201C[^\u201D]*(?:\u201D|$)|\u00AB[^\u00BB]*(?:\u00BB|$)", RegexOptions.CultureInvariant)]
    private static partial Regex Quoted();

    [GeneratedRegex(@"(?<=^|[\s(=:\[])'(?:(?!'(?:$|[\s).,;:|\]])).)*(?:'|$)", RegexOptions.CultureInvariant)]
    private static partial Regex SingleQuoted();

    [GeneratedRegex(@"^'(?:/|\\\\|[A-Za-z]:[\\/]|[a-z]+://)", RegexOptions.CultureInvariant)]
    private static partial Regex PathStart();

    // The folder of a person, or a disk or card with a name of its own, up to the next separator; a name may hold spaces.
    [GeneratedRegex(@"(?:/(?:Users|home)|/(?:run/)?media(?:/[^/\r\n:""']+(?=/))?|/mnt|/Volumes|[A-Za-z]:[\\/]{1,2}Users|\\\\[^\\/\s:""']+)[\\/]{1,2}(?:[^\\/\r\n:""']|'(?=\p{L}))+", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex PersonalFolder();
}
