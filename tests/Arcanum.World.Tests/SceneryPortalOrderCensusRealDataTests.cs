using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-SCRIPT-2976 opt-in census (<c>DAT_ROOT</c>, ledger VL8): the object operands of the installed scripts that name the scenery or portal vicinity lists (focus kinds 15, 16, 19, 20). Numbers only: script, line, action type, kind.
/// </summary>
[TestClass]
public sealed class SceneryPortalOrderCensusRealDataTests
{
    private const int LoopAction = 18;

    [TestMethod, TestCategory("RealData")]
    public void The_installed_scenery_and_portal_list_reads_are_all_loops()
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
                    if (ScrCatalogue.Signature(side, clause.Type) is not { } roles) continue;
                    for (var slot = 0; slot < roles.Count; slot++)
                        if (roles[slot] == ScrOperandRole.Object && (ScrFocusKind)clause.Kind(slot) is ScrFocusKind.EverySceneryInVicinity or ScrFocusKind.AnySceneryInVicinity or ScrFocusKind.EveryPortalInVicinity or ScrFocusKind.AnyPortalInVicinity)
                            rows.Add(FormattableString.Invariant($"{script} line {line.Number} {side} type {clause.Type} slot {slot} kind {clause.Kind(slot)}{(side != ScrClauseSide.Condition && clause.Type == LoopAction ? " LOOP" : "")}"));
                }
        }
        // Every use is a loop action over the list (91 operand rows of the installed scripts); no first-object read names these kinds, so the order decides which objects a capped or order-dependent loop meets first.
        Assert.AreEqual(91, rows.Count);
        Assert.IsTrue(rows.All(r => r.EndsWith(" LOOP", StringComparison.Ordinal)));
    }
}
