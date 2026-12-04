using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.CreatedItemScriptTests;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.InsertItemScriptTests;
using static Arcanum.Session.Tests.InventoryStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// ARC-SCRIPT-4002 (ledger IV76-IV78; IE1, IE3, IF10): the moves of a script-made item run the get, insert-item and remove-item scripts it inherits from its prototype, as a map item's moves run
// its row's: the take back from an NPC, the loot of a container, the hero's pickup from the ground and an NPC's. Over the synthetic seed of InventoryStateTests; script numbers and texts are invented.
[TestClass]
public sealed class MadeItemMoveScriptTests
{
    private const int Proto = 5700, RemoveScript = 707;
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;
    private static readonly SessionItemKind Trinket = new(SessionItemType.Generic, Proto, 3700, 33700);

    private static (GameSessionOwner Owner, Host Host) Made(bool get = false)
    {
        var owner = CreateWith(HalfElf());
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, Seed()).Failure);
        var points = new List<SessionPrototypeScript> { new(SessionScriptPoint.InsertItem, InsertScript, 0, 0), new(SessionScriptPoint.RemoveItem, RemoveScript, 0, 0) };
        if (get) points.Add(new(SessionScriptPoint.Get, GetScript, 0, 0));
        owner.AttachItemScripts(prototype => prototype == Proto ? points : null);
        var host = new Host(owner);
        host.Programs[RemoveScript] = Program(C(ScrCatalogue.Action.PrintLine, (Number, 7), (Number, 0)), C(ScrCatalogue.Action.ReturnRunDefault));
        Assert.AreEqual("made:1", owner.CreateItemForHero(owner.Version, Trinket, Accept, host).Item);
        return (owner, host);
    }

    private static (int Point, string Attachee)[] Runs(InventoryMutationResult result) => result.Scripts.Select(run => (run.Point, run.Attachee)).ToArray();

    // The line a run prints tells who read it: the hero's variant or an NPC's, as the triggerer is.
    private static string[] Lines(InventoryMutationResult result) => result.Messages.Select(message => message.Text).ToArray();

    private static string Pc => SessionEventKinds.PlayerEntity;

    private static SessionGridMoveItem Dropping => new(Trinket, false, [SessionScriptPoint.RemoveItem]);

    [TestMethod]
    public void A_made_item_taken_back_from_an_npc_runs_its_remove_item_script_then_its_insert_item_script()
    {
        var (owner, host) = Made();
        using var session = owner;
        Assert.AreEqual(GameSessionFailure.None, owner.GiveItemToNpc(owner.Version, "virgil", "made:1", Accept, scripts: host).Failure);
        var revision = owner.Version.Revision;
        var refused = owner.TakeItemFromNpc(owner.Version, "virgil", "made:1", Accept);
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, revision), (refused.Disposition, refused.Failure, owner.Version.Revision), "without a host the move is refused, never made with the scripts skipped");
        var taken = owner.TakeItemFromNpc(owner.Version, "virgil", "made:1", Accept, host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (taken.Disposition, taken.Failure));
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.Transfer, Pc), (SessionScriptPoint.RemoveItem, "made:1"), (SessionScriptPoint.InsertItem, "made:1") }, Runs(taken));
        Assert.AreEqual((2, "hero reads 6"), (Lines(taken).Length, Lines(taken)[1]), "both runs' lines apply with the move; the insertion reads as the hero");
        Assert.IsNotNull(taken.InsertScript);
    }

    [TestMethod]
    public void A_made_item_looted_from_a_container_runs_the_same_two_scripts()
    {
        var (owner, host) = Made();
        using var session = owner;
        Assert.AreEqual(GameSessionFailure.None, owner.TransferNamedItem(owner.Version, null, "chest", Trinket.Name, Accept, host).Failure);
        var looted = owner.LootItem(owner.Version, "chest", "made:1", Accept, host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (looted.Disposition, looted.Failure));
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.Transfer, Pc), (SessionScriptPoint.RemoveItem, "made:1"), (SessionScriptPoint.InsertItem, "made:1") }, Runs(looted));
    }

    [TestMethod]
    public void A_made_item_picked_up_from_the_ground_runs_its_get_then_its_insert_item_script()
    {
        var (owner, host) = Made(get: true);
        using var session = owner;
        Assert.AreEqual(GameSessionFailure.None, owner.DropHeroItem(owner.Version, "made:1", Dropping, host).Failure);
        var revision = owner.Version.Revision;
        var refused = owner.PickUpItem(owner.Version, "made:1", Accept);
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, revision), (refused.Disposition, refused.Failure, owner.Version.Revision));
        var picked = owner.PickUpItem(owner.Version, "made:1", Accept, host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, "made:1"), (picked.Disposition, picked.Failure, picked.Item));
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.Get, "made:1"), (SessionScriptPoint.InsertItem, "made:1") }, Runs(picked));
        CollectionAssert.AreEqual(new[] { "hero reads 5", "hero reads 6" }, Lines(picked));
        Assert.AreEqual(SessionObjectPlace.HeroPack, owner.QueryObject("made:1")!.Place);
    }

    [TestMethod]
    public void A_get_script_that_skips_the_default_leaves_the_made_item_on_the_ground()
    {
        var (owner, host) = Made(get: true);
        using var session = owner;
        Assert.AreEqual(GameSessionFailure.None, owner.DropHeroItem(owner.Version, "made:1", Dropping, host).Failure);
        host.Programs[GetScript] = Program(C(ScrCatalogue.Action.ReturnSkipDefault));
        var declined = owner.PickUpItem(owner.Version, "made:1", Accept, host);
        Assert.AreEqual((int?)SessionScriptPoint.Get, declined.DeclinedBy);
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.Get, "made:1") }, Runs(declined), "no insert-item script");
        Assert.AreEqual(SessionObjectPlace.Ground, owner.QueryObject("made:1")!.Place);
    }

    [TestMethod]
    public void A_refused_insert_check_or_an_unappliable_insert_script_leaves_the_made_item_on_the_ground()
    {
        var (owner, host) = Made();
        using var session = owner;
        Assert.AreEqual(GameSessionFailure.None, owner.DropHeroItem(owner.Version, "made:1", Dropping, host).Failure);
        var revision = owner.Version.Revision;
        var heavy = owner.PickUpItem(owner.Version, "made:1", _ => SessionInsertVerdict.TooHeavy, host);
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.InsertRefused, 0), (heavy.Disposition, heavy.Failure, heavy.Scripts.Count));
        host.Programs[InsertScript] = Program(C(ScrCatalogue.Action.AddEffect, ((byte)0, 0), (Number, 50), (Number, 5)), C(ScrCatalogue.Action.ReturnRunDefault));
        var refused = owner.PickUpItem(owner.Version, "made:1", Accept, host);
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, revision), (refused.Disposition, refused.Failure, owner.Version.Revision));
        Assert.AreEqual(SessionObjectPlace.Ground, owner.QueryObject("made:1")!.Place);
    }

    [TestMethod]
    public void An_npc_that_picks_a_made_item_up_runs_its_get_and_insert_item_scripts_with_itself_as_the_triggerer()
    {
        var (owner, host) = Made(get: true);
        using var session = owner;
        Assert.AreEqual(GameSessionFailure.None, owner.DropHeroItem(owner.Version, "made:1", Dropping, host).Failure);
        var picked = owner.PickUpItemByNpc(owner.Version, "virgil", "made:1", Accept, scripts: host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (picked.Disposition, picked.Failure));
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.Get, "made:1"), (SessionScriptPoint.InsertItem, "made:1") }, Runs(picked));
        CollectionAssert.AreEqual(new[] { "npc reads 5", "npc reads 6" }, Lines(picked));
    }
}
