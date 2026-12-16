using Arcanum.Data.Scripts;
using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.Scr;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.InsertItemScriptTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// ARC-SCRIPT-041: the get, transfer, remove-item and insert-item events of a session transfer, in the original's order (ledger
// IE1–IE4). Seed of InventoryStateTests ("charm" lies on the ground with a get script, the corpse holds "torn" with a remove-item
// script); script numbers, programs and texts are invented.
[TestClass]
public sealed class ItemEventScriptTests
{
    private const int GetScript = 600, TransferScript = 601, RemoveScript = 602, InsertScript = 603;

    /// <summary>A host with slots per (entity, point) and the session's flags; it records every question in order.</summary>
    private sealed class Host : ISessionItemScriptHost
    {
        public Dictionary<(string, int), int> Slots { get; } = [];
        public Dictionary<int, ScrProgram> Programs { get; } = [];
        public List<string> Asked { get; } = [];
        public Action? DuringSlot { get; set; }

        public ScrSlot? Slot(ScrObjectRef attachee, int point)
        {
            Asked.Add($"slot {attachee.Code} {point}");
            DuringSlot?.Invoke();
            return Slots.TryGetValue((attachee.Code, point), out var script) ? new ScrSlot(script, 0, 0) : null;
        }

        public ScrScriptLookup Script(int number) => Programs.TryGetValue(number, out var program) ? ScrScriptLookup.Of(program) : ScrScriptLookup.Missing;
        public bool GlobalFlag(int index) => throw new InvalidOperationException("the session reads flags itself");
        public int StoryState() => throw new InvalidOperationException("not admitted");
        public bool IsMonsterGenerator(ScrObjectRef attachee) => false;
        public ScrDialogState DialogState(ScrObjectRef attachee) => ScrDialogState.Normal;
        public ScrTrapCheck CheckTrapBeforeUse(ScrObjectRef triggerer, ScrObjectRef attachee) => ScrTrapCheck.NoTrap;
        public bool IsTrapObject(ScrObjectRef attachee) => false;
        public ScrObjectRef? Player() => new ScrObjectRef(Exterior.RuntimeMap, SessionEventKinds.PlayerEntity);
        public ScrObjectRef? Leader(ScrObjectRef critter) => null;
        public bool IsJilted(ScrObjectRef critter) => false;
        public bool IsPc(ScrObjectRef critter) => critter.Code == SessionEventKinds.PlayerEntity;

        public SessionPrintedLine PrintedLine(int script, int line)
        {
            Asked.Add($"line {script} {line}");
            return new(SessionPrintedLineStatus.Shown, $"line {line} of {script}", "test");
        }
    }

    private static string[] Pc(GameSessionOwner owner) => owner.QueryPcInventory().Select(item => item.Entity).ToArray();
    private static (int, string)[] Runs(InventoryMutationResult result) => result.Scripts.Select(run => (run.Point, run.Attachee)).ToArray();

