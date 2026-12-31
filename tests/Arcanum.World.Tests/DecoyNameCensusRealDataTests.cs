using System.Globalization;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Ai;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>Opt-in (<c>DAT_ROOT</c>): no installed script renames an object into or out of being the decoy, so the AI host may read the name number the record holds and leave a script's rename aside.</summary>
[TestClass]
public sealed class DecoyNameCensusRealDataTests
{
    [TestMethod, TestCategory("RealData")]
    public void No_installed_rename_makes_or_unmakes_the_decoy()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        var census = InstalledScriptRoots.Read(root).Census;
        var rows = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var context in census.Walk())
            if (census.ProgramOf(context.Script) is { } program)
                foreach (var number in ScrAdmission.ReachableLines(program, context.Line))
                {
                    var line = program.Lines[number];
                    foreach (var clause in line.Condition.Type == ScrCatalogue.Condition.True ? [line.OnTrue] : new[] { line.OnTrue, line.OnFalse })
                        if (clause.Type == ScrCatalogue.Action.Rename)
                            rows.Add(string.Create(CultureInfo.InvariantCulture, $"{context.Script}:{number} {(ScrFocusKind)clause.Kind(0)} -> {clause.Kind(1)}:{clause.Value(1)}"));
                }
        Console.WriteLine("installed renames: " + string.Join("; ", rows));
        Assert.IsTrue(rows.Count > 0, "the census reads the renames");
        Assert.IsFalse(rows.Any(row => row.EndsWith(":" + HostilityRules.DecoyName.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)), string.Join("; ", rows));
    }
}
