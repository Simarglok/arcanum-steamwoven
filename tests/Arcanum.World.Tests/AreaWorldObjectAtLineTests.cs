using Arcanum.Data.Area;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-SCRIPT-4358 (ledger IAT11, NSC1): create object, create item, transfer item, destroy item named, set lock state and toggle open or closed of the heartbeat run apply at their line, in action order, through the
/// paths the finish uses (invented content stack and map, no original data): the next line reads the host's state, no overlay is consulted, and a request collected earlier keeps the later ones collected (the guard).</summary>
public sealed partial class AreaWorldObjectScriptTests
{
    private static ScrEffects Effects(AreaScriptedUse run) => run.Run!.Effects;

    [TestMethod]
    public void A_transfer_applies_at_its_line_so_the_next_line_reads_the_hero_holding_the_item()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var npc = Row(2, NpcType, ScrPoint.Heartbeat, 900);
            SeedNpc(session, npc);
            var host = Host(session, content, null, npc);
            var run = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            Assert.AreEqual(0, Effects(run).ObjectStates.Count, "applied at its line, not collected");
            Assert.IsTrue(host.GlobalFlag(AtLineFlag), "the next line read the item on the hero");
            Assert.IsTrue(session.QueryPcInventory().Any(item => item.Entity == "ring"));
        });
    }

    [TestMethod]
    public void A_destroy_item_named_applies_at_its_line_so_the_next_line_reads_the_item_gone()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var npc = Row(2, NpcType, ScrPoint.Heartbeat, 901);
            var entity = SeedNpc(session, npc);
            var host = Host(session, content, null, npc);
            var run = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            Assert.AreEqual(0, Effects(run).ObjectStates.Count);
            Assert.IsTrue(host.GlobalFlag(AtLineFlag), "the next line read the item gone");
            CollectionAssert.AreEqual(new[] { "sword" }, session.QueryMapInventory(new(1))!.Holders.Single(h => h.Entity == entity).Items.Select(item => item.Entity).ToArray());
        });
    }

    [TestMethod]
    public void A_create_item_applies_at_its_line_so_the_next_line_reads_the_item_held()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var npc = Row(2, NpcType, ScrPoint.Heartbeat, 902);
            var entity = AreaUseScriptHost.EntityId(npc);
            Assert.AreEqual(GameSessionFailure.None, session.AttachMapInventory(new(1), new SessionMapInventorySeed([new(entity, SessionHolderKind.Npc, false, true, [], [])], [])).Failure);
            var host = Host(session, content, null, npc);
            var run = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            Assert.AreEqual(0, Effects(run).ObjectStates.Count);
            Assert.IsTrue(host.GlobalFlag(AtLineFlag), "the next line read the new item");
        });
    }

    [TestMethod]
    public void A_toggle_open_applies_at_its_line_so_the_next_line_reads_the_portal_open()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var door = Gate(0);
            var npc = Row(2, NpcType, ScrPoint.Heartbeat, 903);
            var facts = Door(door)(new(1, AreaUseScriptHost.EntityId(door)))!;
            var host = Host(session, content, World(Door(door)), door, npc);
            var run = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            Assert.AreEqual(0, Effects(run).ObjectStates.Count, "applied at its line, not collected");
            Assert.IsTrue(host.GlobalFlag(AtLineFlag), "the next line read the portal open");
            Assert.IsTrue(session.QueryOpenable(facts.Openable, facts.Baseline).Open);
        });
    }

    // The kill's hook runs at the kill's line: what an earlier at-line effect did is already in the session then, and what a later one does is not.
    [TestMethod]
    public void A_set_lock_state_applies_at_its_line_before_the_kill_after_it()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var door = Gate(0);
            var npc = Row(2, NpcType, ScrPoint.Heartbeat, 904);
            var facts = Door(door)(new(1, AreaUseScriptHost.EntityId(door)))!;
            var lockedAtKill = new List<bool>();
            var world = World(Door(door)) with { Kill = _ => { lockedAtKill.Add(session.QueryOpenable(facts.Openable, facts.Baseline).Locked); return true; } };
            var run = Host(session, content, world, door, npc).RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            CollectionAssert.AreEqual(new[] { true }, lockedAtKill, "locked before the kill's line ran");
            Assert.AreEqual(0, Effects(run).ObjectStates.Count);
            Assert.IsTrue(session.QueryOpenable(facts.Openable, facts.Baseline).Locked);
        });
    }

    [TestMethod]
    public void A_create_object_applies_at_its_line_before_the_kill_after_it()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var npc = Row(2, NpcType, ScrPoint.Heartbeat, 905);
            AreaUseScriptHost? host = null;
            var madeAtKill = new List<int>();
            var world = AreaScriptEmptyWorld.World with { PcCell = () => new CellCoord(12, 22), Item = number => number == 10041 ? new AreaPrototypeItem(Herb, 0x1234, new(1)) : null, DropMap = () => new AreaUseScriptHostTests.OpenMap(),
                Kill = _ => { madeAtKill.Add(session.QueryPlacedItems().Count); return true; } };
            host = new(session, 1, [npc], [], content, world);
            var run = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            CollectionAssert.AreEqual(new[] { 1 }, madeAtKill, "the item was on the ground when the kill's line ran");
            Assert.AreEqual(0, Effects(run).Creations.Count, "made at its line, not collected");
            Assert.AreEqual(1, host.TakeCreations().Count, "noted for the viewer as a finish's creation is");
        });
    }

    // ARC-SCRIPT-4675 (NSC1): a sound and an eye candy are no change, so what follows applies at its line and the next line reads it.
    [TestMethod]
    public void A_transfer_after_a_sound_and_an_eye_candy_applies_at_its_line()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var npc = Row(2, NpcType, ScrPoint.Heartbeat, 906);
            SeedNpc(session, npc);
            var host = Host(session, content, null, npc);
            var run = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            Assert.AreEqual(0, Effects(run).ObjectStates.Count);
            Assert.IsTrue(host.GlobalFlag(AtLineFlag), "the line after the transfer found the item with the hero");
        });
    }

    // ARC-SCRIPT-4675: set faction was never offered; the get faction after it reads it now.
    [TestMethod]
    public void A_set_faction_after_a_sound_is_read_by_the_next_line()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var npc = Row(2, NpcType, ScrPoint.Heartbeat, 907);
            SeedNpc(session, npc);
            var host = Host(session, content, null, npc);
            var run = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            Assert.AreEqual(0, Effects(run).ObjectStates.Count);
            Assert.IsTrue(host.GlobalFlag(AtLineFlag), "the line after the set faction read the new faction");
        });
    }

    // ARC-SCRIPT-4357 review nit: the remove-item script of a destroyed item prints a line; applied at its line the line joins the run's own.
    [TestMethod]
    public void The_remove_item_line_of_an_item_destroyed_at_its_line_joins_the_runs_lines()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var npc = Row(2, NpcType, ScrPoint.Heartbeat, 901);
            SeedNpc(session, npc, ringScriptPoints: [SessionScriptPoint.RemoveItem]);
            var host = new AreaUseScriptHost(session, 1, [npc], [], content, World()) { ItemScripts = new RemoveLineHost() };
            var run = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            Assert.IsTrue(host.GlobalFlag(AtLineFlag), "the destroy applied at its line");
            CollectionAssert.AreEqual(new[] { "line" }, run.Printed.Select(line => line.Text).ToArray(), "the remove-item line is the run's");
        });
    }

    internal sealed class RemoveLineHost : ISessionItemScriptHost
    {
        private const int RemoveScript = 704;
        private static readonly ScrProgram Printing = AreaAiShotTests.PickupScripts.Make(skip: false);

        /// <summary>ARC-SCRIPT-4670: the script of every other item's get point, which prints too; 0 for none. Each line's text then names its script, so an order can be read.</summary>
        public int GetScript { get; init; }

        public ScrSlot? Slot(ScrObjectRef attachee, int point) => attachee.Code == "ring" && point == SessionScriptPoint.RemoveItem ? new ScrSlot(RemoveScript, 0, 0)
            : GetScript != 0 && attachee.Code != "ring" && point == SessionScriptPoint.Get ? new ScrSlot(GetScript, 0, 0) : null;
        public ScrScriptLookup Script(int number) => number == RemoveScript || number == GetScript && GetScript != 0 ? ScrScriptLookup.Of(Printing) : ScrScriptLookup.Missing;
        public bool GlobalFlag(int index) => false;
        public int StoryState() => throw new InvalidOperationException("not admitted");
        public bool IsMonsterGenerator(ScrObjectRef attachee) => false;
        public ScrDialogState DialogState(ScrObjectRef attachee) => ScrDialogState.Normal;
        public ScrTrapCheck CheckTrapBeforeUse(ScrObjectRef triggerer, ScrObjectRef attachee) => ScrTrapCheck.NoTrap;
        public bool IsTrapObject(ScrObjectRef attachee) => false;
        public ScrObjectRef? Player() => new(1, SessionEventKinds.PlayerEntity);
        public ScrObjectRef? Leader(ScrObjectRef critter) => null;
        public bool IsJilted(ScrObjectRef critter) => false;
        public bool IsPc(ScrObjectRef critter) => critter.Code == SessionEventKinds.PlayerEntity;
        public SessionPrintedLine PrintedLine(int script, int line) => new(SessionPrintedLineStatus.Shown, GetScript == 0 ? "line" : $"line of {script}", "test");
        public SessionPrintedLine PrintedLineForNpc(int script, int line) => PrintedLine(script, line);
    }
}
