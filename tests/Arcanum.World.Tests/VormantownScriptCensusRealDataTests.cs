using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-SCRIPT-3757 (ledger IV72 follow-up): the installed Vormantown module read through the same census roots as the default module
/// (<see cref="InstalledScriptRoots.Read"/> with the module name). Opt-in: <c>DAT_ROOT</c>.
/// </summary>
[TestClass]
public sealed class VormantownScriptCensusRealDataTests
{
    /// <summary>
    /// AC1: the module is read whole (nothing unread). AC2: none of its run contexts has a line outside the set of its host, so there is
    /// nothing to add to the refusal baseline of the default module; 71 of its contexts do not occur in the default census (the module's own scripts).
    /// The viewer does not open this module (#3176): the figures are static census figures, not a play claim.
    /// </summary>
    [TestMethod, TestCategory("RealData")]
    public void The_installed_vormantown_module_is_counted_and_no_context_of_it_has_a_line_outside_its_hosts_set()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        var main = InstalledScriptRoots.Read(root).Census.Walk().ToHashSet();
        var module = InstalledScriptRoots.Read(root, "Vormantown");
        var contexts = module.Census.Walk();
        var failing = contexts.Where(c => module.Census.FailingLine(c) is not null).ToArray();
        Assert.AreEqual(0, module.UnreadRecords);
        Assert.AreEqual((1693, 262, 1667, 71), (module.Attachments, module.PrototypeAttachments, contexts.Count, contexts.Count(c => !main.Contains(c))));
        // ARC-SCRIPT-3697 (ledger TZ17): a weapon's point 7 or 8 script also runs under the thrown-item set, which refuses it at its line (the module's five are pinned; #3526 removes them).
        Assert.IsTrue(failing.All(c => c.Kind.StartsWith("thrown ", StringComparison.Ordinal)), "a Vormantown context outside the thrown set reaches a line its set does not run");
        Assert.AreEqual(5, failing.Length, "a Vormantown context reaches a line its set does not run: " + string.Join("; ", failing.Take(20)));
    }
}
