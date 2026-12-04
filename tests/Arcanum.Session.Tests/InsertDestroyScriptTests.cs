using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.InsertItemScriptTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// ARC-SCRIPT-2593 (ledger IV47, IV73–IV75): the destroy (68) of the item an NPC got, made by that item's own insert-item run. Invented prototypes, script numbers and texts.
[TestClass]
public sealed class InsertDestroyScriptTests
{
    private const int Insert = 800, Remove = 801, Idol = 15085;
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;
    private static readonly (byte, int) TriggererObject = ((byte)ScrFocusKind.Triggerer, 0), AttacheeObject = ((byte)ScrFocusKind.Attachee, 0);

    private sealed class Host(GameSessionOwner session) : ISessionItemScriptHost
    {
        public Dictionary<(string, int), int> Slots { get; } = [];
        public Dictionary<int, ScrProgram> Programs { get; } = [];

        public ScrSlot? Slot(ScrObjectRef attachee, int point) => Slots.TryGetValue((attachee.Code, point), out var script) ? new ScrSlot(script, 0, 0) : null;
        public ScrScriptLookup Script(int number) => Programs.TryGetValue(number, out var program) ? ScrScriptLookup.Of(program) : ScrScriptLookup.Missing;
        public bool GlobalFlag(int index) => session.Flags.Read(new Arcanum.Scripting.GlobalFlags.GlobalFlagReadRequest(
            new Arcanum.Scripting.GlobalFlags.GlobalFlagRequestId(Guid.NewGuid()), session.FlagVersion, new Arcanum.Scripting.GlobalFlags.FlagId(index))).Value ?? false;
        public int StoryState() => throw new InvalidOperationException("not admitted");
        public bool IsMonsterGenerator(ScrObjectRef attachee) => false;
        public ScrDialogState DialogState(ScrObjectRef attachee) => ScrDialogState.Normal;
        public ScrTrapCheck CheckTrapBeforeUse(ScrObjectRef triggerer, ScrObjectRef attachee) => ScrTrapCheck.NoTrap;
        public bool IsTrapObject(ScrObjectRef attachee) => false;
        public ScrObjectRef? Player() => new ScrObjectRef(Exterior.RuntimeMap, SessionEventKinds.PlayerEntity);
        public ScrObjectRef? Leader(ScrObjectRef critter) => null;
        public bool IsJilted(ScrObjectRef critter) => false;
        public bool IsPc(ScrObjectRef critter) => critter.Code == SessionEventKinds.PlayerEntity;
        public SessionPrintedLine PrintedLine(int script, int line) => new(SessionPrintedLineStatus.Shown, $"line {line} of {script}", "test");
        public SessionPrintedLine PrintedLineForNpc(int script, int line) => new(SessionPrintedLineStatus.Shown, $"npc line {line} of {script}", "test");
    }

