using Arcanum.Data.Characters;
using Arcanum.Data.Content;
using Arcanum.Data.Objects;
using Arcanum.Data.Scripts;
using Arcanum.Session;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// ARC-SCRIPT-3613 opt-in census (DAT_ROOT = the game folder): the installed script lines that reach what the world host holds for a later frame after a run applied,
/// an NPC's teleport (teleport 44 and fade and teleport 102 of an object that is not the player) and the creation of a critter (create object 52 of an NPC prototype).
/// <c>ARC_HELD_STATE_REPORT</c>, when set, names a text file the rows are written to.
/// </summary>
[TestClass]
public sealed class HeldHostStateCensusRealDataTests
{
    [TestMethod, TestCategory("RealData")]
    public void Installed_scripts_teleport_objects_and_create_critters()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        var found = AreaContentRoot.Discover(Path.Combine(root, "modules", "Arcanum.dat"));
        var opened = ContentStack.OpenShared(found.Plan!);
        using var stack = opened.Stack!;
        var prototypes = ContentPrototypes.Open(stack);
        var report = new List<string>();
        var teleports = new SortedDictionary<ScrFocusKind, SortedSet<int>>();
        var creations = new List<(int Script, int Line, int Prototype)>();
        var computed = 0;
        foreach (var name in content.Names.Names)
        {
            if (content.Script(name.Number) is not { Status: ScriptContentStatus.Read, Program: { } program }) continue;
            foreach (var line in program.Lines)
                foreach (var clause in new[] { line.OnTrue, line.OnFalse })
                {
                    if (clause.Type is ScrCatalogue.Action.Teleport or ScrCatalogue.Action.FadeAndTeleport)
                    {
                        var kind = (ScrFocusKind)clause.Kind(clause.Type == ScrCatalogue.Action.Teleport ? 0 : 3);
                        if (!teleports.TryGetValue(kind, out var scripts)) teleports[kind] = scripts = [];
                        scripts.Add(name.Number);
                        if (kind != ScrFocusKind.Player) report.Add($"teleport: script {name.Number} line {line.Number} object kind {kind}");
                    }
                    if (clause.Type == ScrCatalogue.Action.CreateObject)
                    {
                        if (clause.Kind(0) != (byte)ScrValueKind.Number) { computed++; continue; }
                        var number = clause.Value(0) + AreaPrototypeItems.PrototypeOffset;
                        if (CreatedObjectRows.Critter(prototypes.Read, number, SessionCreatedObject.CritterPrefix + "1", 1, 0, 0).Row is null) continue;
                        creations.Add((name.Number, line.Number, number));
                        report.Add($"create critter: script {name.Number} line {line.Number} prototype {number}");
                    }
                }
        }
        foreach (var (kind, scripts) in teleports) report.Add($"teleport object kind {kind}: {scripts.Count} scripts");
        report.Add($"create critter lines {creations.Count} in {creations.Select(c => c.Script).Distinct().Count()} scripts, computed prototypes {computed}");
        if (Environment.GetEnvironmentVariable("ARC_HELD_STATE_REPORT") is { Length: > 0 } output) File.WriteAllLines(output, report);
        foreach (var row in report) Console.WriteLine(row);
        // The triggerer of a script may be an NPC; the eight attachee scripts name one directly where the script sits on an NPC.
        CollectionAssert.AreEqual(new[] { (ScrFocusKind.Triggerer, 341), (ScrFocusKind.Attachee, 8), (ScrFocusKind.Player, 9) },
            teleports.Select(t => (t.Key, t.Value.Count)).ToArray(), string.Join("\n", report));
        Assert.AreEqual((22, 10, 7), (creations.Count, creations.Select(c => c.Script).Distinct().Count(), computed), string.Join("\n", report));
    }
}