    // "torn" also carries an insert-item script here, so one loot runs the transfer, remove-item and insert-item events; "charm" carries
    // get and insert-item.
    private static GameSessionOwner Seeded()
    {
        var owner = Create();
        var seed = InventoryStateTests.Seed();
        var items = seed.Items.Select(item => item.Entity switch
        {
            "torn" => item with { Facts = item.Facts with { ScriptPoints = [SessionScriptPoint.RemoveItem, SessionScriptPoint.InsertItem] } },
            "charm" => item with { Facts = item.Facts with { ScriptPoints = [SessionScriptPoint.Get, SessionScriptPoint.InsertItem] } },
            _ => item,
        }).ToArray();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.AttachMapInventory(Exterior, seed with { Items = items }).Disposition);
        return owner;
    }

    [TestMethod]
    public void The_get_script_runs_before_the_insert_check_and_its_flags_apply_with_the_pickup()
    {
        using var owner = Seeded();
        // Without a host the item is still refused.
        Assert.AreEqual(GameSessionFailure.ItemScriptUnsupported, owner.PickUpItem(owner.Version, "charm", _ => SessionInsertVerdict.Accepted).Failure);
        var host = new Host();
        host.Slots[("charm", SessionScriptPoint.Get)] = GetScript;
        host.Programs[GetScript] = Program(C(ScrCatalogue.Action.SetGlobalFlag, (Number, 3)), C(ScrCatalogue.Action.ReturnRunDefault));
        var checks = new List<string>();
        // The insert-item script copies flag 3 into flag 7: it sees the get script's write before either is applied.
        Assert.AreEqual(Arcanum.Scripting.GlobalFlags.GlobalFlagWriteDisposition.Applied, WriteFlag(owner, 7, false).Disposition);
        host.Slots[("charm", SessionScriptPoint.InsertItem)] = InsertScript;
        host.Programs[InsertScript] = Program(C(ScrCatalogue.Action.Assign, (Flag, 7), (Flag, 3)), C(ScrCatalogue.Action.ReturnSkipDefault));
        var picked = owner.PickUpItem(owner.Version, "charm", item => { checks.Add(string.Join(",", host.Asked)); return SessionInsertVerdict.Accepted; }, host);
        Assert.AreEqual((GameSessionDisposition.Changed, "charm", (int?)null, 2L), (picked.Disposition, picked.Item, picked.DeclinedBy, owner.Version.Revision));
        CollectionAssert.AreEqual(new[] { $"slot charm {SessionScriptPoint.Get}" }, checks, "the get script ran before the insert check");
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.Get, "charm"), (SessionScriptPoint.InsertItem, "charm") }, Runs(picked));
        Assert.AreEqual((true, true), (ReadFlag(owner, 3), ReadFlag(owner, 7)));
        CollectionAssert.AreEqual(new[] { "charm" }, Pc(owner));
    }

    [TestMethod]
    public void A_get_script_that_skips_the_default_leaves_the_item_but_its_effects_apply()
    {
        using var owner = Seeded();
        var host = new Host();
        host.Slots[("charm", SessionScriptPoint.Get)] = GetScript;
        var checks = 0;
        SessionInsertVerdict Counted(SessionInventoryItem item) { checks++; return SessionInsertVerdict.Accepted; }

        // A dropped or spilled item lies there with a decay event; a declined pickup keeps it (IE1 returns before anything else).
        owner.ScheduleDecay("charm", Exterior);

        // No effect: nothing changes, not even the revision.
        host.Programs[GetScript] = Program(C(ScrCatalogue.Action.ReturnSkipDefault));
        var quiet = owner.PickUpItem(owner.Version, "charm", Counted, host);
        Assert.AreEqual((GameSessionDisposition.NoChange, GameSessionFailure.None, (string?)null, (int?)SessionScriptPoint.Get, 0L),
            (quiet.Disposition, quiet.Failure, quiet.Item, quiet.DeclinedBy, owner.Version.Revision));

        // A flag write and a printed line still happen, in one revision; the insert check is never asked.
        host.Programs[GetScript] = Program(C(ScrCatalogue.Action.SetGlobalFlag, (Number, 3)), C(ScrCatalogue.Action.PrintLine, (Number, 2), (Number, 0)),
            C(ScrCatalogue.Action.ReturnSkipDefault));
        var declined = owner.PickUpItem(owner.Version, "charm", Counted, host);
        Assert.AreEqual((GameSessionDisposition.Changed, (string?)null, (int?)SessionScriptPoint.Get, 1L), (declined.Disposition, declined.Item, declined.DeclinedBy, owner.Version.Revision));
        CollectionAssert.AreEqual(new[] { new SessionScriptMessage(GetScript, 2, 0, "line 2 of 600") }, declined.Messages.ToArray());
        Assert.AreEqual((true, 0, 0), (ReadFlag(owner, 3), checks, Pc(owner).Length));
        Assert.IsTrue(owner.QueryMapInventory(Exterior)!.Ground.Any(ground => ground.Item.Entity == "charm"), "the item stays on the ground");
        Assert.AreEqual("charm", owner.QueryItemDecays().Single().Entity, "a declined pickup keeps the decay event");

        // A declining run whose effects the session cannot apply (an effect the host has no rule for) refuses with no effect.
        host.Programs[GetScript] = Program(C(ScrCatalogue.Action.AddEffect, ((byte)0, 0), (Number, 50), (Number, 5)), C(ScrCatalogue.Action.ReturnSkipDefault));
        var refused = owner.PickUpItem(owner.Version, "charm", Counted, host);
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, (int?)null, 1L),
            (refused.Disposition, refused.Failure, refused.DeclinedBy, owner.Version.Revision));
    }

    [TestMethod]
    public void Loot_runs_the_pc_transfer_then_remove_item_then_insert_item_and_each_run_sees_the_earlier_writes()
    {
        using var owner = Seeded();
        Assert.AreEqual(Arcanum.Scripting.GlobalFlags.GlobalFlagWriteDisposition.Applied, WriteFlag(owner, 7, false).Disposition);
        // Without a host the remove-item script refuses the item, as before.
        Assert.AreEqual(GameSessionFailure.ItemScriptUnsupported, owner.LootItem(owner.Version, "corpse", "torn", _ => SessionInsertVerdict.Accepted).Failure);
        var host = new Host();
        host.Slots[("torn", SessionScriptPoint.RemoveItem)] = RemoveScript;
        host.Slots[("torn", SessionScriptPoint.InsertItem)] = InsertScript;
        // The remove-item script sets flag 3; the insert-item script copies flag 3 into flag 7, so 7 is set only if it saw the write.
        host.Programs[RemoveScript] = Program(C(ScrCatalogue.Action.SetGlobalFlag, (Number, 3)), C(ScrCatalogue.Action.ReturnSkipDefault));
        host.Programs[InsertScript] = Program(C(ScrCatalogue.Action.Assign, (Flag, 7), (Flag, 3)), C(ScrCatalogue.Action.ReturnSkipDefault));
        var looted = owner.LootItem(owner.Version, "corpse", "torn", _ => SessionInsertVerdict.Accepted, host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, "torn"), (looted.Disposition, looted.Failure, looted.Item));
        Assert.AreEqual(2L, owner.Version.Revision, "a flag write outside the session moves no session revision");
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.Transfer, SessionEventKinds.PlayerEntity), (SessionScriptPoint.RemoveItem, "torn"),
            (SessionScriptPoint.InsertItem, "torn") }, Runs(looted), "skip default of the remove-item script is ignored");
        Assert.AreEqual(ScrStop.NoScript, looted.Scripts[0].Run.Stop, "the PC has no transfer script here");
        Assert.AreEqual(looted.Scripts[2].Run, looted.InsertScript);
        Assert.AreEqual((true, true), (ReadFlag(owner, 3), ReadFlag(owner, 7)));
        CollectionAssert.AreEqual(new[] { "torn" }, Pc(owner));
    }

    [TestMethod]
    public void Loot_of_a_worn_item_runs_wield_off_before_remove_item_and_needs_a_host_for_them()
    {
        // ARC-DEV-202: PI2 — the removal of a worn item fires wield-off (25), then remove-item (28), with the body as triggerer.
        using var owner = Create();
        var seed = InventoryStateTests.Seed();
        var items = seed.Items.Select(item => item.Entity == "helmet"
            ? item with { Facts = item.Facts with { ScriptPoints = [SessionScriptPoint.WieldOff, SessionScriptPoint.RemoveItem] } } : item).ToArray();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.AttachMapInventory(Exterior, seed with { Items = items }).Disposition);
        Assert.AreEqual(GameSessionFailure.ItemScriptUnsupported, owner.LootItem(owner.Version, "corpse", "helmet", _ => SessionInsertVerdict.Accepted).Failure);
        var host = new Host();
        host.Slots[("helmet", SessionScriptPoint.WieldOff)] = RemoveScript;
        host.Slots[("helmet", SessionScriptPoint.RemoveItem)] = InsertScript;
        host.Programs[RemoveScript] = Program(C(ScrCatalogue.Action.ReturnSkipDefault));
        host.Programs[InsertScript] = Program(C(ScrCatalogue.Action.ReturnSkipDefault));
        var looted = owner.LootItem(owner.Version, "corpse", "helmet", _ => SessionInsertVerdict.Accepted, host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, "helmet"), (looted.Disposition, looted.Failure, looted.Item));
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.Transfer, SessionEventKinds.PlayerEntity), (SessionScriptPoint.WieldOff, "helmet"),
            (SessionScriptPoint.RemoveItem, "helmet") }, Runs(looted));
        CollectionAssert.AreEqual(new[] { "helmet" }, Pc(owner));
    }

    [TestMethod]
    public void The_pc_transfer_script_gets_the_holder_and_the_item_and_can_decline()
    {
        using var owner = Seeded();
        var host = new Host();
        host.Slots[(SessionEventKinds.PlayerEntity, SessionScriptPoint.Transfer)] = TransferScript;
        host.Programs[TransferScript] = Program(C(ScrCatalogue.Action.ReturnSkipDefault));
        var declined = owner.LootItem(owner.Version, "corpse", "boots", _ => throw new AssertFailedException("no insert check after a decline"), host);
        Assert.AreEqual((GameSessionDisposition.NoChange, (int?)SessionScriptPoint.Transfer, 0L), (declined.Disposition, declined.DeclinedBy, owner.Version.Revision));
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.Transfer, SessionEventKinds.PlayerEntity) }, Runs(declined));
        Assert.IsFalse(host.Asked.Any(question => question.StartsWith("slot boots", StringComparison.Ordinal)), "the item's scripts are not asked");

        // The negative IN path runs the same gate; the dialog port reports the decline as applied (no conversation failure).
        Assert.AreEqual(GameSessionDisposition.NoChange, owner.GiveItemToPc(owner.Version, "virgil", 2804, _ => SessionInsertVerdict.Accepted, host).Disposition);
        var pc = new DialogParticipantId(1); var npc = new DialogParticipantId(2);
        var port = new SessionDialogInventoryPort(owner, pc, id => id == npc ? "virgil" : null, _ => SessionInsertVerdict.Accepted, host);
        Assert.AreEqual(DialogCommandResult.Applied, port.Execute(new GiveItemCommand(npc, pc, 2804)));
        Assert.AreEqual(SessionScriptPoint.Transfer, port.LastResult!.Value.DeclinedBy);
        Assert.AreEqual(0, Pc(owner).Length);
    }

    [TestMethod]
    public void The_moved_item_s_changed_slot_is_kept()
    {
        // ARC-SCRIPT-042: the remove-item run sets local flag 1 of the item's slot; the session keeps it with the move.
        using var owner = Seeded();
        var host = new Host();
        host.Slots[("torn", SessionScriptPoint.RemoveItem)] = RemoveScript;
        host.Programs[RemoveScript] = Program(C(ScrCatalogue.Action.SetLocalFlag, (Number, 1)), C(ScrCatalogue.Action.ReturnRunDefault));
        var looted = owner.LootItem(owner.Version, "corpse", "torn", _ => SessionInsertVerdict.Accepted, host);
        Assert.AreEqual((GameSessionDisposition.Changed, 2L), (looted.Disposition, owner.Version.Revision));
        Assert.AreEqual(new SessionItemScriptSlot("torn", SessionScriptPoint.RemoveItem, RemoveScript, 1u << 1, 0), owner.QueryItemScriptSlots().Single());
        Assert.IsTrue(owner.QueryPcInventory().Any(item => item.Entity == "torn"));
    }

    [TestMethod]
    public void A_failed_later_run_keeps_the_move_and_a_refused_insert_check_keeps_the_gates_write()
    {
        using var owner = Seeded();
        var host = new Host();
        host.Slots[(SessionEventKinds.PlayerEntity, SessionScriptPoint.Transfer)] = TransferScript;
        host.Slots[("torn", SessionScriptPoint.RemoveItem)] = RemoveScript;
        host.Programs[TransferScript] = Program(C(ScrCatalogue.Action.SetGlobalFlag, (Number, 3)), C(ScrCatalogue.Action.ReturnRunDefault));
        // An effect the host has no rule for: the remove-item run fails after the move, which stays with the gate's write (IAD4).
        host.Programs[RemoveScript] = Program(C(ScrCatalogue.Action.AddEffect, ((byte)0, 0), (Number, 50), (Number, 5)));
        var failed = owner.LootItem(owner.Version, "corpse", "torn", _ => SessionInsertVerdict.Accepted, host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.ItemScriptUnsupported), (failed.Disposition, failed.Failure));
        Assert.AreEqual(2, failed.Scripts.Count, "the insert-item script is not run after a failed run");
        Assert.AreEqual(false, ReadFlag(owner, 3), "this host applies nothing at a line: the collected writes go with the failed run");
        CollectionAssert.AreEqual(new[] { "torn" }, Pc(owner));

        // An insert check refusal after the gate keeps what the gate did at its line (IE1).
        using var other = Seeded();
        var heavy = other.LootItem(other.Version, "corpse", "boots", _ => SessionInsertVerdict.TooHeavy, host);
        Assert.AreEqual((GameSessionFailure.InsertRefused, 1, true), (heavy.Failure, heavy.Scripts.Count, ReadFlag(other, 3)));
        Assert.AreEqual(0, Pc(other).Length);
    }

    [TestMethod]
    public void Taking_from_a_living_npc_runs_the_same_events_and_an_added_item_only_the_pc_gate()
    {
        using var owner = Seeded();
        var host = new Host();
        host.Slots[("torn", SessionScriptPoint.RemoveItem)] = RemoveScript;
        host.Slots[("torn", SessionScriptPoint.InsertItem)] = InsertScript;
        host.Programs[RemoveScript] = Program(C(ScrCatalogue.Action.ReturnSkipDefault));
        host.Programs[InsertScript] = Program(C(ScrCatalogue.Action.ReturnSkipDefault));
        var taken = owner.TakeItemFromNpc(owner.Version, "corpse", "torn", _ => SessionInsertVerdict.Accepted, host);
        Assert.AreEqual((GameSessionDisposition.Changed, "torn"), (taken.Disposition, taken.Item));
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.Transfer, SessionEventKinds.PlayerEntity), (SessionScriptPoint.RemoveItem, "torn"),
            (SessionScriptPoint.InsertItem, "torn") }, Runs(taken));

        // An item the hero gave the NPC carries no script points in the session: only the PC's transfer gate runs, and it can decline.
        Assert.AreEqual(GameSessionDisposition.Changed, owner.PickUpItem(owner.Version, "apple", _ => SessionInsertVerdict.Accepted).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.GiveItemToNpc(owner.Version, "virgil", "apple", _ => SessionInsertVerdict.Accepted).Disposition);
        host.Slots[(SessionEventKinds.PlayerEntity, SessionScriptPoint.Transfer)] = TransferScript;
        host.Programs[TransferScript] = Program(C(ScrCatalogue.Action.ReturnSkipDefault));
        var declined = owner.TakeItemFromNpc(owner.Version, "virgil", "apple", _ => SessionInsertVerdict.Accepted, host);
        Assert.AreEqual((GameSessionDisposition.NoChange, (int?)SessionScriptPoint.Transfer), (declined.Disposition, declined.DeclinedBy));
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.Transfer, SessionEventKinds.PlayerEntity) }, Runs(declined));
        host.Programs[TransferScript] = Program(C(ScrCatalogue.Action.ReturnRunDefault));
        var back = owner.TakeItemFromNpc(owner.Version, "virgil", "apple", _ => SessionInsertVerdict.Accepted, host);
        Assert.AreEqual((GameSessionDisposition.Changed, 1), (back.Disposition, back.Scripts.Count));
    }

    [TestMethod]
    public void A_call_back_into_the_session_during_a_gate_is_part_of_what_the_gate_did()
    {
        using var owner = Seeded();
        var host = new Host();
        host.Slots[("charm", SessionScriptPoint.Get)] = GetScript;
        host.Programs[GetScript] = Program(C(ScrCatalogue.Action.ReturnRunDefault));
        host.DuringSlot = () => owner.PickUpItem(owner.Version, "apple", _ => SessionInsertVerdict.Accepted);
        // The gate runs at its line: what a call back from it moved is the state the pickup goes on from.
        var picked = owner.PickUpItem(owner.Version, "charm", _ => SessionInsertVerdict.Accepted, host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, 2), (picked.Disposition, picked.Failure, picked.Scripts.Count));
        CollectionAssert.AreEquivalent(new[] { "apple", "charm" }, Pc(owner));
    }
}
