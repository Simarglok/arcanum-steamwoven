using Arcanum.Data.Scripts;
using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.InsertItemScriptTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// ARC-SCRIPT-2880 (ledger IE3; exe read 0x43CCA0 → 0x4639E0 → 0x467860): the items a critter's or container's destroy takes out (object flag 0x400000) go through the removal, which runs their remove-item script (point 28)
// with the dying object as the triggerer, result ignored; the lines the run printed reach the host. Invented script numbers and items.
[TestClass]
public sealed class DestroyRemoveScriptTests
{
    private const int RemoveScript = 705;
    private static readonly CellCoord Spot = new(101, 202);
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;

    internal sealed class Host(GameSessionOwner session, params string[] scripted) : ISessionItemScriptHost
    {
        public Dictionary<int, ScrProgram> Programs { get; } = [];
        public List<string> Asked { get; } = [];
        // ARC-SCRIPT-4500: a host that applies at a line, and a probe called when a run asks for an item's script slot (the item's turn in the walk).
        public bool AtLine { get; set; }
        public Action<string, int>? OnSlot { get; set; }
        // ARC-SCRIPT-4521: an item whose remove-item script is another number than the shared one.
        public Dictionary<string, int> Numbers { get; } = [];
        public bool AppliesAtLine(int map) => AtLine;

        public ScrSlot? Slot(ScrObjectRef attachee, int point)
        {
            Asked.Add($"slot {attachee.Code} {point}");
            OnSlot?.Invoke(attachee.Code, point);
            return point == SessionScriptPoint.RemoveItem && scripted.Contains(attachee.Code) ? new ScrSlot(Numbers.GetValueOrDefault(attachee.Code, RemoveScript), 0, 0) : null;
        }

        public ScrScriptLookup Script(int number) => Programs.TryGetValue(number, out var program) ? ScrScriptLookup.Of(program) : ScrScriptLookup.Missing;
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
        public SessionPrintedLine PrintedLine(int script, int line) => new(SessionPrintedLineStatus.Shown, $"line {line} of {script}", "test");
        public SessionPrintedLine PrintedLineForNpc(int script, int line) => new(SessionPrintedLineStatus.Shown, $"npc line {line} of {script}", "test");

        public string[] RemoveAsks => Asked.Where(ask => ask.EndsWith(" 28", StringComparison.Ordinal)).Select(ask => ask.Split(' ')[1]).ToArray();
    }

