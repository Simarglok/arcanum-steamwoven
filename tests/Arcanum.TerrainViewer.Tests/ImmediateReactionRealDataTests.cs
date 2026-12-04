using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.TerrainViewer.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// ARC-SCRIPT-4090 opt-in pin (DAT_ROOT = the game folder, ledger IAR4): the installed scripts that read a reaction after changing it in the same file, and the dying
/// script that reaches the one of them an object point runs.
/// </summary>
[TestClass]
public sealed class ImmediateReactionRealDataTests
{
    [TestMethod, TestCategory("RealData")]
    public void The_installed_reaction_read_after_a_change_an_object_point_reaches_is_1961_from_the_dying_script_2866()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        var readers = new List<int>();
        for (var number = 1; number <= 99999; number++)
        {
            if (content.Script(number) is not { Status: ScriptContentStatus.Read, Program: { } program }) continue;
            var changed = false;
            foreach (var line in program.Lines)
                foreach (var action in new[] { line.OnTrue, line.OnFalse })
                {
                    if (action.Type is ScrCatalogue.Action.SetReaction or ScrCatalogue.Action.AdjustReaction) changed = true;
                    if (changed && action.Type == ScrCatalogue.Action.GetReaction && !readers.Contains(number)) readers.Add(number);
                }
        }
        // 1000 is held at the dialog point (the dialog host's runs); 1961 is the one an object-point run of the use host reaches, from its line 29.
        CollectionAssert.AreEqual(new[] { 1000, 1961 }, readers);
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
