using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Tests.Shared;

/// <summary>
/// ARC-DATA-1435 (epic #3540): counts an opt-in real-data test measures on the installation, pinned in a text file that
/// the test itself writes, so no pin is typed by hand. The test builds one line per key (<c>key|counts</c>); a run compares
/// every line with the committed file and reports all differences at once. With <see cref="WriteVariable"/>=1 the run writes
/// the file instead and ends inconclusive: find out why a line changed (data, reader or rule change, or a regression)
/// before committing it. The file holds counts only, never game content. Linked into the test projects that use it.
/// </summary>
internal static class RealDataPins
{
    public const string WriteVariable = "ARC_PINS_WRITE";

    /// <param name="path">The pins file, relative to the repository root.</param>
    /// <param name="source">What is counted, how and from which build: the file's comment lines.</param>
    /// <param name="measured">The measured lines in a stable order, each <c>key|counts</c> with a unique key.</param>
    public static void Verify(string path, IReadOnlyList<string> source, IReadOnlyList<string> measured)
    {
        var file = Path.Combine(RepositoryRoot(), path);
        if (Environment.GetEnvironmentVariable(WriteVariable) == "1")
        {
            File.WriteAllText(file, string.Concat(source.Select(l => $"# {l}\n").Concat(measured.Select(l => l + "\n"))));
            Assert.Inconclusive($"{path} rewritten from this installation ({measured.Count} lines): review the diff, then run again without {WriteVariable}.");
        }
        Assert.IsTrue(File.Exists(file), $"{path} is missing; write it with {WriteVariable}=1.");
        var pinned = File.ReadAllLines(file);
        if (HoldsConflict(pinned))
            Assert.Fail($"{path} holds the markers of a merge conflict; write it from the merged code with {WriteVariable}=1.");
        var differences = Differences(pinned, measured);
        if (differences.Count > 0)
            Assert.Fail($"{differences.Count} pin(s) differ from {path}; find the cause before rewriting with {WriteVariable}=1:\n{string.Join("\n", differences.Take(40))}");
    }

    /// <summary>One text per key whose pinned and measured counts differ, in the measured order, then the pinned keys no longer measured.</summary>
    internal static IReadOnlyList<string> Differences(IEnumerable<string> pinned, IReadOnlyList<string> measured)
    {
        var expected = pinned.Where(l => l.Length > 0 && l[0] != '#').ToDictionary(Key, StringComparer.Ordinal);
        var differences = new List<string>();
        foreach (var line in measured)
        {
            if (!expected.Remove(Key(line), out var was)) differences.Add($"not pinned: {line}");
            else if (was != line) differences.Add($"pinned:   {was}\nmeasured: {line}");
        }
        differences.AddRange(expected.Values.Select(l => $"not measured: {l}"));
        return differences;
    }

    internal static bool HoldsConflict(IEnumerable<string> pinned) => pinned.Any(l => l.StartsWith("<<<<<<< ", StringComparison.Ordinal));

    private static string Key(string line) => line.Split('|', 2)[0];

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "Arcanum.Steamwoven.sln"))) return directory.FullName;
        throw new InvalidOperationException("The repository root (Arcanum.Steamwoven.sln) is not above the test output.");
    }
}