    // The holder's list: bread (no flag, with a point 28), relic and amulet (flag, point 28), glass (flag, no point), in that order.
    private static GameSessionOwner With(SessionHolderKind kind, GameSessionLimits? limits = null)
    {
        var owner = GameSessionOwner.Create(Descriptor(limits) with { Hero = HeroStateTests.HalfElf() }).Owner!;
        var plain = InventoryStateTests.Facts(SessionItemType.Generic, 5600);
        var scripted = plain with { ScriptPoints = [SessionScriptPoint.RemoveItem] };
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, new(
            [new SessionSeedHolder("holder", kind, false, false, [], ["bread", "relic", "amulet", "glass"])],
            [new SessionSeedItem("bread", scripted, null), new SessionSeedItem("relic", scripted with { Invulnerable = true }, null),
             new SessionSeedItem("amulet", scripted with { Invulnerable = true }, null), new SessionSeedItem("glass", plain with { Invulnerable = true }, null)])).Failure);
        return owner;
    }

    private static Host Hosted(GameSessionOwner owner, params (int Type, (byte Kind, int Value)[] Operands)[] actions)
    {
        var host = new Host(owner, "bread", "relic", "amulet");
        host.Programs[RemoveScript] = Program(actions);
        return host;
    }

    private static (int Type, (byte Kind, int Value)[] Operands)[] FlagAndPrint() =>
        [C(ScrCatalogue.Action.SetGlobalFlag, (Number, 3)), C(ScrCatalogue.Action.PrintLine, (Number, 2), (Number, 0)), C(ScrCatalogue.Action.ReturnSkipDefault)];

    private static long? Changed(GameSessionOwner owner, string entity, string property) => owner.QueryMapChange(Exterior, MapChangeKey.ForEntity(entity, property));

    [TestMethod]
    public void A_destroyed_npcs_taken_out_items_run_their_remove_item_script_in_the_walk_order_with_the_npc_as_the_triggerer()
    {
        using var owner = With(SessionHolderKind.Npc);
        var host = Hosted(owner, FlagAndPrint());
        var result = owner.DestroyMapNpc(owner.Version, Exterior, "holder", Spot, scripts: host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, 2L), (result.Disposition, result.Failure, owner.Version.Revision), "the destroy and the drops");
        CollectionAssert.AreEqual(new[] { "amulet", "relic" }, host.RemoveAsks, "the list is walked from its last item: the glass has no point, the bread no flag");
        CollectionAssert.AreEqual(new[] { new SessionScriptMessage(RemoveScript, 2, 0, $"npc line 2 of {RemoveScript}"), new SessionScriptMessage(RemoveScript, 2, 0, $"npc line 2 of {RemoveScript}") }, result.Messages.ToArray(), "an NPC triggerer reads its own line variant");
        Assert.AreEqual(true, ReadFlag(owner, 3), "the runs' flag write applied with the destroy");
        Assert.AreEqual(1L, Changed(owner, "holder", GameSessionOwner.ObjectDestroyedProperty));
        foreach (var lying in new[] { "relic", "amulet", "glass" }) Assert.IsNotNull(Changed(owner, lying, GameSessionOwner.ItemDroppedProperty), lying + " lies on the ground");
        Assert.IsNull(Changed(owner, "bread", GameSessionOwner.ItemDroppedProperty), "an item without the flag stays in the destroyed list, with no run");
        Assert.IsFalse(owner.IsItemDestroyed("relic"), "the script's answer (skip default) is ignored: the item is dropped, not deleted");
    }

    // ARC-SCRIPT-4500 (ledger IAT40; exe 0x43CCA0 → 0x4639E0): over a host that applies at a line the destroyed flag is written after the walk, a line that destroys the NPC again does nothing, and an item an earlier line took out of the list is not dropped.
    [TestMethod]
    public void A_destroyed_npcs_walk_writes_the_destroyed_flag_last_ignores_a_nested_destroy_and_skips_an_item_an_earlier_line_removed()
    {
        using var owner = With(SessionHolderKind.Npc);
        var host = Hosted(owner, FlagAndPrint());
        host.AtLine = true;
        var flagAtTurn = new Dictionary<string, long?>();
        GameSessionMutationResult? nested = null;
        host.OnSlot = (code, point) =>
        {
            if (point != SessionScriptPoint.RemoveItem || flagAtTurn.ContainsKey(code)) return;
            flagAtTurn[code] = Changed(owner, "holder", GameSessionOwner.ObjectDestroyedProperty);
            if (code != "amulet") return;
            nested = owner.DestroyMapNpc(owner.Version, Exterior, "holder", Spot, scripts: host);
            Assert.IsNull(owner.DestroyMapNpcRefusal(Exterior, "holder", Spot, host), "the refusal query of a walking holder asks nothing");
            // The relic, walked after the amulet, is taken out of the list by the amulet's line.
            Assert.AreEqual(GameSessionDisposition.Changed, owner.RemoveItemFromNpc(owner.Version, "holder", "relic", host).Disposition);
        };
        var result = owner.DestroyMapNpc(owner.Version, Exterior, "holder", Spot, scripts: host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure), result.Failure.ToString());
        Assert.AreEqual(GameSessionDisposition.NoChange, nested?.Disposition, "a destroy of the walking holder does nothing");
        Assert.IsNull(flagAtTurn["amulet"], "the destroyed flag is not written while the items' scripts run");
        Assert.AreEqual(1L, Changed(owner, "holder", GameSessionOwner.ObjectDestroyedProperty), "it is written when the walk ended");
        Assert.IsNotNull(Changed(owner, "amulet", GameSessionOwner.ItemDroppedProperty));
        Assert.IsTrue(owner.IsItemDestroyed("relic"), "the amulet's line deleted the relic");
        Assert.IsNull(Changed(owner, "relic", GameSessionOwner.ItemDroppedProperty), "a deleted item is not dropped");
    }

    [TestMethod]
    public void A_destroyed_containers_taken_out_items_run_their_script_with_the_container_as_the_triggerer()
    {
        using var owner = With(SessionHolderKind.Container);
        var host = Hosted(owner, FlagAndPrint());
        Assert.IsNull(owner.DestroyMapContainerRefusal(Exterior, "holder", Spot, junkPile: false, host));
        Assert.AreEqual((0L, (bool?)false), (owner.Version.Revision, ReadFlag(owner, 3)), "the dry run applies nothing");
        var result = owner.DestroyMapContainer(owner.Version, Exterior, "holder", Spot, junkPile: false, host);
        Assert.AreEqual((GameSessionDisposition.Changed, 2L), (result.Disposition, owner.Version.Revision));
        CollectionAssert.AreEqual(new[] { new SessionScriptMessage(RemoveScript, 2, 0, $"line 2 of {RemoveScript}"), new SessionScriptMessage(RemoveScript, 2, 0, $"line 2 of {RemoveScript}") }, result.Messages.ToArray(), "a container is no NPC: the plain line variant");
        Assert.AreEqual(true, ReadFlag(owner, 3));
        Assert.IsNotNull(Changed(owner, "relic", GameSessionOwner.ItemDroppedProperty));
        Assert.IsNull(Changed(owner, "bread", GameSessionOwner.ItemDroppedProperty));
    }

    // ARC-SCRIPT-4508 (ledger IAT43; exe 0x43CCA0 → 0x4639E0): over a host that applies at a line a container's walk runs per item (item k's 28 sees the items before it on the ground), the destroyed condition is written after the walk,
    // a destroy of the walking container does nothing and an item an earlier line removed is not dropped.
    [TestMethod]
    public void A_destroyed_containers_walk_runs_per_item_at_its_lines_with_the_condition_last_and_skips_an_item_an_earlier_line_removed()
    {
        using var owner = With(SessionHolderKind.Container);
        var host = Hosted(owner, FlagAndPrint());
        host.AtLine = true;
        var seen = new Dictionary<string, (bool AmuletLies, bool RelicLies, bool Destroyed)>();
        GameSessionMutationResult? nested = null;
        host.OnSlot = (code, point) =>
        {
            if (point != SessionScriptPoint.RemoveItem || seen.ContainsKey(code)) return;
            seen[code] = (Changed(owner, "amulet", GameSessionOwner.ItemDroppedProperty) is not null, Changed(owner, "relic", GameSessionOwner.ItemDroppedProperty) is not null,
                Changed(owner, "holder", GameSessionOwner.ObjectConditionProperty) is not null);
            if (code != "amulet") return;
            nested = owner.DestroyMapContainer(owner.Version, Exterior, "holder", Spot, junkPile: false, host);
            Assert.IsNull(owner.DestroyMapContainerRefusal(Exterior, "holder", Spot, junkPile: false, host), "the refusal query of a walking container asks nothing");
        };
        var result = owner.DestroyMapContainer(owner.Version, Exterior, "holder", Spot, junkPile: false, host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure), result.Failure.ToString());
        CollectionAssert.AreEqual(new[] { "amulet", "relic" }, host.RemoveAsks, "the list is walked from its last item");
        Assert.AreEqual((false, false), (seen["amulet"].RelicLies, seen["amulet"].Destroyed), "the first item's script sees nothing else on the ground and the container not yet destroyed");
        Assert.AreEqual((true, false), (seen["relic"].AmuletLies, seen["relic"].Destroyed), "the second item's script sees the first already on the ground");
        Assert.AreEqual(GameSessionDisposition.NoChange, nested?.Disposition, "a destroy of the walking container does nothing");
        Assert.AreEqual((long)SessionObjectCondition.Destroyed, Changed(owner, "holder", GameSessionOwner.ObjectConditionProperty), "written when the walk ended");
        Assert.IsNotNull(Changed(owner, "glass", GameSessionOwner.ItemDroppedProperty));
        Assert.IsNull(Changed(owner, "bread", GameSessionOwner.ItemDroppedProperty));
        Assert.AreEqual(true, ReadFlag(owner, 3));
    }

    [TestMethod]
    public void A_containers_line_that_removes_a_later_item_leaves_it_undropped()
    {
        using var owner = With(SessionHolderKind.Container);
        var host = Hosted(owner, FlagAndPrint());
        host.AtLine = true;
        host.OnSlot = (code, point) =>
        {
            if (point == SessionScriptPoint.RemoveItem && code == "amulet") owner.DestroyItem(owner.Version, "relic", new ItemCondition(20, 0, 0, false));
        };
        var result = owner.DestroyMapContainer(owner.Version, Exterior, "holder", Spot, junkPile: false, host);
        Assert.AreEqual(GameSessionDisposition.Changed, result.Disposition, result.Failure.ToString());
        Assert.IsTrue(owner.IsItemDestroyed("relic"));
        Assert.IsNull(Changed(owner, "relic", GameSessionOwner.ItemDroppedProperty));
        Assert.IsNotNull(Changed(owner, "amulet", GameSessionOwner.ItemDroppedProperty));
    }

    // ARC-SCRIPT-4522 (ledger IAT44; exe 0x43F1C0 → 0x463730 mode 1 → 0x43CCA0): a line of the walk that breaks the walking container goes through the break path, which has no walking guard
    // (the original has none either: only the destroyed bit gates). The break spills the items the walk has not reached, the walk's own item is dropped by the outer walk afterwards, and the container's
    // condition is written once (the outer walk's final write finds it destroyed). No item is dropped twice or lost, and the line that broke the container runs once.
    [TestMethod]
    public void A_line_that_breaks_the_walking_container_spills_the_unwalked_items_once_and_the_outer_walk_drops_its_own_item_and_writes_nothing_more()
    {
        using var owner = With(SessionHolderKind.Container);
        var host = Hosted(owner, FlagAndPrint());
        host.AtLine = true;
        var target = new SessionObjectTarget(Exterior, "holder", new SessionObjectBaseline
        {
            Kind = Arcanum.Simulation.Combat.DamageableObjectKind.Container, Points = 6, Material = Arcanum.Simulation.Combat.ObjectMaterial.Cloth, Cell = Spot,
            Openable = new SessionOpenableBaseline(Arcanum.Simulation.Locks.OpenableKind.Container, 0, 0, 0),
        });
        SessionObjectDamageResult? broke = null;
        bool? relicLiesAtBreak = null;
        host.OnSlot = (code, point) =>
        {
            if (point != SessionScriptPoint.RemoveItem || code != "amulet" || broke is not null) return;
            relicLiesAtBreak = Changed(owner, "relic", GameSessionOwner.ItemDroppedProperty) is not null;
            broke = owner.DamageObject(owner.Version, target, 100);
        };
        var result = owner.DestroyMapContainer(owner.Version, Exterior, "holder", Spot, junkPile: false, host);
        Assert.AreEqual(GameSessionDisposition.Changed, broke?.Disposition, "the break went through");
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure), result.Failure.ToString());
        Assert.AreEqual(false, relicLiesAtBreak, "at the break the walk is at the amulet: the relic is not reached yet");
        Assert.AreEqual(2, result.Messages.Count, "the amulet's and the relic's runs printed once each");
        Assert.AreEqual(true, ReadFlag(owner, 3));
        CollectionAssert.AreEqual(new[] { "amulet", "relic" }, host.RemoveAsks, "each flagged item's line ran once, the breaking line too; the break path itself runs none (the original's break runs every item's 28, found: ledger IAT44)");
        foreach (var item in new[] { "glass", "amulet", "relic" }) Assert.IsNotNull(Changed(owner, item, GameSessionOwner.ItemDroppedProperty), item + " was dropped by the walk or the break, once");
        Assert.AreEqual(SessionObjectCondition.Destroyed, owner.QueryObject(target).Condition);
        Assert.AreEqual((long)SessionObjectCondition.Destroyed, Changed(owner, "holder", GameSessionOwner.ObjectConditionProperty)! & 0xFF, "destroyed from the break's write; the outer walk's final write finds it destroyed");
        Assert.IsTrue(Changed(owner, "holder", GameSessionOwner.ObjectConditionProperty)! >> 8 != 0, "the spill cell is recorded, which is what puts the unflagged bread (never walked) on the ground");
        Assert.IsFalse(owner.IsItemDestroyed("relic"));
    }

    private static SessionObjectTarget BreakTarget() => new(Exterior, "holder", new SessionObjectBaseline
    {
        Kind = Arcanum.Simulation.Combat.DamageableObjectKind.Container, Points = 6, Material = Arcanum.Simulation.Combat.ObjectMaterial.Cloth, Cell = Spot,
        Openable = new SessionOpenableBaseline(Arcanum.Simulation.Locks.OpenableKind.Container, 0, 0, 0),
    });

    // ARC-SCRIPT-4540 (ledger IAT44; exe 0x43F1C0 → 0x463730 mode 1 → 0x467860): a broken container's whole list is walked last to first with no object-flag filter, each item taken out and its remove-item script (28) run with the container as the triggerer
    // before the next item is dropped, the container destroyed last. Over a host that applies at a line the session runs the walk that way; item k's script sees the items before it already on the ground.
    [TestMethod]
    public void A_broken_containers_whole_list_runs_each_items_remove_item_script_at_its_line_before_the_destroy()
    {
        using var owner = With(SessionHolderKind.Container);
        var host = Hosted(owner, FlagAndPrint());
        host.Numbers["bread"] = RemoveScript;
        host.AtLine = true;
        owner.AttachObjectBreakScripts(() => host);
        var target = BreakTarget();
        var seen = new Dictionary<string, (bool Amulet, bool Relic, bool Destroyed)>();
        host.OnSlot = (code, point) =>
        {
            if (point != SessionScriptPoint.RemoveItem || seen.ContainsKey(code)) return;
            seen[code] = (Changed(owner, "amulet", GameSessionOwner.ItemDroppedProperty) is not null, Changed(owner, "relic", GameSessionOwner.ItemDroppedProperty) is not null,
                owner.QueryObject(target).Condition == SessionObjectCondition.Destroyed);
        };
        var result = owner.DamageObject(owner.Version, target, 100);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, Arcanum.Simulation.Combat.ObjectBreak.ContainerSpilled), (result.Disposition, result.Failure, result.Hit?.Break));
        CollectionAssert.AreEqual(new[] { "amulet", "relic", "bread" }, host.RemoveAsks, "last item first, the unflagged bread too (no 0x400000 filter)");
        Assert.AreEqual((false, false), (seen["amulet"].Relic, seen["amulet"].Destroyed), "the first item's script sees no other item on the ground, the container whole");
        Assert.AreEqual((true, false), (seen["relic"].Amulet, seen["relic"].Destroyed), "the second item's script sees the first on the ground, the container whole");
        Assert.AreEqual((true, true, false), seen["bread"]);
        Assert.AreEqual(3, result.Messages.Count, "the lines of every run reach the break's result");
        Assert.AreEqual(true, ReadFlag(owner, 3));
        Assert.AreEqual(SessionObjectCondition.Destroyed, owner.QueryObject(target).Condition, "destroyed after the walk");
        foreach (var item in new[] { "bread", "relic", "amulet", "glass" }) Assert.IsNotNull(Changed(owner, item, GameSessionOwner.ItemDroppedProperty), item + " lies on the ground");
        Assert.AreEqual(4, owner.QueryItemDecays().Count(decay => decay.Entity is "bread" or "relic" or "amulet" or "glass"), "each dropped item decays");
    }

    // ARC-SCRIPT-4540 (IAT44): a line that breaks the container again runs a nested break over the list as it stands (the line's own item is already out): every item's script runs once and the outer walk skips what the nested one took.
    [TestMethod]
    public void A_line_that_breaks_the_container_again_in_its_break_walk_runs_every_script_once_and_the_outer_walk_skips_what_the_nested_one_took()
    {
        using var owner = With(SessionHolderKind.Container);
        var host = Hosted(owner, FlagAndPrint());
        host.Numbers["bread"] = RemoveScript;
        host.AtLine = true;
        owner.AttachObjectBreakScripts(() => host);
        var target = BreakTarget();
        SessionObjectDamageResult? nested = null;
        host.OnSlot = (code, point) =>
        {
            if (point == SessionScriptPoint.RemoveItem && code == "amulet" && nested is null) nested = owner.DamageObject(owner.Version, target, 100);
        };
        var result = owner.DamageObject(owner.Version, target, 100);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionDisposition.Changed), (result.Disposition, nested?.Disposition), result.Failure.ToString());
        CollectionAssert.AreEqual(new[] { "amulet", "relic", "bread" }, host.RemoveAsks, "each item's script ran once, the nested break's walk took the rest");
        Assert.AreEqual((1, 2), (result.Messages.Count, nested?.Messages.Count), "the outer walk printed its own item's line, the nested break its two");
        Assert.AreEqual(SessionObjectCondition.Destroyed, owner.QueryObject(target).Condition);
        foreach (var item in new[] { "bread", "relic", "amulet", "glass" }) Assert.IsNotNull(Changed(owner, item, GameSessionOwner.ItemDroppedProperty), item + " lies on the ground once");
    }

    // ARC-SCRIPT-4540 (review): the walk's drops and the break's own writes must fit the map's change budget together before anything is dropped; otherwise the planned spill stays (one write by the spill cell) and no script runs half way.
    [TestMethod]
    public void A_break_whose_walk_and_final_write_do_not_fit_the_change_budget_together_stays_the_planned_spill()
    {
        using var owner = With(SessionHolderKind.Container, new GameSessionLimits(maxChangesPerMap: 3));
        var host = Hosted(owner, FlagAndPrint());
        host.AtLine = true;
        owner.AttachObjectBreakScripts(() => host);
        var result = owner.DamageObject(owner.Version, BreakTarget(), 100);
        Assert.AreEqual((GameSessionDisposition.Changed, 0, 0), (result.Disposition, result.Messages.Count, host.RemoveAsks.Length), result.Failure.ToString());
        Assert.AreEqual(SessionObjectCondition.Destroyed, owner.QueryObject(BreakTarget()).Condition);
        Assert.IsNull(Changed(owner, "relic", GameSessionOwner.ItemDroppedProperty), "the spill cell carries the items: no per-item write");
    }

    // ARC-SCRIPT-4540: without an attached host (or one that does not apply at a line) the break spills as before and runs no script.
    [TestMethod]
    public void A_broken_container_without_a_line_host_spills_with_no_script_run()
    {
        using var owner = With(SessionHolderKind.Container);
        var host = Hosted(owner, FlagAndPrint());
        host.AtLine = false;
        owner.AttachObjectBreakScripts(() => host);
        var result = owner.DamageObject(owner.Version, BreakTarget(), 100);
        Assert.AreEqual((GameSessionDisposition.Changed, 0, 0), (result.Disposition, result.Messages.Count, host.RemoveAsks.Length));
    }

    [TestMethod]
    public void Without_a_script_host_an_invulnerable_item_with_a_remove_item_script_refuses_the_destroy_whole()
    {
        foreach (var kind in new[] { SessionHolderKind.Npc, SessionHolderKind.Container })
        {
            using var owner = With(kind);
            var refusal = kind == SessionHolderKind.Npc ? owner.DestroyMapNpcRefusal(Exterior, "holder", Spot) : owner.DestroyMapContainerRefusal(Exterior, "holder", Spot, junkPile: false);
            Assert.AreEqual(GameSessionFailure.ItemScriptUnsupported, refusal);
            var refused = kind == SessionHolderKind.Npc ? owner.DestroyMapNpc(owner.Version, Exterior, "holder", Spot) : owner.DestroyMapContainer(owner.Version, Exterior, "holder", Spot, junkPile: false);
            Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, 0L), (refused.Disposition, refused.Failure, owner.Version.Revision));
            Assert.IsNull(Changed(owner, "holder", GameSessionOwner.ObjectDestroyedProperty), "nothing is destroyed on a guess");
            Assert.IsNull(Changed(owner, "relic", GameSessionOwner.ItemDroppedProperty));
        }
    }

    [TestMethod]
    public void An_item_without_the_flag_or_the_point_needs_no_script_host()
    {
        using var owner = GameSessionOwner.Create(Descriptor() with { Hero = HeroStateTests.HalfElf() }).Owner!;
        var plain = InventoryStateTests.Facts(SessionItemType.Generic, 5600);
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, new(
            [new SessionSeedHolder("holder", SessionHolderKind.Npc, false, false, [], ["bread", "glass"])],
            [new SessionSeedItem("bread", plain with { ScriptPoints = [SessionScriptPoint.RemoveItem] }, null), new SessionSeedItem("glass", plain with { Invulnerable = true }, null)])).Failure);
        var result = owner.DestroyMapNpc(owner.Version, Exterior, "holder", Spot);
        Assert.AreEqual((GameSessionDisposition.Changed, 0), (result.Disposition, result.Messages.Count));
        Assert.IsNotNull(Changed(owner, "glass", GameSessionOwner.ItemDroppedProperty));
    }

    [TestMethod]
    public void A_remove_item_run_the_session_cannot_apply_refuses_the_destroy_before_any_effect()
    {
        using var owner = With(SessionHolderKind.Npc);
        var bad = Hosted(owner, C(ScrCatalogue.Action.SetGlobalFlag, (Number, 3)), C(ScrCatalogue.Action.AddEffect, ((byte)0, 0), (Number, 50), (Number, 5)), C(ScrCatalogue.Action.ReturnRunDefault));
        Assert.AreEqual(GameSessionFailure.ItemScriptUnsupported, owner.DestroyMapNpcRefusal(Exterior, "holder", Spot, bad));
        var refused = owner.DestroyMapNpc(owner.Version, Exterior, "holder", Spot, scripts: bad);
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, 0L, (bool?)false), (refused.Disposition, refused.Failure, owner.Version.Revision, ReadFlag(owner, 3)));
        Assert.IsNull(Changed(owner, "holder", GameSessionOwner.ObjectDestroyedProperty));
        Assert.IsNull(Changed(owner, "relic", GameSessionOwner.ItemDroppedProperty));
        var good = Hosted(owner, FlagAndPrint());
        Assert.IsNull(owner.DestroyMapNpcRefusal(Exterior, "holder", Spot, good));
    }

    [TestMethod]
    public void The_destroy_of_a_destroyed_npc_runs_nothing_again()
    {
        using var owner = With(SessionHolderKind.Npc);
        var host = Hosted(owner, FlagAndPrint());
        Assert.AreEqual(GameSessionDisposition.Changed, owner.DestroyMapNpc(owner.Version, Exterior, "holder", Spot, scripts: host).Disposition);
        host.Asked.Clear();
        var again = owner.DestroyMapNpc(owner.Version, Exterior, "holder", Spot, scripts: host);
        Assert.AreEqual((GameSessionDisposition.NoChange, 0, 0), (again.Disposition, again.Messages.Count, host.RemoveAsks.Length));
    }

    [TestMethod]
    public void The_used_up_items_remove_item_lines_come_with_its_result()
    {
        var owner = GameSessionOwner.Create(Descriptor() with { Hero = HeroStateTests.HalfElf() }).Owner!;
        using var _ = owner;
        var food = InventoryStateTests.Facts(SessionItemType.Food, 3600) with { ScriptPoints = [SessionScriptPoint.RemoveItem] };
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, new([], [new SessionSeedItem("nectar", food, new CellCoord(101, 200))])).Failure);
        var host = new Host(owner, "nectar");
        host.Programs[RemoveScript] = Program(C(ScrCatalogue.Action.PrintLine, (Number, 7), (Number, 0)), C(ScrCatalogue.Action.ReturnRunDefault));
        Assert.AreEqual(GameSessionDisposition.Changed, owner.PickUpItem(owner.Version, "nectar", Accept).Disposition);
        var used = owner.DestroyUsedItemWithLines(owner.Version, "nectar", host);
        Assert.AreEqual(GameSessionDisposition.Changed, used.Disposition);
        CollectionAssert.AreEqual(new[] { new SessionScriptMessage(RemoveScript, 7, 0, $"line 7 of {RemoveScript}") }, used.Messages.ToArray(), "the hero is the triggerer: the plain line variant");
        Assert.IsTrue(owner.IsItemDestroyed("nectar"));
    }
}
