using Arcanum.Data.Content;
using Arcanum.Data.Magic;
using Arcanum.Simulation.Magic;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Session.Tests;

/// <summary>Opt-in census (DAT_ROOT = the game folder): the installed records that raise, which of them last on after it, and the ones that lie on a body (ledger R6856-1). Numbers only.</summary>
[TestClass]
public sealed class SpellRaiseCensusRealDataTests
{
    private const uint SpokenWithDead = 0x2000000;

    [TestMethod, TestCategory("RealData")]
    public void The_records_that_raise_heal_in_full_and_three_of_them_last_on()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var spells = SpellData.Open(stack, SpellRecordMode.LikeOriginal, Arcanum.Data.Fixes.DataFixProfile.Original);
        Assert.AreEqual(SpellDataStatus.Read, spells.Status, $"{spells.Refusal}");
        var records = Enumerable.Range(0, SpellRecord.Count).Select(n => spells.Data!.Records[n]).ToArray();
        static DamageData[] Raises(SpellRecord r) => [.. r.Components.Where(c => c.Type == SpellComponentType.Heal).Select(c => c.Data).OfType<DamageData>().Where(d => (d.Flags & SpellDamageFlags.Raise) != 0)];
        static bool Lasts(SpellRecord r) => SessionSpellRecords.Translate(r).Run is var run && (run.MaintainPeriod > 0 || !run.Duration.None);
        void Are(int[] expected, Func<SpellRecord, bool> which)
        {
            int[] found = [.. records.Where(which).Select(r => r.Number)];
            CollectionAssert.AreEqual(expected, found, string.Join(",", found));
        }
        Are([58, 64, 100, 109, 121, 190, 194], r => Raises(r).Length > 0);
        // A full heal always changes a dead critter, so no installed raise is a step that changes nothing.
        Are([], r => Raises(r).Any(d => (d.Flags & SpellDamageFlags.Full) == 0));
        Are([58, 109, 194], r => Raises(r).Length > 0 && Lasts(r));
        Are([56, 136, 216], r => (r.SpellFlagsSet & SpokenWithDead) != 0 && Lasts(r));
    }
}
