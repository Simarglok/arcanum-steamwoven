using Arcanum.Presentation.Scenario;
using Arcanum.Simulation.Traps;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// ARC-WORLD-4190 opt-in census (<c>DAT_ROOT</c>, the game folder): every trap of Bessie Toone's mine as the viewer's world holds it: the trap objects (type 17) and every other object whose use script is a trap, each by
/// object type, prototype, script number, trap class, native kind, placed (a world cell), armed (the host reads a trap state) and spotted. Ids and counts only; no game text is read or printed.
/// </summary>
[TestClass]
public sealed class MineTrapCensusRealDataTests
{
    private const string Mine = "bessietoonesmine-fixed";

    [TestMethod, TestCategory("RealData")]
    public void Census_of_the_traps_of_the_mine()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        var world = QuestWorld.Open(root, Mine, QuestWorld.MapStart(root, Mine));
        var rows = world.Area.Snapshot.Objects;
        var lines = new List<string>();
        var others = new List<string>();
        int objects = 0, trapObjects = 0, scripted = 0;
        foreach (var row in rows)
        {
            objects++;
            if (row.Type == 17) trapObjects++;
            if (row.Type is 2 or 17 && AreaUseScriptHost.LoadedSlot(row, 1) is { Script: > 0 } use) others.Add($"type={row.Type} script={use.Script} class={world.Use.TrapState(row)?.Class}");
            var baseline = world.Use.TrapBaseline(row);
            var state = world.Use.TrapState(row);
            if (row.Type != 17 && state is not { Trapped: true }) continue;
            scripted++;
            var native = baseline is { } b ? TrapRules.NativeRun(b.Script, b.HeaderFlags) : null;
            lines.Add($"type={row.Type} proto={row.PrototypeNumber} placed={(row.WorldX is not null && row.WorldY is not null)} script={baseline?.Script} class={state?.Class} armed={state is { Trapped: true }} " +
                $"visual={world.Area.Snapshot.Visuals.Any(v => v.Key.Object == row.Key)} dontDraw={(baseline is { } d && (d.ObjectFlags & TrapRules.DontDrawFlag) != 0)} spotted={state?.Spotted} pc={state?.PlacedByPc} native={(native is { } n ? n.Effect.ToString() : "-")}");
        }
        Console.WriteLine($"ARC-WORLD-4190 mine objects={objects} trapObjects={trapObjects} trapCarriers={scripted}");
        foreach (var group in others.GroupBy(x => x).OrderBy(g => g.Key, StringComparer.Ordinal)) Console.WriteLine($"ARC-WORLD-4190 useScript {group.Key} x{group.Count()}");
        foreach (var line in lines.Order(StringComparer.Ordinal)) Console.WriteLine("ARC-WORLD-4190 " + line);
        // The census as the installed data holds it (retail 1.0.7.4): 6 trap objects and 1 trapped chest, every one placed on a world cell; 5 are armed (the native scripts 30001, 30002 x3, 30006) and
        // 2 carry script 30007, which the original also takes as no trap (its file flags are no trap class, TT8). None is spotted at the start; none has a body until the drawing of a spotted trap lands (#4881).
        Assert.AreEqual(722, objects);
        Assert.AreEqual(6, trapObjects);
        Assert.AreEqual(7, scripted, "trap objects and trapped objects");
        Assert.AreEqual(1, lines.Count(l => l.StartsWith("type=2 ", StringComparison.Ordinal)), "the trapped chest");
        Assert.IsFalse(lines.Any(l => l.Contains("placed=False", StringComparison.Ordinal)), "every trap is on a cell");
        Assert.AreEqual(5, lines.Count(l => l.Contains("armed=True", StringComparison.Ordinal)));
        Assert.AreEqual(2, lines.Count(l => l.Contains("script=30007 class=None armed=False", StringComparison.Ordinal)));
        Assert.IsFalse(lines.Any(l => l.Contains("spotted=True", StringComparison.Ordinal)));
    }
}
