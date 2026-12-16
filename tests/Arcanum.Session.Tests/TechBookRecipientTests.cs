using Arcanum.Data.Characters;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// ARC-SCRIPT-4009 (ledger IV83, IV84): the book given to an NPC, put into a container and picked up by an NPC. Get stat answers the NPC
// recipient from its stored stats and effect list and 0 for a container, and the effect actions change the NPC's list.
public sealed partial class TechBookScriptTests
{
    private const int NpcIntelligence = 11;
    // The NPC effect lists take an object identity.
    private const string Student = ObjectStateVocabulary.EntityPrefix + "student";

    private static SessionItemCritter Critter(string npc)
    {
        var stored = new int[SessionCritterIndexedWrites.StatCount];
        for (var stat = 0; stat < 8; stat++) stored[stat] = 8;
        stored[Intelligence] = NpcIntelligence;
        stored[26] = 1;
        return new(SessionLifeTarget.Critter(npc, new LifeFacts(), LifeState.Unharmed), stored);
    }

    private static Host KnowingHost(params string[] npcs)
    {
        var host = new Host();
        foreach (var npc in npcs) host.Critters[npc] = Critter(npc);
        return host;
    }

    private static int NpcBooks(GameSessionOwner owner, string npc) =>
        owner.QueryNpcEffects(Critter(npc).Target)!.Entries.Count(effect => effect == new SessionEffect(Expertise, EffectCause.Item));

    // A book a script made (as the talismans are): the session keeps its slots from the prototype's, so its remove-item script runs on every later move.
    private static (GameSessionOwner Owner, string Book) Made(Host host)
    {
        var owner = Owner();
        owner.AttachItemScripts(prototype => prototype == 5700
            ? new SessionPrototypeScript[] { new(SessionScriptPoint.InsertItem, Insert, 0, Counters()), new(SessionScriptPoint.RemoveItem, Remove, 0, Counters()) } : null);
        var made = owner.CreateItemForHero(owner.Version, new(SessionItemType.Generic, 5700, 3700, 33700), Accept, host);
        Assert.AreEqual(GameSessionFailure.None, made.Failure);
        Assert.AreEqual(HeroIntelligence(owner), Books(owner));
        return (owner, made.Item!);
    }

    private static uint? Kept(GameSessionOwner owner, string item) => owner.QueryItemScriptSlot(item, SessionScriptPoint.InsertItem)?.Counters;