    // A hero with the idol: a script-made item of a prototype whose array holds an insert-item and a remove-item script (the shape of the installed deed and statue).
    private static (GameSessionOwner Owner, Host Host, string Idol) With(IReadOnlyList<SessionPrototypeScript>? array = null, SessionItemType type = SessionItemType.Generic)
    {
        var owner = HeroStateTests.CreateWith(HeroStateTests.HalfElf());
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, InventoryStateTests.Seed()).Failure);
        owner.AttachItemScripts(_ => array ?? [new(SessionScriptPoint.InsertItem, Insert, 0, 0), new(SessionScriptPoint.RemoveItem, Remove, 0, 0)]);
        var idol = owner.NextObjectEntity(SessionObjectOrigin.Made)!;
        owner.CreateMadeItem(new(idol, new SessionItemKind(type, Idol, 1, 2), SessionCreatePlace.HeroList, new SessionItemWeight(1, 0, 0)));
        var host = new Host(owner);
        // The removal prints a line, so a run of it shows in the result.
        host.Programs[Remove] = Program(C(ScrCatalogue.Action.PrintLine, (Number, 1), (Number, 0)), C(ScrCatalogue.Action.ReturnSkipDefault));
        return (owner, host, idol);
    }

    private static bool NpcHolds(GameSessionOwner owner, string npc, string item) => owner.QueryMapInventory(Exterior)!.Holders.Single(h => h.Entity == npc).Items.Any(i => i.Entity == item);

    [TestMethod]
    public void A_give_whose_insert_item_run_destroys_the_item_applies_the_give_and_the_destroy()
    {
        var (owner, host, idol) = With();
        using var _ = owner;
        host.Programs[Insert] = Program(C(ScrCatalogue.Action.SetGlobalFlag, (Number, 3)), C(ScrCatalogue.Action.Destroy, AttacheeObject), C(ScrCatalogue.Action.RemoveThisScript), C(ScrCatalogue.Action.ReturnRunDefault));
        var revision = owner.Version.Revision;
        var given = owner.GiveItemToNpc(owner.Version, "virgil", idol, Accept, scripts: host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, idol, revision + 1), (given.Disposition, given.Failure, given.Item, owner.Version.Revision));
        // The removal from the hero, the insert-item run, then the removal from the NPC the destroy makes (with the NPC reading the line).
        CollectionAssert.AreEqual(new[] { SessionScriptPoint.RemoveItem, SessionScriptPoint.InsertItem, SessionScriptPoint.RemoveItem }, given.Scripts.Select(run => run.Point).ToArray());
        CollectionAssert.AreEqual(new[] { $"line 1 of {Remove}", $"npc line 1 of {Remove}" }, given.Messages.Select(message => message.Text).ToArray());
        Assert.IsTrue(owner.IsItemDestroyed(idol));
        Assert.IsFalse(NpcHolds(owner, "virgil", idol));
        Assert.IsFalse(owner.QueryMadeItems().Any(item => item.Entity == idol));
        Assert.IsNull(owner.QueryItemScriptSlot(idol, SessionScriptPoint.InsertItem));
        Assert.AreEqual(true, host.GlobalFlag(3));
        Assert.AreEqual(0, owner.TakeItemScriptHandUps().Count, "the destroy is the move's own, not handed to the host");
        using var restored = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())));
        Assert.IsTrue(restored.IsItemDestroyed(idol));
    }

    // IV75: a script-made item's inherited insert-item script runs on a give (its array is the prototype's), though no seed row lists it.
    [TestMethod]
    public void A_script_made_item_runs_its_inherited_insert_item_script_on_a_give()
    {
        var (owner, host, idol) = With([new(SessionScriptPoint.InsertItem, Insert, 0, 0)]);
        using var _ = owner;
        host.Programs[Insert] = Program(C(ScrCatalogue.Action.SetGlobalFlag, (Number, 3)), C(ScrCatalogue.Action.ReturnRunDefault));
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported), Give(owner, idol, null), "without a host the script is not skipped");
        var kept = owner.GiveItemToNpc(owner.Version, "virgil", idol, Accept, scripts: host);
        Assert.AreEqual((GameSessionDisposition.Changed, Insert), (kept.Disposition, kept.InsertScript!.Script));
        Assert.AreEqual(true, host.GlobalFlag(3));
        Assert.IsFalse(owner.IsItemDestroyed(idol));
        Assert.IsTrue(NpcHolds(owner, "virgil", idol));
    }

    private static (GameSessionDisposition, GameSessionFailure) Give(GameSessionOwner owner, string item, ISessionItemScriptHost? host)
    {
        var result = owner.GiveItemToNpc(owner.Version, "virgil", item, Accept, scripts: host);
        return (result.Disposition, result.Failure);
    }

    [TestMethod]
    public void What_a_destroy_of_the_inserted_item_cannot_apply_refuses_the_give_whole()
    {
        foreach (var (array, type) in new (SessionPrototypeScript[], SessionItemType)[]
        {
            // A destroy-point script (no installed insert-item destroyer has one), and a key (the original's ring keeps its number).
            ([new(SessionScriptPoint.InsertItem, Insert, 0, 0), new(SessionScriptPoint.Destroy, Remove, 0, 0)], SessionItemType.Generic),
            ([new(SessionScriptPoint.InsertItem, Insert, 0, 0)], SessionItemType.Key),
        })
        {
            var (owner, host, idol) = With(array, type);
            using var _ = owner;
            host.Programs[Insert] = Program(C(ScrCatalogue.Action.Destroy, AttacheeObject), C(ScrCatalogue.Action.ReturnRunDefault));
            var revision = owner.Version.Revision;
            var given = owner.GiveItemToNpc(owner.Version, "virgil", idol, Accept, scripts: host);
            Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, revision), (given.Disposition, given.Failure, owner.Version.Revision));
            Assert.IsFalse(owner.IsItemDestroyed(idol));
            Assert.IsTrue(owner.QueryMadeItems().Any(item => item.Entity == idol));
        }
    }

    // The hero's own pickup is no installed destroyer's route (every one names an NPC): refused as before.
    [TestMethod]
    public void A_destroy_of_the_item_the_hero_picks_up_stays_refused()
    {
        var (owner, host, idol) = With();
        using var _ = owner;
        host.Programs[Insert] = Program(C(ScrCatalogue.Action.Destroy, AttacheeObject), C(ScrCatalogue.Action.ReturnRunDefault));
        host.Slots[("glove", SessionScriptPoint.InsertItem)] = Insert;
        var revision = owner.Version.Revision;
        var picked = owner.PickUpItem(owner.Version, "glove", Accept, host);
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, revision), (picked.Disposition, picked.Failure, owner.Version.Revision));
    }

    [TestMethod]
    public void A_destroy_of_another_object_in_an_insert_item_run_stays_the_hosts_and_is_refused_without_one()
    {
        var (owner, host, idol) = With([new(SessionScriptPoint.InsertItem, Insert, 0, 0)]);
        using var _ = owner;
        host.Programs[Insert] = Program(C(ScrCatalogue.Action.Destroy, TriggererObject), C(ScrCatalogue.Action.ReturnRunDefault));
        var revision = owner.Version.Revision;
        var given = owner.GiveItemToNpc(owner.Version, "virgil", idol, Accept, scripts: host);
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, revision), (given.Disposition, given.Failure, owner.Version.Revision));
    }
}
