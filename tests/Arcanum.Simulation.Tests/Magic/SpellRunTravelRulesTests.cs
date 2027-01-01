using Arcanum.Simulation.Magic;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Simulation.Tests.Magic;

// ARC-MAGIC-058 (MT9b, ledger MX1-MX6; 0x44F7A0): which runs go with the player's change of map. Objects and runs are invented.
[TestClass]
public sealed class SpellRunTravelRulesTests
{
    private static readonly SpellRunObject Hero = new("pc", SpellObjectFacts.PcType), Friend = new("oid:friend", SpellObjectFacts.NpcType), Stranger = new("oid:stranger", SpellObjectFacts.NpcType);
    private static readonly SpellRunObject Wand = new("oid:wand", 10), LeftWand = new("oid:left-wand", 10), Rock = new("oid:rock", 3);

    private static SpellRun Run(int id, SpellRunObject? source, SpellRunObject? parent, SpellRunObject? target, SpellRunObject? other = null, SpellRunFlags flags = SpellRunFlags.Active) =>
        new(id, 1, SpellRunAction.Maintain, source, parent, SpellLocation.None, target, SpellLocation.None, other, flags);

    private static bool Travels(string id) => id is "pc" or "oid:friend" or "oid:wand";

    private static IEnumerable<string> NoSummoned(SpellRun run) => [];

    private static int[] Left(params SpellRun[] runs) => runs.Where(run => !SpellRunTravelRules.Goes(run, Travels, NoSummoned)).Select(run => run.Id).ToArray();

    [TestMethod]
    public void A_run_whose_source_parent_and_target_all_travel_goes_and_any_other_ends()
    {
        CollectionAssert.AreEqual(Array.Empty<int>(), Left(Run(0, Hero, Hero, Hero), Run(1, Hero, Hero, Friend)));
        CollectionAssert.AreEqual(new[] { 2, 3, 4 }, Left(Run(2, Hero, Hero, Stranger), Run(3, Stranger, Hero, Hero), Run(4, Hero, Stranger, Hero)), "target, source and parent each decide");
    }

    [TestMethod]
    public void A_run_naming_no_object_goes_and_a_parent_that_is_the_source_is_tested_once()
    {
        CollectionAssert.AreEqual(Array.Empty<int>(), Left(Run(0, null, null, null)), "a null handle passes every test");
        CollectionAssert.AreEqual(Array.Empty<int>(), Left(Run(1, null, null, Friend)));
        CollectionAssert.AreEqual(new[] { 2 }, Left(Run(2, Stranger, Stranger, null)), "the source that stays decides, whatever the parent");
        CollectionAssert.AreEqual(new[] { 3 }, Left(Run(3, null, Stranger, null)), "a parent with no source is tested on its own");
    }

    [TestMethod]
    public void The_other_object_is_not_tested_and_a_run_not_in_use_goes()
    {
        CollectionAssert.AreEqual(Array.Empty<int>(), Left(Run(0, Hero, Hero, Hero, other: Stranger)), "0x44F7A0 never reads +0xE8");
        CollectionAssert.AreEqual(Array.Empty<int>(), Left(Run(1, Stranger, Stranger, Stranger, flags: SpellRunFlags.None)), "a free slot is skipped");
    }

    [TestMethod]
    public void An_item_is_tested_by_itself_and_not_by_the_runs_parent()
    {
        CollectionAssert.AreEqual(Array.Empty<int>(), Left(Run(0, Wand, Hero, null), Run(1, Hero, Hero, Wand)), "an item a traveller holds is on the list");
        CollectionAssert.AreEqual(new[] { 2, 3, 4 }, Left(Run(2, LeftWand, Hero, null), Run(3, Hero, Hero, LeftWand), Run(4, LeftWand, LeftWand, null)), "an item that lies about or is held by someone who stays is not, whoever cast");
        CollectionAssert.AreEqual(new[] { 5 }, Left(Run(5, Rock, Hero, Hero)), "a scenery source stays behind");
    }

    [TestMethod]
    public void Both_object_lists_are_tested()
    {
        var run = Run(3, Hero, Hero, Hero);
        Assert.IsTrue(SpellRunTravelRules.Goes(run, Travels, _ => ["oid:friend"]));
        Assert.IsFalse(SpellRunTravelRules.Goes(run, Travels, _ => ["oid:friend", "oid:imp"]), "a summoned critter that stays ends the run");
        CollectionAssert.AreEqual(Array.Empty<int>(), Left(run with { ObjectList = new([Friend, Hero]) }), "every listed object travels");
        CollectionAssert.AreEqual(new[] { 3 }, Left(run with { ObjectList = new([Friend, Stranger]) }), "a listed object that stays ends the run");
    }
}
