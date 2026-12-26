using System.Globalization;

namespace Arcanum.Session.Tests.Architecture;

/// <summary>One line of the baseline: how much of a thing a rule still lets stand, and why it was ever raised.</summary>
internal sealed record Allowed(string Rule, string Name, int Count, string Reason)
{
    public override string ToString() => string.Join('\t', Rule, Name, Count.ToString(CultureInfo.InvariantCulture)) + (Reason.Length == 0 ? "" : "\t" + Reason);
}

/// <summary>Compares what stands in the source with what the baseline lets stand, and writes a smaller baseline.</summary>
internal static class Baseline
{
    /// <summary>How far the lines of a large class may lie under their number before the number has to follow: two tasks that each take a few lines away do not both rewrite it.</summary>
    public const int LineSlack = 250;

    public static readonly IReadOnlyDictionary<string, string> Rules = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["lines"] = "the lines of a large class only fall: put new behaviour into a class of its own",
        ["files"] = "the files of a large class only fall: put new behaviour into a class of its own",
        ["long-file"] = "a source file has at most 1,000 lines: split it by topic",
        ["field-written-elsewhere"] = "a field of a large class is set only in the file that declares it (the number: other files that set it): give that file a method",
        ["scene-write"] = "the running scene is set only by TerrainViewerApp: read it, and ask the app for a change through a port",
        ["core-write"] = "what the session's parts share is set only by GameSessionOwner (the random numbers aside): read it, and ask the session for a change through a port",
        ["core-reaches"] = "SessionCore knows no state class of the session and no large class: give the class that needs one that one by itself",
        ["state-write"] = "a session state class is changed only by itself: give it a method",
        ["open-collection"] = "a session state class hands out no collection others can change: IReadOnlyList, IReadOnlyDictionary or a method",
        ["optional-port"] = "a port of the script world or the AI scene is required: a host that has none says so",
        ["defaulted-rules"] = "rules are never left to a silent default: make the parameter required and pass the session's rules",
        ["holds-large-class"] = "no other class is given or keeps a large class: give it a port",
    };

    public static List<Allowed> Read(string text) => text.Split('\n').Select(line => line.TrimEnd('\r')).Where(line => line.Length > 0 && line[0] != '#').Select(line => line.Split('\t'))
        .Select(cells => cells.Length is 3 or 4 && Rules.ContainsKey(cells[0]) && int.TryParse(cells[2], NumberStyles.None, CultureInfo.InvariantCulture, out var count)
            ? new Allowed(cells[0], cells[1], count, cells.Length == 4 ? cells[3] : "") : throw new FormatException($"not a line of the baseline (after a merge conflict keep both sides and run the update): {string.Join(" | ", cells)}")).ToList();

    /// <summary>Says what is over the baseline, and which of its lines have become too high.</summary>
    public static List<string> Differences(IReadOnlyList<Measured> found, IReadOnlyList<Allowed> allowed)
    {
        var said = allowed.GroupBy(line => (line.Rule, line.Name)).Where(same => same.Count() > 1).Select(same => $"TWICE {same.Key.Rule} {same.Key.Name}").ToList();
        var limits = allowed.GroupBy(line => (line.Rule, line.Name)).ToDictionary(same => same.Key, same => same.Min(line => line.Count));
        foreach (var one in found)
        {
            var limit = limits.GetValueOrDefault((one.Rule, one.Name));
            limits.Remove((one.Rule, one.Name));
            if (one.Count > limit) said.Add($"MORE {one.Rule} {one.Name}: {one.Count}, allowed {limit}. Rule: {Rules[one.Rule]}. {string.Join(", ", one.Places)}");
            else if (one.Count < limit - (one.Rule == "lines" ? LineSlack : 0)) said.Add($"LESS {one.Rule} {one.Name}: {one.Count}, the baseline still allows {limit}");
        }
        said.AddRange(limits.Keys.Select(gone => $"LESS {gone.Rule} {gone.Name}: gone, the baseline still names it"));
        return said;
    }

    /// <summary>Makes the baseline that fits the source. A new name is taken only where the rule's sum does not grow, as after a rename; the size of a large class and a long file never.</summary>
    public static (List<Allowed>? Lines, List<string> Refused) Update(IReadOnlyList<Measured> found, IReadOnlyList<Allowed> allowed)
    {
        var limits = allowed.GroupBy(line => (line.Rule, line.Name)).ToDictionary(same => same.Key, same => same.MinBy(line => line.Count)!);
        var refused = found.GroupBy(one => one.Rule).Select(rule => (rule.Key, Now: rule.Sum(one => one.Count), Before: limits.Values.Where(line => line.Rule == rule.Key).Sum(line => line.Count)))
            .Where(rule => rule.Now > rule.Before).Select(rule => $"{rule.Key}: {rule.Now} in all, allowed {rule.Before}")
            .Concat(found.Where(one => one.Rule is "lines" or "files" or "long-file" && one.Count > (limits.GetValueOrDefault((one.Rule, one.Name))?.Count ?? 0)).Select(one => $"{one.Rule} {one.Name}: {one.Count}")).ToList();
        if (refused.Count > 0) return (null, refused);
        return (found.Select(one => new Allowed(one.Rule, one.Name, one.Count, limits.GetValueOrDefault((one.Rule, one.Name))?.Reason ?? ""))
            .OrderBy(line => Rules.Keys.ToList().IndexOf(line.Rule)).ThenBy(line => line.Name, StringComparer.Ordinal).ToList(), []);
    }
}
