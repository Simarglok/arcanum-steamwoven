using Arcanum.Data.Content;
using Arcanum.Data.Magic;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.SessionSpellSummonCritterTests;

namespace Arcanum.Session.Tests;

/// <summary>
/// The installed Familiar (spell 74, ledger XR10) cast twice with a death between, and what the mend of an older save relies on: only this record writes an NPC flag, and only it makes the creatures of its list.
/// Opt-in (<c>DAT_ROOT</c> = the game folder); numbers only.
/// </summary>
[TestClass]
public sealed class FamiliarRecordRealDataTests
{
    private const int Spell = 74;

    [TestMethod, TestCategory("RealData")]
    public void The_installed_familiar_is_cast_again_after_the_first_one_died()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required for the opt-in familiar record; this is not a synthetic pass.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var spells = SpellData.Open(stack, SpellRecordMode.LikeOriginal, Arcanum.Data.Fixes.DataFixProfile.Original);
        Assert.AreEqual(SpellDataStatus.Read, spells.Status, $"{spells.Refusal}");

        var prototypes = SummonLists.EntriesOf(SummonLists.Familiar).Select(entry => entry.Prototype).ToHashSet();
        for (var number = 0; number < SpellRecord.Count; number++)
            foreach (var component in spells.Data!.Records[number].Components)
            {
                if (component.Data is ObjectFlagData { Field: SessionSpellCaster.NpcFlagsField } flag) Assert.AreEqual((Spell, (uint)SessionSpellCaster.FamiliarNpcFlag, true), (number, flag.Flag, flag.On));
                if (component.Data is SummonData summon) Assert.AreEqual(number == Spell, summon.List == SummonLists.Familiar || prototypes.Contains(summon.Prototype), $"spell {number}");
            }

        // The cost and the willpower are not what this test asks.
        var (owner, caster, _, record) = Setup(SessionSpellRecords.Translate(spells.Data!.Records[Spell] with { Cost = 0, MinimumWillpower = 0 }));
        using var _ = owner;
        Cast(owner, caster, record);
        var first = Made(owner).Single().Entity;
        Assert.AreEqual((SessionSpellCaster.FamiliarSpellFlag, SessionSpellCaster.FamiliarNpcFlag), (owner.QueryObjectFlags(SessionSpellCaster.Hero).SpellSet, owner.QueryObjectFlags(first).NpcSet), Trail(caster));
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ApplyDamage(owner.Version, SessionLifeTarget.Critter(first, new LifeFacts(), default), new LifeDamage { HitPoints = 1000 }).Disposition);
        Cast(owner, caster, record);
        Assert.AreEqual(2, Made(owner).Count, Trail(caster));
        Assert.IsFalse(caster.Log.Any(e => e.Kind == SpellCastEventKind.ComponentNotReady), Trail(caster));
    }
}
