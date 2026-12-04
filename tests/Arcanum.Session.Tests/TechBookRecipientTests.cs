using Arcanum.Data.Characters;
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
    public void A_recipient_the_host_has_no_values_of_refuses_the_move_whole()
    {
        var host = new Host();
        var (made, book) = Made(host);
        using var owner = made;
        var (revision, books) = (owner.Version.Revision, Books(owner));
        var refused = owner.GiveItemToNpc(owner.Version, Student, book, Accept, scripts: host);
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported), (refused.Disposition, refused.Failure));
        Assert.AreEqual((revision, books), (owner.Version.Revision, Books(owner)));
    }
}