    [TestMethod]
    public void A_book_given_to_an_npc_leaves_the_hero_s_list_and_adds_the_npc_s_intelligence_and_comes_back_the_same_way()
    {
        var host = KnowingHost(Student);
        var (made, book) = Made(host);
        using var owner = made;
        var intelligence = HeroIntelligence(owner);

        var given = owner.GiveItemToNpc(owner.Version, Student, book, Accept, scripts: host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (given.Disposition, given.Failure));
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.RemoveItem, book), (SessionScriptPoint.InsertItem, book) }, given.Scripts.Select(run => (run.Point, run.Attachee)).ToArray());
        Assert.AreEqual((0, NpcIntelligence), (Books(owner), NpcBooks(owner, Student)));
        Assert.AreEqual(Counters(NpcIntelligence), Kept(owner, book));
        Assert.AreEqual(intelligence, HeroIntelligence(owner));
        using (var restored = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture()))))
            Assert.AreEqual(NpcIntelligence, NpcBooks(restored, Student));

        var taken = owner.TakeItemFromNpc(owner.Version, Student, book, Accept, host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (taken.Disposition, taken.Failure));
        Assert.AreEqual((intelligence, 0), (Books(owner), NpcBooks(owner, Student)));
    }

    [TestMethod]
    public void A_book_put_into_a_container_reads_0_and_adds_nothing()
    {
        var host = new Host();
        var (made, book) = Made(host);
        using var owner = made;
        var intelligence = HeroIntelligence(owner);

        var put = owner.GiveItemToContainer(owner.Version, "chest", book, Accept, scripts: host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (put.Disposition, put.Failure));
        Assert.AreEqual((0, Counters(0)), (Books(owner), Kept(owner, book)));

        var taken = owner.LootItem(owner.Version, "chest", book, Accept, host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (taken.Disposition, taken.Failure));
        Assert.AreEqual(intelligence, Books(owner));
    }

    [TestMethod]
    public void A_book_an_npc_picks_up_from_the_ground_adds_the_npc_s_intelligence()
    {
        using var owner = Owner();
        var picked = owner.PickUpItemByNpc(owner.Version, Student, "tome", Accept, scripts: KnowingHost(Student));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (picked.Disposition, picked.Failure));
        Assert.AreEqual((0, NpcIntelligence), (Books(owner), NpcBooks(owner, Student)));
    }

    [TestMethod]
    public void A_recipient_the_host_has_no_values_of_keeps_the_give_and_names_the_failure()
    {
        var host = new Host();
        var (made, book) = Made(host);
        using var owner = made;
        var (revision, books) = (owner.Version.Revision, Books(owner));
        var refused = owner.GiveItemToNpc(owner.Version, Student, book, Accept, scripts: host);
        // The give is made before the script runs (IAD4): a run the session cannot finish keeps it and names the failure.
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.ItemScriptUnsupported), (refused.Disposition, refused.Failure));
        Assert.IsTrue(owner.Version.Revision > revision);
        // ARC-SCRIPT-4671: the hero's remove-item run was finished before the recipient's failing one.
        Assert.AreEqual((0, 0), (Books(owner), NpcBooks(owner, Student)), "the remove-item run took the hero's bonus; the failed run gave the recipient none");
    }

    [TestMethod]
    public void A_recipient_s_full_list_and_a_read_after_a_change_of_its_stat_fail_after_the_give()
    {
        var host = KnowingHost(Student);
        var (made, book) = Made(host);
        using var owner = made;
        // The list the NPC was loaded with leaves room for fewer entries than its intelligence.
        var full = Enumerable.Repeat(new SessionEffect(Strength, EffectCause.Spell), SessionNpcEffectLimits.MaxEntries - 1).ToArray();
        var known = Critter(Student);
        host.Critters[Student] = known with { Target = SessionLifeTarget.Critter(Student, new LifeFacts(), LifeState.Unharmed, full) };
        var given = owner.GiveItemToNpc(owner.Version, Student, book, Accept, scripts: host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.EffectCapacityExceeded, 0), (given.Disposition, given.Failure, NpcBooks(owner, Student)));

        var reading = KnowingHost(Student);
        var (again, second) = Made(reading);
        using var other = again;
        reading.Programs[Insert] = Program(
            Do(C(ScrCatalogue.Action.AddEffect, (Triggerer, 0), N(Raise), N(5))),
            Do(C(ScrCatalogue.Action.GetStat, (Number, Intelligence), (Triggerer, 0), (Counter, 0))),
            Do(C(ScrCatalogue.Action.ReturnRunDefault)));
        given = other.GiveItemToNpc(other.Version, Student, second, Accept, scripts: reading);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.ItemScriptUnsupported, 0), (given.Disposition, given.Failure, NpcBooks(other, Student)));
    }

    [TestMethod]
    public void A_move_with_two_sets_of_runs_answers_no_npc_but_its_wearer_and_the_other_line_fails()
    {
        var host = KnowingHost(Student);
        using var owner = Owner();
        // The hero's gold pile carries the book's insert-item script, which a gift of coins runs with the NPC as the triggerer before the new pile's own runs.
        owner.AttachItemScripts(prototype => prototype == SessionHeroGrid.GoldPrototype
            ? new SessionPrototypeScript[] { new(SessionScriptPoint.InsertItem, Insert, 0, Counters()) } : null);
        var (revision, gold) = (owner.Version.Revision, owner.QueryGold());
        Assert.IsTrue(gold > 1, "the fixture's hero has coins to give");
        var refused = owner.GiveGoldToNpc(owner.Version, Student, 1, new(SessionItemType.Gold, SessionHeroGrid.GoldPrototype, 3200, 33200), Accept, host);
        // ARC-SCRIPT-4058: the unanswered line fails alone, so the move commits.
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (refused.Disposition, refused.Failure));
        Assert.AreEqual((revision + 1, gold - 1, 0), (owner.Version.Revision, owner.QueryGold(), NpcBooks(owner, Student)));
    }
}
