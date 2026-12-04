using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.TerrainViewer.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// ARC-SCRIPT-4090 opt-in pin (DAT_ROOT = the game folder, ledger IAR4, IAD2): the installed script with a line that reads a reaction and can be reached after a line that changes
/// it, and the dying script that reaches it.
/// </summary>
[TestClass]
public sealed class ImmediateReactionRealDataTests
{
    [TestMethod, TestCategory("RealData")]
    public void The_one_installed_reaction_read_after_a_change_is_1961_from_the_dying_script_2866()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        var readers = new List<int>();
        for (var number = 1; number <= 99999; number++)
        {
            if (content.Script(number) is not { Status: ScriptContentStatus.Read, Program: { } program }) continue;
            foreach (var line in program.Lines)
                foreach (var action in new[] { line.OnTrue, line.OnFalse })
                    if (action.Type is ScrCatalogue.Action.SetReaction or ScrCatalogue.Action.AdjustReaction && !readers.Contains(number)
                        && ScrAdmission.ReachableLines(program, line.Number + 1).Any(later => program.Lines[later] is var next
                            && (next.OnTrue.Type == ScrCatalogue.Action.GetReaction || next.OnFalse.Type == ScrCatalogue.Action.GetReaction)))
                        readers.Add(number);
        }
        // Script 1000 changes a reaction and reads one on other lines of the file, but every path from a change ends in a dialog action or a return first (ARC-SCRIPT-4092, IAD2).
        CollectionAssert.AreEqual(new[] { 1961 }, readers);
        var read = content.Script(1961).Program!;
        Assert.AreEqual(ScrCatalogue.Action.AdjustReaction, read.Lines[29].OnTrue.Type);
        Assert.AreEqual(ScrCatalogue.Action.GetReaction, read.Lines[30].OnTrue.Type);
        var caller = content.Script(2866).Program!;
        var call = caller.Lines[4].OnTrue;
        Assert.AreEqual((ScrCatalogue.Action.CallScript, 1961, 29), (call.Type, call.Value(0), call.Value(1)));
        var dying = InteriorLoads.Load(root, "crematorium-lev 1")!.Destinations!.Values
            .Select(destination => (destination.Name, Load: InteriorLoads.Load(root, destination.Name))).Where(map => map.Load is not null)
            .SelectMany(map => map.Load!.Snapshot.Objects.GroupBy(Arcanum.World.AreaUseScriptHost.EntityId).Select(g => g.First())
                .Where(row => Arcanum.World.AreaUseScriptHost.LoadedSlot(row, ScrPoint.Dying) is { Script: 2866 }).Select(row => $"{map.Name} type {row.Type}"))
            .ToArray();
        Console.WriteLine("IMMEDIATE-REACTION|" + string.Join("; ", dying));
        Assert.IsTrue(dying.Length > 0, "a placed object dies into 2866");
    }
}
