using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Scripting.Tests.Scr.ScrItemEffectTests;
using static Arcanum.Scripting.Tests.Scr.ScrTestPrograms;

namespace Arcanum.Scripting.Tests.Scr;

/// <summary>ARC-SCRIPT-4041 (ledger IV115, IV116) opt-in (DAT_ROOT): the two installed wield pairs whose wield-off call-exes the adding
/// loop's goto, run with the counters of their installed attachments on a wearer with full power ratio: what the wield adds and the
/// unwield leaves, in both rule modes. The second pair's attachments (items 8065, 8081, 8093, 8101, 8311) hold zero counters.</summary>
[TestClass]
public sealed class ScrHelmetUnwieldRealDataTests
{
    [TestMethod, TestCategory("RealData")]
    [DataRow(30293, 30294, 0x00D80400u, 4, 4)]
    [DataRow(30303, 28005, 0u, 0, 0)]
    public void An_installed_short_call_leaves_effects_only_in_Original(int wieldOn, int wieldOff, uint counters, int repeated, int left)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in installed wield pair check; this is not a synthetic pass."); return; }
        using var content = ScriptContent.Open(ContentMountPlan.Discover(root).Plan!).Content!;
        ScrProgram on = content.Script(wieldOn).Program!, off = content.Script(wieldOff).Program!;
        var item = new ScrObjectRef(1, "kit:3");

        foreach (var rules in new[] { ScrRuleProfile.Steamwoven, ScrRuleProfile.Original })
        {
            var host = new FakeHost();
            host.Attach(item, 24, wieldOn, on, counters: counters);
            host.Attach(item, 25, wieldOff, off, counters: counters);
            var asking = new ItemHost(host) { Ratios = { [(item, Pc)] = 100 } };
            var options = new ScrRunOptions { Admission = ScrAdmissionSet.S14, Rules = rules };
            var wield = ScrDispatcher.RunObject(new(24, item, Pc, null), asking, options);
            if (wield.Effects.Writeback is { } written) host.Slots[(item, 24)] = written.Slot;
            var unwield = ScrDispatcher.RunObject(new(25, item, Pc, null), asking, options);

            var held = wield.Effects.EffectChanges.Where(c => c.Change == ScrEffectChange.Add).Select(c => c.Effect).ToList();
            Assert.AreEqual(repeated, held.Count(effect => effect == 216), "the adding loop's effects");
            foreach (var removed in unwield.Effects.EffectChanges.Where(c => c.Change == ScrEffectChange.Remove)) held.Remove(removed.Effect);
            var expected = rules == ScrRuleProfile.Steamwoven ? 0 : left;
            CollectionAssert.AreEqual(Enumerable.Repeat(216, expected).ToArray(), held.ToArray(), $"{rules.Name}: what the unwield leaves");
        }
    }
}
