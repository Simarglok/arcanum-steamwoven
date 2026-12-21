using Arcanum.Data.Scripts;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.InsertItemScriptTests;
using static Arcanum.Session.Tests.InventoryStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// ARC-SCRIPT-4011 (ledger IV86-IV88; IE1, IE3, IF10): a map item the hero gave or dropped runs the get, insert-item and remove-item scripts of its seed row on the way back. Over the synthetic seed of
// InventoryStateTests, whose ground "cog" is given an insert-item and a remove-item script; script numbers and texts are invented.
[TestClass]
public sealed class MapItemWayBackScriptTests
{
    private const int InsertOfCog = 801, RemoveOfCog = 802, InsertOfGlove = 803;
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;
    private static readonly SessionItemKind Cog = Facts(SessionItemType.Generic, 5600).Kind;

    private static (GameSessionOwner Owner, CogHost Host) Held(bool gloveClearsItself = false, bool removeOnlyCog = false)
    {
        var owner = CreateWith(HalfElf());
        var seed = Seed();
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, seed with
        {
            Items = [.. seed.Items.Select(item => item.Entity == "cog"
                ? item with { Facts = Facts(SessionItemType.Generic, 5600, scripts: removeOnlyCog ? [SessionScriptPoint.RemoveItem] : [SessionScriptPoint.InsertItem, SessionScriptPoint.RemoveItem]) } : item)],
        }).Failure);
        var host = new CogHost(owner) { ClearsItself = gloveClearsItself, RemoveOnlyCog = removeOnlyCog };
        var picked = owner.PickUpItem(owner.Version, "cog", Accept, host);
        Assert.AreEqual(GameSessionFailure.None, picked.Failure);
        CollectionAssert.AreEqual(removeOnlyCog ? [] : new[] { (SessionScriptPoint.InsertItem, "cog") }, Runs(picked));
        return (owner, host);
    }

    private static (int Point, string Attachee)[] Runs(InventoryMutationResult result) =>
        result.Scripts.Where(run => run.Point != SessionScriptPoint.Transfer).Select(run => (run.Point, run.Attachee)).ToArray();

    private static string[] Lines(InventoryMutationResult result) => result.Messages.Select(message => message.Text).ToArray();

    private static SessionGridMoveItem Dropping => new(Cog, false, [SessionScriptPoint.RemoveItem]);

    private static readonly (int, string)[] RemoveThenInsert = [(SessionScriptPoint.RemoveItem, "cog"), (SessionScriptPoint.InsertItem, "cog")];

    [TestMethod]
    public void A_map_item_taken_back_from_an_npc_runs_the_remove_item_and_insert_item_scripts_of_its_row()
    {
        var (owner, host) = Held();
        using var session = owner;
        var given = owner.GiveItemToNpc(owner.Version, "virgil", "cog", Accept, scripts: host);
        Assert.AreEqual(GameSessionFailure.None, given.Failure);
        CollectionAssert.AreEqual(RemoveThenInsert, Runs(given));
        var revision = owner.Version.Revision;
        var refused = owner.TakeItemFromNpc(owner.Version, "virgil", "cog", Accept);
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, revision), (refused.Disposition, refused.Failure, owner.Version.Revision), "without a host the move is refused");
        var taken = owner.TakeItemFromNpc(owner.Version, "virgil", "cog", Accept, host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (taken.Disposition, taken.Failure));
        CollectionAssert.AreEqual(RemoveThenInsert, Runs(taken));
        Assert.AreEqual("hero reads 9", Lines(taken)[1], "both runs' lines apply with the move; the insertion reads as the hero");
    }

    [TestMethod]
    public void A_map_item_looted_back_from_a_container_runs_the_same_two_scripts()
    {
        var (owner, host) = Held();
        using var session = owner;
        Assert.AreEqual(GameSessionFailure.None, owner.GiveItemToContainer(owner.Version, "chest", "cog", Accept, scripts: host).Failure);
        var looted = owner.LootItem(owner.Version, "chest", "cog", Accept, host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (looted.Disposition, looted.Failure));
        CollectionAssert.AreEqual(RemoveThenInsert, Runs(looted));
    }

    [TestMethod]
    public void A_dropped_map_item_picked_up_again_runs_the_insert_item_script_of_its_row()
    {
        var (owner, host) = Held();
        using var session = owner;
        Assert.AreEqual(GameSessionFailure.None, owner.DropHeroItem(owner.Version, "cog", Dropping, host).Failure);
        var revision = owner.Version.Revision;
        var refused = owner.PickUpItem(owner.Version, "cog", Accept);
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, revision), (refused.Disposition, refused.Failure, owner.Version.Revision));
        var picked = owner.PickUpItem(owner.Version, "cog", Accept, host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, "cog"), (picked.Disposition, picked.Failure, picked.Item));
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.InsertItem, "cog") }, Runs(picked));
        Assert.IsNotNull(picked.InsertScript);
    }

    [TestMethod]
    public void An_npc_that_picks_a_dropped_map_item_up_runs_its_insert_item_script()
    {
        var (owner, host) = Held();
        using var session = owner;
        Assert.AreEqual(GameSessionFailure.None, owner.DropHeroItem(owner.Version, "cog", Dropping, host).Failure);
        var picked = owner.PickUpItemByNpc(owner.Version, "virgil", "cog", Accept, scripts: host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (picked.Disposition, picked.Failure));
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.InsertItem, "cog") }, Runs(picked));
    }

    // The ground "glove" has an insert-item script alone, so the hero can drop it away from its map.
    [TestMethod]
    public void A_map_item_dropped_on_another_map_is_still_refused_there()
    {
        var (owner, host) = Held();
        using var session = owner;
        Assert.AreEqual(GameSessionFailure.None, owner.PickUpItem(owner.Version, "glove", Accept, host).Failure);
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Cave, new([], [])).Failure);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.PlaceActor(owner.Version, Start with { Map = Cave }).Disposition);
        Assert.AreEqual(GameSessionFailure.None, owner.DropHeroItem(owner.Version, "glove", new(Facts(SessionItemType.Armor, 2810).Kind, false, []), host).Failure);
        var revision = owner.Version.Revision;
        var picked = owner.PickUpItem(owner.Version, "glove", Accept, host);
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, revision), (picked.Disposition, picked.Failure, owner.Version.Revision),
            "the host answers for the shown map's rows alone");
    }

    // A first-pickup script that removes itself leaves nothing to run, on the item's own map or another.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_map_item_whose_insert_item_script_removed_itself_is_picked_up_again_without_a_run(bool onAnotherMap)
    {
        var (owner, host) = Held(gloveClearsItself: true);
        using var session = owner;
        var first = owner.PickUpItem(owner.Version, "glove", Accept, host);
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.InsertItem, "glove") }, Runs(first));
        if (onAnotherMap)
        {
            Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Cave, new([], [])).Failure);
            Assert.AreEqual(GameSessionDisposition.Changed, owner.PlaceActor(owner.Version, Start with { Map = Cave }).Disposition);
        }
        Assert.AreEqual(GameSessionFailure.None, owner.DropHeroItem(owner.Version, "glove", new(Facts(SessionItemType.Armor, 2810).Kind, false, []), host).Failure);
        var picked = owner.PickUpItem(owner.Version, "glove", Accept, host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, 0), (picked.Disposition, picked.Failure, picked.Scripts.Count));
    }

    private static void CarryToCave(GameSessionOwner owner)
    {
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Cave, new(
            [new("troll", SessionHolderKind.Npc, false, false, [], []), new("crate", SessionHolderKind.Container, false, false, [], [])], [])).Failure);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.PlaceActor(owner.Version, Start with { Map = Cave }).Disposition);
    }

    // ARC-SCRIPT-4017 (IV94): a host that reads the carried row runs its scripts on the other map; every move that was refused or skipped there.
    [TestMethod]
    public void A_carried_map_item_runs_its_row_scripts_on_another_map_when_the_host_reads_its_row()
    {
        var (owner, host) = Held();
        using var session = owner;
        CarryToCave(owner);
        host.ReadsCarried = true;
        foreach (var (move, run) in new (string, Func<InventoryMutationResult>)[]
        {
            ("give to an NPC", () => owner.GiveItemToNpc(owner.Version, "troll", "cog", Accept, scripts: host)),
            ("take back", () => owner.TakeItemFromNpc(owner.Version, "troll", "cog", Accept, host)),
            ("give to a container", () => owner.GiveItemToContainer(owner.Version, "crate", "cog", Accept, scripts: host)),
            ("loot back", () => owner.LootItem(owner.Version, "crate", "cog", Accept, host)),
        })
        {
            var moved = run();
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (moved.Disposition, moved.Failure), move);
            CollectionAssert.AreEqual(RemoveThenInsert, Runs(moved), move);
        }
        var dropped = owner.DropHeroItem(owner.Version, "cog", new(Cog, false, []), host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (dropped.Disposition, dropped.Failure), "the drop reads the removal point of the carried row");
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.RemoveItem, "cog") }, Runs(dropped));
        var picked = owner.PickUpItem(owner.Version, "cog", Accept, host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (picked.Disposition, picked.Failure));
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.InsertItem, "cog") }, Runs(picked));
        Assert.AreEqual(GameSessionFailure.None, owner.DropHeroItem(owner.Version, "cog", new(Cog, false, []), host).Failure);
        var byNpc = owner.PickUpItemByNpc(owner.Version, "troll", "cog", Accept, scripts: host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (byNpc.Disposition, byNpc.Failure));
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.InsertItem, "cog") }, Runs(byNpc));
    }

    // The same item in a junk pile: an NPC's take is a transfer out of a holder (0x461CA0, JP6): the row's remove-item point runs, carried or not, and no get point (#4013).
    [TestMethod]
    public void An_npc_that_takes_a_carried_map_item_out_of_a_junk_pile_runs_the_row_remove_item_script()
    {
        var (owner, host) = Held(removeOnlyCog: true);
        using var session = owner;
        Assert.AreEqual(GameSessionFailure.None, owner.PickUpItem(owner.Version, "apple", Accept).Failure);
        CarryToCave(owner);
        host.ReadsCarried = true;
        Assert.AreEqual(GameSessionFailure.None, owner.DropHeroItem(owner.Version, "apple", new(Facts(SessionItemType.Food, 3600).Kind, false, []), host).Failure);
        Assert.AreEqual(GameSessionFailure.None, owner.DropHeroItem(owner.Version, "cog", Dropping, host).Failure);
        Assert.IsNotNull(owner.QueryJunkPiles().Single().Items.SingleOrDefault(entry => entry.Entity == "cog"), "the cog lies in the pile");
        var picked = owner.PickUpItemByNpc(owner.Version, "troll", "cog", Accept, scripts: host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (picked.Disposition, picked.Failure));
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.RemoveItem, "cog") }, Runs(picked));
    }

    // A host that reads no carried row keeps the refusals of another map's row.
    [TestMethod]
    public void A_carried_map_item_stays_refused_on_another_map_when_the_host_reads_no_row()
    {
        var (owner, host) = Held();
        using var session = owner;
        CarryToCave(owner);
        var revision = owner.Version.Revision;
        var refused = owner.GiveItemToNpc(owner.Version, "troll", "cog", Accept, scripts: host);
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, revision), (refused.Disposition, refused.Failure, owner.Version.Revision));
    }

    // The ground "cog" without its insert-item point is a remove-item-only item, so a drop can pile it; an NPC's take out of a pile runs the row's remove-item point (#4013).
    [TestMethod]
    public void An_npc_that_takes_a_remove_item_only_map_item_out_of_a_junk_pile_runs_its_remove_item_script()
    {
        var (owner, host) = Held(removeOnlyCog: true);
        using var session = owner;
        Assert.AreEqual(GameSessionFailure.None, owner.PickUpItem(owner.Version, "apple", Accept).Failure);
        Assert.AreEqual(GameSessionFailure.None, owner.DropHeroItem(owner.Version, "apple", new(Facts(SessionItemType.Food, 3600).Kind, false, []), host).Failure);
        Assert.AreEqual(GameSessionFailure.None, owner.DropHeroItem(owner.Version, "cog", Dropping, host).Failure);
        Assert.IsNotNull(owner.QueryJunkPiles().Single().Items.SingleOrDefault(entry => entry.Entity == "cog"), "the cog lies in the pile");
        var picked = owner.PickUpItemByNpc(owner.Version, "virgil", "cog", Accept, scripts: host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (picked.Disposition, picked.Failure));
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.RemoveItem, "cog") }, Runs(picked));
    }

    private sealed class CogHost(GameSessionOwner session) : ISessionItemScriptHost
    {
        public bool ClearsItself { get; init; }
        public bool ReadsCarried { get; set; }
        public bool RemoveOnlyCog { get; init; }

        public IReadOnlyList<int>? CarriedRowPoints(string item) => !ReadsCarried ? null
            : item == "cog" ? RemoveOnlyCog ? [SessionScriptPoint.RemoveItem] : [SessionScriptPoint.InsertItem, SessionScriptPoint.RemoveItem]
            : item == "glove" ? [SessionScriptPoint.InsertItem] : null;

        public ScrSlot? Slot(ScrObjectRef attachee, int point) => attachee.Code == "glove" && point == SessionScriptPoint.InsertItem ? new ScrSlot(InsertOfGlove, 0, 0)
            : attachee.Code != "cog" ? null
            : point == SessionScriptPoint.InsertItem ? new ScrSlot(InsertOfCog, 0, 0)
            : point == SessionScriptPoint.RemoveItem ? new ScrSlot(RemoveOfCog, 0, 0) : null;

        public ScrScriptLookup Script(int number) => ClearsItself && number == InsertOfGlove
            ? ScrScriptLookup.Of(Program(C(ScrCatalogue.Action.RemoveThisScript), C(ScrCatalogue.Action.ReturnRunDefault)))
            : number is InsertOfGlove or InsertOfCog or RemoveOfCog
            ? ScrScriptLookup.Of(Program(C(ScrCatalogue.Action.PrintLine, (Number, number == RemoveOfCog ? 8 : 9), (Number, 0)), C(ScrCatalogue.Action.ReturnRunDefault)))
            : ScrScriptLookup.Missing;

        public bool GlobalFlag(int index) => session.Flags.Read(new GlobalFlagReadRequest(new GlobalFlagRequestId(Guid.NewGuid()), session.FlagVersion, new FlagId(index))).Value ?? false;
        public int StoryState() => throw new InvalidOperationException("not admitted");
        public bool IsMonsterGenerator(ScrObjectRef attachee) => false;
        public ScrDialogState DialogState(ScrObjectRef attachee) => ScrDialogState.Normal;
        public ScrTrapCheck CheckTrapBeforeUse(ScrObjectRef triggerer, ScrObjectRef attachee) => ScrTrapCheck.NoTrap;
        public bool IsTrapObject(ScrObjectRef attachee) => false;
        public ScrObjectRef? Player() => new ScrObjectRef(Exterior.RuntimeMap, SessionEventKinds.PlayerEntity);
        public ScrObjectRef? Leader(ScrObjectRef critter) => null;
        public bool IsJilted(ScrObjectRef critter) => false;
        public bool IsPc(ScrObjectRef critter) => critter.Code == SessionEventKinds.PlayerEntity;
        public SessionPrintedLine PrintedLine(int script, int line) => new(SessionPrintedLineStatus.Shown, $"hero reads {line}", "test");
        public SessionPrintedLine PrintedLineForNpc(int script, int line) => new(SessionPrintedLineStatus.Shown, $"npc reads {line}", "test");
    }
}
