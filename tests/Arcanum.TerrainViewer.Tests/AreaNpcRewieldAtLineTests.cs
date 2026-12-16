using Arcanum.Data.Characters;
using Arcanum.Data.Scripts;
using Arcanum.Session;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-4411 (ledger IAT36): the rewield of an NPC's worn items after a magick or tech point write (the setter 0x4B0980 cases 22 and 23, then 0x465530) with the shown map's use host answering: the walk of the wear slots runs each
/// worn item's wield off (25) and wield on (24) at their lines, every effect group applied as its line runs, so a later script reads what an earlier one did, and the runs read the NPC's effect list as it is then. On main the runs were planned
/// (collected, then committed together), so the wield on read the world before the wield off had applied and an effect the first run put on the NPC was not in the list the next run read.</summary>
public sealed partial class AreaWorldObjectScriptTests
{
    private const int NpcStrengthEffect = 221;

    private static EffectRule? NpcStrengthRules(int number) =>
        number == NpcStrengthEffect ? new(NpcStrengthEffect, true, [new(EffectAttributeKind.Stat, 0, EffectChangeOperator.Add, 1)]) : null;

    private static int[] EightsStored()
    {
        var stored = new int[SessionCritterIndexedWrites.StatCount];
        for (var i = 0; i < 8; i++) stored[i] = 8;
        return stored;
    }

    [TestMethod]
    public void An_npc_rewield_runs_wield_off_then_wield_on_applied_at_their_lines()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, _, wearer) = NpcWieldingDagger(session, content, [(SessionScriptPoint.WieldOff, 977), (SessionScriptPoint.WieldOn, 978)]);
            var (failure, runs) = session.RewieldNpcAtLine(new(1), wearer.Target, ThrowNpc, EightsStored(), items);
            Assert.AreEqual(GameSessionFailure.None, failure);
            Assert.AreEqual(2, runs!.Runs.Count, "wield off, then wield on");
            Assert.IsTrue(runs.AppliedAtLine);
            Assert.AreEqual(0, runs.Runs.Sum(run => run.Run.Effects.States.Count), "nothing was collected: every group applied at its line");
            Assert.IsTrue(items.GlobalFlag(2353), "wield off applied its flag");
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "wield on read the flag wield off had applied");
        });
    }

    [TestMethod]
    public void An_npc_rewield_reads_the_effect_list_an_earlier_run_put_on_it()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, _, wearer) = NpcWieldingDagger(session, content, [(SessionScriptPoint.WieldOff, 975), (SessionScriptPoint.WieldOn, 976)], NpcStrengthRules);
            var (failure, runs) = session.RewieldNpcAtLine(new(1), wearer.Target, ThrowNpc, EightsStored(), items);
            Assert.AreEqual(GameSessionFailure.None, failure);
            Assert.AreEqual(1, session.QueryNpcEffects(wearer.Target)!.Entries.Count(entry => entry.Number == NpcStrengthEffect), "the effect applied at its line");
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "the wield on read the strength the wield off's effect gave (9, not the stored 8)");
        });
    }

    [TestMethod]
    public void An_npc_rewield_with_no_wield_script_runs_nothing()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, _, wearer) = NpcWieldingDagger(session, content, [(SessionScriptPoint.RemoveItem, 961)]);
            var before = session.Version;
            var (failure, runs) = session.RewieldNpcAtLine(new(1), wearer.Target, ThrowNpc, EightsStored(), items);
            Assert.AreEqual((GameSessionFailure.None, null), (failure, runs));
            Assert.AreEqual(before, session.Version);
        });
    }

    // ARC-SCRIPT-4628 (ledger IAT22, IAT49; 0x461CA0): a worn item the hero takes off an NPC moves first, then its wield-off and remove-item scripts apply at their lines over the shown map's use host: the effect the first puts on the NPC is there once and the second reads it.
    [TestMethod]
    public void A_worn_item_taken_from_an_npc_runs_wield_off_then_remove_item_after_the_move_over_the_shown_map()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, _, wearer) = NpcWieldingDagger(session, content, [(SessionScriptPoint.WieldOff, 975), (SessionScriptPoint.RemoveItem, 976)], NpcStrengthRules);
            var taken = session.TakeItemFromNpc(session.Version, ThrowNpc, Grenade, _ => SessionInsertVerdict.Accepted, items, unwield: true, npcWearer: wearer with { Stored = EightsStored() });
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (taken.Disposition, taken.Failure));
            CollectionAssert.AreEqual(new[] { SessionScriptPoint.WieldOff, SessionScriptPoint.RemoveItem }, taken.Scripts.Select(run => run.Point).Where(point => point is SessionScriptPoint.WieldOff or SessionScriptPoint.RemoveItem).ToArray());
            Assert.IsTrue(session.QueryPcInventory().Any(item => item.Entity == Grenade));
            Assert.AreEqual(1, session.QueryNpcEffects(wearer.Target)!.Entries.Count(entry => entry.Number == NpcStrengthEffect), "the effect applied at its line, once");
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "remove item read the strength wield off had given");
        });
    }
}
