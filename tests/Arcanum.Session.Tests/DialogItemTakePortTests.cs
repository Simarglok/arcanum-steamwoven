using Arcanum.Scripting.Dialog;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.InventoryStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// The dialog's non-negative IN action over the session (ARC-DEV-199, ledger DAC5, TK1–TK3). Over the synthetic seed of InventoryStateTests (virgil holds a ring 2804, a sword 2000, a vest 2800 and
// a ring copy 2804; the merchant holds coins 3200) and the half-elf hero (kit:1 name 4021, kit:2 name 2850, kit:3 name 2851). Entities and numbers are invented.
[TestClass]
public sealed class DialogItemTakePortTests
{
    private static readonly DialogParticipantId Pc = new(1), Npc = new(2), Other = new(3);
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;

    private static GameSessionOwner Hero()
    {
        var owner = HeroStateTests.CreateWith(HeroStateTests.HalfElf());
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, Seed()).Failure);
        return owner;
    }

    private static SessionDialogItemTakePort Port(GameSessionOwner owner, string? npc = "merchant", SessionInsertCheck? check = null, Action<string>? prepare = null, Func<string, Arcanum.Simulation.Movement.CellCoord?>? locationOf = null) =>
        new(owner, Pc, participant => participant == Npc ? npc : null, _ => check ?? Accept, prepare, locationOf);

    private static TakeItemCommand Take(int name, DialogParticipantId? pc = null) => new(Npc, pc ?? Pc, name);

    private static string[] List(GameSessionOwner owner, string holder) => owner.QueryHolderItems(holder)!.Select(item => item.Entity).ToArray();

    [TestMethod]
    public void The_first_hero_item_of_that_name_goes_to_the_npc_and_leaves_the_hero()
    {
        using var owner = Hero();
        var port = Port(owner);
        var revision = owner.Version.Revision;
        Assert.AreEqual(DialogCommandResult.Applied, port.Execute(Take(2850)));
        Assert.AreEqual(GameSessionDisposition.Changed, port.LastResult!.Value.Disposition);
        Assert.AreEqual(revision + 1, owner.Version.Revision);
        CollectionAssert.AreEqual(new[] { "kit:1", "kit:3" }, owner.QueryHeroKit().Select(item => item.Entity).ToArray());
        CollectionAssert.Contains(List(owner, "merchant"), "kit:2");
        // The item is not there for a second call: nobody holds one, the source's no-effect case.
        Assert.AreEqual(DialogCommandResult.Applied, port.Execute(Take(2850)));
        Assert.IsNull(port.LastResult);
        Assert.AreEqual(revision + 1, owner.Version.Revision);
    }

    [TestMethod]
    public void Nobody_holding_the_item_is_applied_without_a_change()
    {
        using var owner = Hero();
        var revision = owner.Version.Revision;
        Assert.AreEqual(DialogCommandResult.Applied, Port(owner).Execute(Take(9999)));
        Assert.AreEqual(revision, owner.Version.Revision);
        Assert.AreEqual(3, owner.QueryHeroKit().Count);
    }

    // ARC-SCRIPT-5456 (ledger TK5): the hero without the item, a follower with it.
    [TestMethod]
    public void The_first_item_of_the_first_follower_that_holds_one_goes_to_the_npc()
    {
        using var owner = Hero();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, "virgil").Disposition);
        var hold = new SessionDialogItemHoldPort(owner, Pc, participant => participant == Npc ? "merchant" : null, _ => null);
        Assert.IsTrue(hold.PartyHolds(new(Npc, Pc, 2804)));
        var prepared = new List<string>();
        var port = Port(owner, prepare: prepared.Add);
        var revision = owner.Version.Revision;
        Assert.AreEqual(DialogCommandResult.Applied, port.Execute(Take(2804)));
        CollectionAssert.Contains(prepared, "virgil");
        Assert.AreEqual((GameSessionDisposition.Changed, "ring", revision + 1), (port.LastResult!.Value.Disposition, port.LastResult.Value.Item, owner.Version.Revision));
        CollectionAssert.AreEqual(new[] { "sword", "vest", "ring-copy" }, List(owner, "virgil"));
        CollectionAssert.AreEqual(new[] { "coins", "ring" }, List(owner, "merchant"));
        foreach (var npc in new[] { "virgil", "merchant" })
            Assert.IsTrue(owner.QueryDanger(npc).Flags.HasFlag(Arcanum.Simulation.Ai.DangerFlags.CheckWield), $"{npc} re-wields at its next AI gate");
        // The condition and the action agree: they go on to the second ring, and then neither finds one.
        Assert.IsTrue(hold.PartyHolds(new(Npc, Pc, 2804)));
        Assert.AreEqual(DialogCommandResult.Applied, port.Execute(Take(2804)));
        CollectionAssert.AreEqual(new[] { "coins", "ring", "ring-copy" }, List(owner, "merchant"));
        Assert.IsFalse(hold.PartyHolds(new(Npc, Pc, 2804)));
        Assert.AreEqual(DialogCommandResult.Applied, port.Execute(Take(2804)));
        Assert.IsNull(port.LastResult);
        // The state survives a save.
        using var restored = Restore(owner.Capture());
        Assert.AreEqual(GameSessionFailure.None, restored.AttachMapInventory(Exterior, Seed()).Failure);
        CollectionAssert.AreEqual(new[] { "coins", "ring", "ring-copy" }, List(restored, "merchant"));
        CollectionAssert.AreEqual(new[] { "sword", "vest" }, List(restored, "virgil"));
    }

    [TestMethod]
    public void The_hero_gives_its_own_item_before_a_follower_is_asked()
    {
        using var owner = Hero();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, "virgil").Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.TakeItemFromNpc(owner.Version, "virgil", "ring", Accept).Disposition);
        Assert.AreEqual(DialogCommandResult.Applied, Port(owner).Execute(Take(2804)));
        CollectionAssert.AreEqual(new[] { "coins", "ring" }, List(owner, "merchant"), "the hero's ring went");
        CollectionAssert.Contains(List(owner, "virgil"), "ring-copy");
    }

    [TestMethod]
    public void A_follower_hands_over_an_item_it_wears()
    {
        using var owner = Hero();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, "virgil").Disposition);
        Assert.IsTrue(owner.QueryHolderItems("virgil")!.Single(item => item.Entity == "vest").Facts.Worn);
        Assert.AreEqual(DialogCommandResult.Applied, Port(owner).Execute(Take(2800)));
        CollectionAssert.DoesNotContain(List(owner, "virgil"), "vest");
        Assert.IsFalse(owner.QueryHolderItems("merchant")!.Single(item => item.Entity == "vest").Facts.Worn, "it lies in the npc's pack");
        Assert.AreEqual(0, owner.QueryNpcWorn("virgil")?.Worn.Count ?? 0);
    }

    // TK2 for a follower's item, worn or not: an npc with no leader destroys it, one the PC leads has it on its cell; the talk goes on.
    [TestMethod]
    [DataRow(2804, "ring", false)]
    [DataRow(2800, "vest", false)]
    [DataRow(2804, "ring", true)]
    [DataRow(2800, "vest", true)]
    public void A_refused_follower_hand_over_takes_the_fallback(int name, string item, bool led)
    {
        using var owner = Hero();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, "virgil").Disposition);
        if (led) Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, "merchant").Disposition);
        var cell = new Arcanum.Simulation.Movement.CellCoord(120, 210);
        var port = Port(owner, check: _ => SessionInsertVerdict.NoRoom, locationOf: _ => cell);
        var revision = owner.Version.Revision;
        Assert.AreEqual(DialogCommandResult.Applied, port.Execute(Take(name)));
        Assert.AreEqual((GameSessionDisposition.Changed, revision + 1), (port.LastResult!.Value.Disposition, owner.Version.Revision));
        CollectionAssert.DoesNotContain(List(owner, "virgil"), item);
        CollectionAssert.AreEqual(new[] { "coins" }, List(owner, "merchant"));
        Assert.AreEqual(!led, owner.IsItemDestroyed(item));
        var placed = owner.QueryPlacedItems().SingleOrDefault(lying => lying.Entity == item);
        Assert.AreEqual(led, placed is not null);
        if (placed is not null) Assert.AreEqual((cell, SessionPlacedSource.Pc, Exterior), (placed.Cell, placed.Source, placed.Origin!.Value));
        using var restored = Restore(owner.Capture());
        Assert.AreEqual(GameSessionFailure.None, restored.AttachMapInventory(Exterior, Seed()).Failure);
        CollectionAssert.DoesNotContain(List(restored, "virgil"), item);
        if (led) Assert.AreEqual(GameSessionDisposition.Changed, restored.PickUpItem(restored.Version, item, Accept).Disposition, "the hero can pick it up");
    }

    private sealed class Steps(Func<string, bool> worn) : ISessionItemTriggers
    {
        public List<string> Calls { get; } = [];
        public bool Supports(string item) => true;
        public SessionItemTriggerResult Fire(uint eventMask, string item, string holder, string? other = null, Arcanum.Simulation.Magic.SpellLocation tile = default, string? runOther = null) => SessionItemTriggerResult.None;
        public SessionItemTriggerResult Withdraw(uint eventMask, string item, string holder) { Calls.Add($"unwear {item} {holder} worn={worn(item)}"); return SessionItemTriggerResult.None; }
        public SessionItemTriggerResult Remove(string item, string holder) { Calls.Add($"remove {item} {holder} worn={worn(item)}"); return SessionItemTriggerResult.None; }
    }

    [TestMethod]
    public void The_spell_steps_of_a_handed_over_item_are_the_followers()
    {
        using var owner = Hero();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, "virgil").Disposition);
        var steps = new Steps(item => owner.QueryHolderItems("virgil")!.Any(held => held.Entity == item && held.Facts.Worn));
        owner.StandingItemTriggers = () => steps;
        Assert.AreEqual(DialogCommandResult.Applied, Port(owner).Execute(Take(2804)));
        Assert.AreEqual(DialogCommandResult.Applied, Port(owner).Execute(Take(2800)));
        CollectionAssert.AreEqual(new[] { "remove ring virgil worn=False", "unwear vest virgil worn=True", "remove vest virgil worn=False" }, steps.Calls);
    }

    [TestMethod]
    public void A_follower_carried_from_another_map_hands_over_its_item()
    {
        using var owner = HeroStateTests.CreateWith(HeroStateTests.HalfElf());
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, new([new("elder", SessionHolderKind.Npc, false, false, [], [])], [])).Failure);
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Cave, new([new("friend", SessionHolderKind.Npc, false, false, [], ["idol"])], [new("idol", Facts(SessionItemType.Generic, 5700), null)])).Failure);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, "friend").Disposition);
        Assert.AreEqual(DialogCommandResult.Applied, Port(owner, npc: "elder").Execute(Take(5700)));
        Assert.AreEqual(0, List(owner, "friend").Length);
        CollectionAssert.AreEqual(new[] { "idol" }, List(owner, "elder"));
    }

    // The case the viewer reaches: a summoned follower's generated item, no-drop at run time (ledger SUM3, RK13), is a made one.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_followers_made_no_drop_item_takes_the_fallback(bool led)
    {
        using var owner = Hero();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, "virgil").Disposition);
        if (led) Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, "merchant").Disposition);
        var kind = Facts(SessionItemType.Weapon, 2005).Kind;
        var made = owner.AddItemToNpc(owner.Version, "virgil", kind, Accept).Item!;
        owner.AttachItemNoDrop(prototype => prototype == kind.Prototype);
        Assert.AreEqual(GameSessionFailure.ItemNotDroppable, owner.HandItemBetweenNpcs(owner.Version, "virgil", "merchant", made, Accept).Failure);
        Assert.AreEqual(DialogCommandResult.Applied, Port(owner, locationOf: _ => new(120, 210)).Execute(Take(2005)));
        CollectionAssert.DoesNotContain(List(owner, "virgil"), made);
        CollectionAssert.DoesNotContain(List(owner, "merchant"), made);
        Assert.AreEqual(led ? SessionPlacedSource.Created : null, owner.QueryPlacedItems().SingleOrDefault(lying => lying.Entity == made)?.Source);
        using var restored = Restore(owner.Capture());
        Assert.AreEqual(led ? 1 : 0, restored.QueryPlacedItems().Count(lying => lying.Entity == made));
    }

    [TestMethod]
    public void The_npc_that_is_itself_the_first_follower_holding_the_item_keeps_it()
    {
        using var owner = Hero();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, "virgil").Disposition);
        var revision = owner.Version.Revision;
        var self = Port(owner, npc: "virgil");
        Assert.AreEqual(DialogCommandResult.Applied, self.Execute(Take(2804)));
        Assert.IsNull(self.LastResult);
        Assert.AreEqual(revision, owner.Version.Revision);
    }

    [TestMethod]
    public void A_follower_move_the_session_cannot_make_is_rejected_and_changes_nothing()
    {
        using var owner = Hero();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, "virgil").Disposition);
        var before = owner.Version;
        var port = Port(owner, check: _ => SessionInsertVerdict.NoRoom);
        // An npc led by the PC with no cell the host knows: neither the move nor its fallback is made.
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, "merchant").Disposition);
        before = owner.Version;
        Assert.AreEqual(DialogCommandResult.Rejected, port.Execute(Take(2804)));
        Assert.AreEqual((GameSessionFailure.InsertRefused, before), (port.LastResult!.Value.Failure, owner.Version));
        CollectionAssert.Contains(List(owner, "virgil"), "ring");
        Assert.AreEqual(GameSessionFailure.InvalidItem, owner.HandItemBetweenNpcs(owner.Version, "virgil", "virgil", "ring", Accept).Failure);
        Assert.AreEqual(GameSessionFailure.UnknownHolder, owner.HandItemBetweenNpcs(owner.Version, "virgil", "nobody", "ring", Accept).Failure);
        Assert.AreEqual(GameSessionFailure.UnknownHolder, owner.HandItemBetweenNpcs(owner.Version, "chest", "virgil", "ring", Accept).Failure);
        Assert.AreEqual(GameSessionFailure.ItemNotAvailable, owner.HandItemBetweenNpcs(owner.Version, "virgil", "merchant", "note", Accept).Failure);
        Assert.AreEqual(GameSessionFailure.ItemTypeUnsupported, owner.HandItemBetweenNpcs(owner.Version, "merchant", "virgil", "coins", Accept).Failure);
        Assert.AreEqual(GameSessionFailure.ItemScriptUnsupported, owner.HandItemBetweenNpcs(owner.Version, "corpse", "virgil", "torn", Accept).Failure);
        Assert.AreEqual(GameSessionFailure.StaleVersion, owner.HandItemBetweenNpcs(new(owner.Identity, before.Revision + 1), "virgil", "merchant", "ring", Accept).Failure);
        Assert.AreEqual(before, owner.Version);
    }

    [TestMethod]
    public void A_refused_hand_over_to_an_npc_with_no_leader_destroys_the_item()
    {
        // TK2 (ARC-DEV-238): the host's insert check refused, the transfer did not end with the NPC, the NPC has no leader: the item is destroyed and the action is over.
        using var owner = Hero();
        var revision = owner.Version.Revision;
        var port = Port(owner, check: _ => SessionInsertVerdict.NoRoom);
        Assert.AreEqual(DialogCommandResult.Applied, port.Execute(Take(2850)));
        Assert.AreEqual(GameSessionDisposition.Changed, port.LastResult!.Value.Disposition);
        Assert.AreEqual(revision + 1, owner.Version.Revision);
        CollectionAssert.AreEqual(new[] { "kit:1", "kit:3" }, owner.QueryHeroKit().Select(item => item.Entity).ToArray());
        CollectionAssert.DoesNotContain(List(owner, "merchant"), "kit:2");
        Assert.AreEqual(0, owner.QueryPlacedItems().Count);
        // It is gone for good: a second call finds nobody holding one.
        Assert.AreEqual(DialogCommandResult.Applied, port.Execute(Take(2850)));
        Assert.IsNull(port.LastResult);
        Assert.AreEqual(revision + 1, owner.Version.Revision);
    }

    [TestMethod]
    public void A_no_drop_item_fails_the_hand_over_at_the_remove_check_and_follows_the_same_fallback()
    {
        // ARC-WORLD-1283: 0x461CA0 refuses the no-drop item before the insert check (the host's check is never asked); the item's holder is still not the NPC, so 0x416091
        // destroys it for a leaderless NPC (TK2), as it does after a refused insert.
        using var owner = Hero();
        var kit = owner.QueryHeroKit().Single(item => item.Kind.Name == 2850);
        owner.AttachItemNoDrop(prototype => prototype == kit.Kind.Prototype);
        var asked = 0;
        var port = Port(owner, check: _ => { asked++; return SessionInsertVerdict.Accepted; });
        var revision = owner.Version.Revision;
        Assert.AreEqual(DialogCommandResult.Applied, port.Execute(Take(2850)));
        Assert.AreEqual(0, asked, "no insert check after the remove check's refusal");
        Assert.AreEqual(GameSessionDisposition.Changed, port.LastResult!.Value.Disposition);
        Assert.AreEqual(revision + 1, owner.Version.Revision);
        CollectionAssert.AreEqual(new[] { "kit:1", "kit:3" }, owner.QueryHeroKit().Select(item => item.Entity).ToArray());
        CollectionAssert.DoesNotContain(List(owner, "merchant"), "kit:2");
    }

    [TestMethod]
    public void A_refused_hand_over_to_an_npc_the_pc_leads_lays_the_item_on_its_cell()
    {
        using var owner = Hero();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, "virgil").Disposition);
        var revision = owner.Version.Revision;
        var cell = new Arcanum.Simulation.Movement.CellCoord(12, 34);
        var port = Port(owner, npc: "virgil", check: _ => SessionInsertVerdict.NoRoom, locationOf: entity => entity == "virgil" ? cell : null);
        Assert.AreEqual(DialogCommandResult.Applied, port.Execute(Take(2850)));
        CollectionAssert.AreEqual(new[] { "kit:1", "kit:3" }, owner.QueryHeroKit().Select(item => item.Entity).ToArray());
        var placed = owner.QueryPlacedItems().Single();
        Assert.AreEqual(("kit:2", cell), (placed.Entity, placed.Cell));
        CollectionAssert.DoesNotContain(List(owner, "virgil"), "kit:2");
        Assert.AreEqual(revision + 1, owner.Version.Revision, "one revision for the placement");
        // A leader whose cell the host cannot give, or one the ground cannot hold, is Rejected with the item still held.
        using var other = Hero();
        other.ForceJoinParty(other.Version, "virgil");
        var before = other.Version.Revision;
        Assert.AreEqual(DialogCommandResult.Rejected, Port(other, npc: "virgil", check: _ => SessionInsertVerdict.NoRoom).Execute(Take(2850)), "no cell");
        Assert.AreEqual(DialogCommandResult.Rejected, Port(other, npc: "virgil", check: _ => SessionInsertVerdict.NoRoom, locationOf: _ => new Arcanum.Simulation.Movement.CellCoord(-1, 5)).Execute(Take(2850)), "a cell off the ground");
        Assert.AreEqual(before, other.Version.Revision);
        Assert.AreEqual(3, other.QueryHeroKit().Count);
    }

    [TestMethod]
    public void The_session_refuses_to_settle_what_it_cannot_run_and_other_refusals_stay_rejected()
    {
        using var owner = Hero();
        var revision = owner.Version.Revision;
        Assert.AreEqual(GameSessionFailure.ItemNotAvailable, owner.SettleRefusedHandover(owner.Version, "kit:99", null).Failure);
        Assert.AreEqual(GameSessionFailure.InvalidItem, owner.SettleRefusedHandover(owner.Version, "", null).Failure);
        var stale = owner.Version;
        Assert.AreEqual(GameSessionDisposition.Changed, owner.SettleRefusedHandover(stale, "kit:1", null).Disposition);
        Assert.AreEqual(GameSessionFailure.StaleVersion, owner.SettleRefusedHandover(stale, "kit:3", null).Failure);
        // Only the host's refusal of the insert is the game's: an unknown holder, an unknown PC and the like fail the conversation as before.
        Assert.AreEqual(DialogCommandResult.Rejected, Port(owner, npc: null).Execute(Take(2851)), "an NPC the host does not map");
        Assert.AreEqual(DialogCommandResult.Rejected, Port(owner, npc: "nobody").Execute(Take(2851)), "a holder the session does not list");
        Assert.AreEqual(DialogCommandResult.Rejected, Port(owner).Execute(Take(2851, Other)), "another PC");
        Assert.AreEqual(revision + 1, owner.Version.Revision);
        Assert.AreEqual(2, owner.QueryHeroKit().Count);
    }
}
