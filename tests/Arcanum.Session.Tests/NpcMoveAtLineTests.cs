using Arcanum.Simulation.Combat;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.InsertItemScriptTests;
using static Arcanum.Session.Tests.NpcThrowStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// ARC-SCRIPT-4628 (ledger IAT22; exe 0x4617F0 → 0x461810, 0x461CA0): with a host that applies nothing at a line itself (and no shown map) the NPC-side moves are made first and each item event script is asked after its part of the move. The probe
// reads the session when a run asks for the item's script slot, which is the run's turn. Synthetic seeds.
[TestClass]
public sealed class NpcMoveAtLineTests
{
    private const string Npc = "virgil";
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;

    // Every slot is empty, so no script runs: only the moment each one is asked matters.
    private sealed class Probe(Action<string, int> asked) : ISessionItemScriptHost
    {
        public ScrSlot? Slot(ScrObjectRef attachee, int point) { asked(attachee.Code, point); return null; }
        public ScrScriptLookup Script(int number) => ScrScriptLookup.Missing;
        public bool GlobalFlag(int index) => false;
        public int StoryState() => 0;
        public bool IsMonsterGenerator(ScrObjectRef attachee) => false;
        public ScrDialogState DialogState(ScrObjectRef attachee) => ScrDialogState.Normal;
        public ScrTrapCheck CheckTrapBeforeUse(ScrObjectRef triggerer, ScrObjectRef attachee) => ScrTrapCheck.NoTrap;
        public bool IsTrapObject(ScrObjectRef attachee) => false;
        public ScrObjectRef? Player() => new ScrObjectRef(Exterior.RuntimeMap, SessionEventKinds.PlayerEntity);
        public ScrObjectRef? Leader(ScrObjectRef critter) => null;
        public bool IsJilted(ScrObjectRef critter) => false;
        public bool IsPc(ScrObjectRef critter) => critter.Code == SessionEventKinds.PlayerEntity;
        public SessionPrintedLine PrintedLine(int script, int line) => new(SessionPrintedLineStatus.Shown, "line", "test");
    }

    private static GameSessionOwner Open(SessionSeedHolder holder, params SessionSeedItem[] items)
    {
        var owner = GameSessionOwner.Create(Descriptor() with { Hero = HeroStateTests.HalfElf() }).Owner!;
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, new([holder], items)).Failure);
        return owner;
    }

    private static string[] Listed(GameSessionOwner owner) => owner.QueryMapInventory(Exterior)!.Holders.Single(holder => holder.Entity == Npc).Items.Select(item => item.Entity).ToArray();
    private static bool PcHolds(GameSessionOwner owner, string item) => owner.QueryPcInventory().Any(held => held.Entity == item);
    private static SessionSeedHolder Holder(bool dead, params string[] items) => new(Npc, SessionHolderKind.Npc, dead, false, [], items);

    [TestMethod]
    public void AnNpcsPickupAsksTheInsertItemScriptOnceTheItemIsListed()
    {
        using var owner = Open(Holder(false),
            new SessionSeedItem("relic", InventoryStateTests.Facts(SessionItemType.Armor, 2901, 0, 0, null, SessionScriptPoint.InsertItem), new Arcanum.Simulation.Movement.CellCoord(90, 200)));
        var at = new List<bool>();
        var host = new Probe((item, point) => { if (point == SessionScriptPoint.InsertItem) at.Add(Listed(owner).Contains(item)); });
        Assert.AreEqual(GameSessionDisposition.Changed, owner.PickUpItemByNpc(owner.Version, Npc, "relic", Accept, scripts: host).Disposition);
        CollectionAssert.AreEqual(new[] { true }, at);
    }

    [TestMethod]
    public void AWornItemTakenFromAnNpcRunsWieldOffThenRemoveItemThenInsertItemAfterTheMove()
    {
        using var owner = Open(Holder(true, "helm"), new SessionSeedItem("helm",
            InventoryStateTests.Facts(SessionItemType.Armor, 3800, 1000, 0, null, SessionScriptPoint.WieldOff, SessionScriptPoint.RemoveItem, SessionScriptPoint.InsertItem), null));
        var at = new List<(int, bool)>();
        var host = new Probe((item, point) =>
        {
            if (point is SessionScriptPoint.WieldOff or SessionScriptPoint.RemoveItem or SessionScriptPoint.InsertItem) at.Add((point, PcHolds(owner, item)));
        });
        var wearer = new SessionNpcWieldScripts(host, SessionLifeTarget.Critter(Npc, new LifeFacts(), LifeState.Unharmed), new int[SessionCritterIndexedWrites.StatCount]);
        var looted = owner.LootItem(owner.Version, Npc, "helm", Accept, host, npcWearer: wearer);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (looted.Disposition, looted.Failure));
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.WieldOff, true), (SessionScriptPoint.RemoveItem, true), (SessionScriptPoint.InsertItem, true) }, at);
    }

    [TestMethod]
    public void AGiveToAnNpcAsksItsScriptsAfterTheMove()
    {
        using var owner = Open(Holder(false, "idol"),
            new SessionSeedItem("idol", InventoryStateTests.Facts(SessionItemType.Generic, 5600, 0, 0, null, SessionScriptPoint.RemoveItem, SessionScriptPoint.InsertItem), null));
        var at = new List<(int, bool)>();
        var giving = false;
        var host = new Probe((item, point) =>
        {
            if (giving && point is SessionScriptPoint.RemoveItem or SessionScriptPoint.InsertItem) at.Add((point, Listed(owner).Contains(item)));
        });
        Assert.AreEqual(GameSessionDisposition.Changed, owner.TakeItemFromNpc(owner.Version, Npc, "idol", Accept, host).Disposition);
        giving = true;
        Assert.AreEqual(GameSessionDisposition.Changed, owner.GiveItemToNpc(owner.Version, Npc, "idol", Accept, scripts: host).Disposition);
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.RemoveItem, true), (SessionScriptPoint.InsertItem, true) }, at);
    }
}
