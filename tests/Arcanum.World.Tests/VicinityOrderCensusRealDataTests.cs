using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-SCRIPT-2975 opt-in census (<c>DAT_ROOT</c>, ledger VL7): the object operands of the installed scripts that name the critter or container vicinity lists (focus kinds 8, 9, 17, 18) outside the loop action, where the
/// first object of the list is taken and its order decides which one. Numbers only: script, line, action type, kind.
/// </summary>
[TestClass]
public sealed class VicinityOrderCensusRealDataTests
{
    private const int LoopAction = 18;

    [TestMethod, TestCategory("RealData")]
    public void The_installed_first_object_reads_of_the_critter_and_container_lists_are_three_lines()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        using var stack = ContentStack.Open(discovery.Plan!).Stack!;
        var rows = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var key in stack.Keys().Where(k => k.EndsWith(".scr", StringComparison.Ordinal)))
        {
            if (ScrProgram.Read(stack.Read(stack.Resolve(key).Winner!).Bytes!).Program is not { } program) continue;
            var script = int.Parse(Path.GetFileNameWithoutExtension(key)[..5], System.Globalization.CultureInfo.InvariantCulture);
            foreach (var line in program.Lines)
                foreach (var (side, clause) in new[] { (ScrClauseSide.Condition, line.Condition), (ScrClauseSide.OnTrue, line.OnTrue), (ScrClauseSide.OnFalse, line.OnFalse) })
                {
                    if (side != ScrClauseSide.Condition && clause.Type == LoopAction || ScrCatalogue.Signature(side, clause.Type) is not { } roles) continue;
                    for (var slot = 0; slot < roles.Count; slot++)
                        if (roles[slot] == ScrOperandRole.Object && (ScrFocusKind)clause.Kind(slot) is ScrFocusKind.EveryoneInVicinity or ScrFocusKind.AnyoneInVicinity or ScrFocusKind.EveryContainerInVicinity or ScrFocusKind.AnyContainerInVicinity)
                            rows.Add(FormattableString.Invariant($"{script} line {line.Number} {side} type {clause.Type} slot {slot} kind {clause.Kind(slot)}"));
                }
        }
        // 1844: float line (23) over any critter (9) at the dialog point; 29017: attack (36) of every critter (8) at the thrown-item points; 2145: toggle item display (127) of every critter (8) at the transfer point.
        CollectionAssert.AreEqual(new[] { "1844 line 3 OnTrue type 23 slot 1 kind 9", "2145 line 33 OnTrue type 127 slot 0 kind 8", "29017 line 1 OnTrue type 36 slot 0 kind 8" }, rows.ToArray());
    }
}
