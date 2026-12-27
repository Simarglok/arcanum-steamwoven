using Arcanum.Data.Content;
using Arcanum.Data.Magic;
using Arcanum.Simulation.Magic;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Session.Tests;

/// <summary>Opt-in census (DAT_ROOT = the game folder): the installed records with a Damage component, and for which of them the run can still have something to do when that damage has killed (ledger R6274-1). Numbers only.</summary>
[TestClass]
public sealed class SpellOwnKillCensusRealDataTests
{
    [TestMethod, TestCategory("RealData")]
    public void The_records_whose_run_goes_on_after_a_kill_of_its_own_are_the_listed_ones()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var spells = SpellData.Open(stack, SpellRecordMode.LikeOriginal, Arcanum.Data.Fixes.DataFixProfile.Original);
        Assert.AreEqual(SpellDataStatus.Read, spells.Status, $"{spells.Refusal}");
        var damaging = Enumerable.Range(0, SpellRecord.Count).Select(n => SessionSpellRecords.Translate(spells.Data!.Records[n])).Where(r => r.Components.Any(c => c.Type == SpellComponentType.Damage)).ToArray();
        // The run waits after its damage: for the callback of an eye candy, for its next tick, or for the end of its time.
        static bool Hurts(SessionSpellRecord r, SpellRunAction action) => r.Of(action).Any(c => c.Type == SpellComponentType.Damage);
        static bool Goes(SessionSpellRecord r) => Hurts(r, SpellRunAction.Begin) && (r.Of(SpellRunAction.Begin).Any(c => c.EyeCandy is { Add: true } eye && (eye.Play & SessionSpellCaster.PlayCallback) != 0) || r.Run.MaintainPeriod > 0 || !r.Run.Duration.None) || Hurts(r, SpellRunAction.Maintain);
        int[] Numbers(Func<SessionSpellRecord, bool> which) => [.. damaging.Where(which).Select(r => r.Data.Number)];
        CollectionAssert.AreEqual(GoesOn, Numbers(Goes), string.Join(",", Numbers(Goes)));
        CollectionAssert.AreEqual(Done, Numbers(r => !Goes(r)), string.Join(",", Numbers(r => !Goes(r))));
    }

    private static readonly int[] GoesOn = [11, 22, 27, 34, 129, 130, 171, 175, 176, 179, 185, 198, 199, 200, 201, 205, 219, 220];
    private static readonly int[] Done = [0, 12, 16, 31, 33, 36, 55, 58, 59, 81, 82, 85, 86, 87, 90, 92, 99, 101, 109, 122, 131, 147, 164, 166, 169, 170, 174, 194, 195, 196, 204, 207, 208, 221];
}
