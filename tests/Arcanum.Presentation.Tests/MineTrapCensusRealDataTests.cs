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
        var tagged = new List<(int Script, int Tag, int X, int Y)>();
        int objects = 0, trapObjects = 0, scripted = 0;
        foreach (var row in rows)
        {
            objects++;
            if (row.Type == 17) trapObjects++;
            if (row.Type is 2 or 17 && AreaUseScriptHost.LoadedSlot(row, 1) is { Script: > 0 } use) others.Add($"type={row.Type} script={use.Script} class={world.Use.TrapState(row)?.Class}");
            if (AreaUseScriptHost.LoadedSlot(row, 1) is { Script: TrapEffectRules.ShooterScript or 30002 } own && row.WorldX is { } wx && row.WorldY is { } wy)
                tagged.Add((own.Script, unchecked((int)(own.Counters >> 16)) & 0xFF, (int)wx, (int)wy));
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
        foreach (var t in tagged.OrderBy(t => t.Script).ThenBy(t => t.Tag)) Console.WriteLine($"ARC-WORLD-4190 tag script={t.Script} tag={t.Tag} at={t.X},{t.Y}");
        // Each 30002 trap shoots from a 30007 object with the same tag (TT12); the two 30007 objects are those shooters, three traps share them. Every trap has one within 10 cells (the shooter search's rectangle is screen-sized).
        foreach (var trap in tagged.Where(t => t.Script == 30002))
            Assert.IsTrue(tagged.Any(t => t.Script == TrapEffectRules.ShooterScript && t.Tag == trap.Tag && Math.Max(Math.Abs(t.X - trap.X), Math.Abs(t.Y - trap.Y)) <= 10), $"a shooter for the trap at {trap.X},{trap.Y}");
        Assert.AreEqual(3, tagged.Count(t => t.Script == 30002));
        Assert.AreEqual(2, tagged.Count(t => t.Script == TrapEffectRules.ShooterScript));
        // The census as the installed data holds it (retail 1.0.7.4): 6 trap objects and 1 trapped chest, every one placed on a world cell; 5 are armed (the native scripts 30001, 30002 x3, 30006) and
        // 2 carry script 30007, which has no trap file flag, so neither the original nor the host reads a trap there (the interpreter runs it as an ordinary script, TT8); they are the shooters of the three 30002 traps (tag 0, TT12). None is spotted at the start; none has a body until the drawing of a spotted trap lands (#4881).
        Assert.AreEqual(722, objects);
        Assert.AreEqual(6, trapObjects);
        Assert.AreEqual(7, scripted, "trap objects and trapped objects");
        Assert.AreEqual(1, lines.Count(l => l.StartsWith("type=2 ", StringComparison.Ordinal)), "the trapped chest");
        Assert.IsFalse(lines.Any(l => l.Contains("placed=False", StringComparison.Ordinal)), "every trap is on a cell");
        Assert.AreEqual(5, lines.Count(l => l.Contains("armed=True", StringComparison.Ordinal)));
        Assert.AreEqual(2, lines.Count(l => l.Contains("script=30007 class=None armed=False", StringComparison.Ordinal)));
        Assert.IsFalse(lines.Any(l => l.Contains("spotted=True", StringComparison.Ordinal)));
    }

    /// <summary>
    /// ARC-RENDER-4881 (opt-in <c>DAT_ROOT</c>): each of the mine's six trap objects (stored don't-draw) has its prototype body in the area data, the view hides it until the spot mark is recorded, and shows it at once after
    /// the mark and after a save and load of the session.
    /// </summary>
    [TestMethod, TestCategory("RealData")]
    public void The_six_trap_objects_have_bodies_and_appear_when_spotted()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in check; this is not a synthetic pass."); return; }
        QuestWorld world; try { world = QuestWorld.Open(root, Mine, QuestWorld.MapStart(root, Mine)); } catch (Arcanum.Data.Area.AreaIncompleteException e) { Assert.Fail(string.Join(" | ", e.Report.Issues)); return; }
        var traps = world.Area.Snapshot.Objects.Where(r => r.Type == 17).ToArray();
        Assert.AreEqual(6, traps.Length);
        foreach (var trap in traps) Assert.IsTrue(world.Area.Snapshot.Visuals.Any(v => v.Key.Object == trap.Key), "a body for the trap at " + trap.WorldX + "," + trap.WorldY);
        var session = world.Session;
        var targets = world.ObjectTargetsNow()!;
        Assert.AreEqual(6, traps.Count(t => targets.Undrawn(session).Contains(t.Key)), "unspotted: all six undrawn");
        var first = traps.First(t => world.Use.TrapState(t) is { Trapped: true });
        var baseline = world.Use.TrapBaseline(first)!.Value;
        Assert.AreEqual(Arcanum.Session.GameSessionDisposition.Changed,
            session.MarkTrapSpotted(session.Version, AreaUseScriptHost.Trapped(first), baseline, Arcanum.Simulation.Traps.TrapObserver.Player).Disposition);
        var drawn = targets.Undrawn(session);
        Assert.IsFalse(drawn.Contains(first.Key), "spotted: drawn");
        Assert.AreEqual(5, traps.Count(t => drawn.Contains(t.Key)), "the other five stay undrawn");
        Assert.IsFalse(world.ObjectTargetsNow()!.Undrawn(session).Contains(first.Key), "and the mark holds");
    }
}
