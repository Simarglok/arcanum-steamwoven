using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Tests.Shared;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-DEV-3808 (epic #3540): how many installed scripts use a list of commands and how many of those each admission set runs whole,
/// pinned in a file the test writes itself (<see cref="RealDataPins"/>).</summary>
internal static class ScriptAdmissionPins
{
    /// <summary>Counts the scripts of the installation (<c>DAT_ROOT</c>) that <paramref name="uses"/> selects, per admission set, and compares them with the pins file.</summary>
    /// <param name="path">The pins file, relative to the repository root.</param>
    /// <param name="what">What the selected scripts use, for the file's comment lines and its first line.</param>
    /// <param name="measuredToo">Further counts of the same walk, asked after it.</param>
    /// <param name="inspect">Called with every selected script.</param>
    /// <returns>The counts per set name.</returns>
    public static IReadOnlyDictionary<string, int> Verify(string path, string what, ScriptContent content, Func<ScrProgram, bool> uses,
        IReadOnlyList<(string Name, ScrAdmissionSet Set)> sets, Action<ScrProgram>? inspect = null, Func<IEnumerable<string>>? measuredToo = null)
    {
        var counts = sets.ToDictionary(s => s.Name, _ => 0);
        var selected = 0;
        for (var number = 0; number <= ScrCatalogue.MaxScriptNumber; number++)
        {
            if (content.Script(number) is not { Status: ScriptContentStatus.Read, Program: { } program } || !uses(program)) continue;
            selected++;
            inspect?.Invoke(program);
            foreach (var (name, set) in sets) if (ScrAdmission.Admit(program, set).IsAdmitted) counts[name]++;
        }
        var lines = new List<string> { $"scripts|{selected}" };
        lines.AddRange(sets.Select(s => $"admitted whole by {s.Name}|{counts[s.Name]}"));
        lines.AddRange(measuredToo?.Invoke() ?? []);
        Console.WriteLine($"installed scripts with {what}: {string.Join(", ", lines)}");
        RealDataPins.Verify(path,
        [
            "Written by the viewer test project with ARC_PINS_WRITE=1 from the installed retail game 1.0.7.4 (DAT_ROOT); do not edit by hand.",
            $"scripts: the installed scripts the script reader reads that use {what}.",
            "admitted whole by NAME: how many of them ScrAdmission admits under that set (the hosts' sets by their host, S35 and S36 by their id).",
        ], lines);
        return counts;
    }

    /// <summary>The script content of the installation <c>DAT_ROOT</c> names; the test fails without it.</summary>
    public static ScriptContent OpenInstalled()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in script admission check; this is not a synthetic pass.");
        var discovery = ContentMountPlan.Discover(root!);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        var opened = ContentStack.Open(discovery.Plan!);
        Assert.AreEqual(ContentStackStatus.Ready, opened.Status, opened.Detail);
        return ScriptContent.Over(opened.Stack!);
    }
}
