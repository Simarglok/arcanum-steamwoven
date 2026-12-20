using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Skills;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.InventoryStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// ARC-DEV-4901 (ledger GH1..GH8): an NPC whose gold handle names the stack another NPC lists. In the Original setting the two share the stack for every
// amount, pay and receive path; Steamwoven reads each NPC's own list. The steal transfer asks the stack's parent to be the victim in both settings.
[TestClass]
public sealed class StaleGoldHandleStateTests
{
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;
    private static readonly SessionItemKind GoldPile = new(SessionItemType.Gold, 9056, 3200, 33200);

    private static GameSessionOwner Owner(RuleMode mode, bool ownPile = false)
    {
        var owner = HeroStateTests.CreateWith(HeroStateTests.HalfElf());
        owner.SelectRules(mode);
        var seed = new SessionMapInventorySeed(
            [
                new("stack-owner", SessionHolderKind.Npc, false, false, [], ["stack"]),
                new("sharer", SessionHolderKind.Npc, false, false, [], ownPile ? ["own"] : []) { StaleGoldHandle = "stack" },
                new("thief", SessionHolderKind.Npc, false, false, [], []),
            ],
            [new("stack", Facts(SessionItemType.Gold, 3200, quantity: 150), null), .. ownPile ? [new SessionSeedItem("own", Facts(SessionItemType.Gold, 3200, quantity: 60), null)] : Array.Empty<SessionSeedItem>()]);
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, seed).Failure);
        return owner;
    }

    [TestMethod]
    public void OriginalReadsPaysAndReceivesThroughTheNamedStack()
    {
        using var owner = Owner(RuleMode.Original);
        Assert.AreEqual(150, owner.QueryNpcGold("stack-owner"));
        Assert.AreEqual(150, owner.QueryNpcGold("sharer"), "the handle names the owner's stack");
        Assert.AreEqual(GameSessionDisposition.Changed, owner.GiveGoldToNpc(owner.Version, "sharer", 25, GoldPile, Accept).Disposition);
        Assert.AreEqual((175, 175), (owner.QueryNpcGold("stack-owner"), owner.QueryNpcGold("sharer")), "a receive goes into the shared stack");
        Assert.AreEqual(GameSessionDisposition.Changed, owner.TakeGoldFromNpc(owner.Version, "sharer", 75).Disposition);
        Assert.AreEqual((100, 100), (owner.QueryNpcGold("stack-owner"), owner.QueryNpcGold("sharer")), "a spend comes out of it");
        Assert.AreEqual(GameSessionFailure.GoldShort, owner.TakeGoldFromNpc(owner.Version, "sharer", 101).Failure);
    }

    [TestMethod]
    public void OriginalASpendOfTheWholeStackLeavesTheSharerWithNoGoldAndANewPileRepairsIt()
    {
        using var owner = Owner(RuleMode.Original);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.TakeGoldFromNpc(owner.Version, "sharer", 150).Disposition);
        Assert.AreEqual((0, 0), (owner.QueryNpcGold("stack-owner"), owner.QueryNpcGold("sharer")));
        Assert.AreEqual(GameSessionDisposition.Changed, owner.GiveGoldToNpc(owner.Version, "sharer", 10, GoldPile, Accept).Disposition);
        Assert.AreEqual((0, 10), (owner.QueryNpcGold("stack-owner"), owner.QueryNpcGold("sharer")), "the new pile is the sharer's own");
    }

    [TestMethod]
    public void SteamwovenReadsEachNpcsOwnList()
    {
        using var owner = Owner(RuleMode.Steamwoven);
        Assert.AreEqual((150, 0), (owner.QueryNpcGold("stack-owner"), owner.QueryNpcGold("sharer")));
        Assert.AreEqual(GameSessionFailure.GoldShort, owner.TakeGoldFromNpc(owner.Version, "sharer", 1).Failure);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.GiveGoldToNpc(owner.Version, "sharer", 25, GoldPile, Accept).Disposition);
        Assert.AreEqual((150, 25), (owner.QueryNpcGold("stack-owner"), owner.QueryNpcGold("sharer")));
    }

    [TestMethod]
    public void OriginalALootTakesAPileNamedFromTheSharersOwnList()
    {
        using var owner = Owner(RuleMode.Original, ownPile: true);
        Assert.AreEqual(150, owner.QueryNpcGold("sharer"), "the handle wins the read");
        Assert.AreEqual(GameSessionDisposition.Changed, owner.TakeGoldFromNpc(owner.Version, "sharer", 10, "own").Disposition, "a named pile of its own list is taken as given");
        Assert.AreEqual((150, 150), (owner.QueryNpcGold("stack-owner"), owner.QueryNpcGold("sharer")));
        Assert.AreEqual(GameSessionFailure.ItemNotAvailable, owner.TakeGoldFromNpc(owner.Version, "sharer", 1, "elsewhere").Failure);
    }

    [TestMethod]
    public void OriginalAMoveBetweenTwoNpcsOfOneSharedStackCreatesNoCoins()
    {
        using var owner = Owner(RuleMode.Original);
        var moved = owner.MoveGoldBetweenNpcs(owner.Version, "stack-owner", "sharer", 40, GoldPile, Accept);
        Assert.AreEqual(GameSessionDisposition.NoChange, moved.Disposition);
        Assert.AreEqual((150, 150), (owner.QueryNpcGold("stack-owner"), owner.QueryNpcGold("sharer")));
    }

    private static SessionNpcPickPocket Steal(string victim)
    {
        int[] basic = new int[12];
        basic[(int)Skill.PickPocket] = 20 | (int)SkillTraining.Master << 6;
        var sheet = new SessionNpcAdvancement("thief", new(CharacterRace.Human, false, [8, 8, 8, 8, 20, 8, 8, 8], 0, 0, 1, 0,
            [.. basic], [.. new int[4]], [.. new int[16]], [.. new int[8]], 0, 0, 0, 0), 0);
        return new(SessionLifeTarget.Critter("thief", new LifeFacts(), new LifeState(0, 0, 0, LifeConditions.None, 0)), sheet, AdvancementModifiers.None, victim, GoldPile, Accept) { Perception = 1 };
    }

    [TestMethod]
    public void AStealThroughAStackAnotherNpcListsMovesNothingAndIsNotNoticed()
    {
        using var owner = Owner(RuleMode.Original);
        for (var attempt = 0; attempt < 30; attempt++)
        {
            var result = owner.PickPocketByNpc(owner.Version, Steal("sharer"));
            Assert.AreEqual(GameSessionDisposition.Changed, result.Disposition);
            Assert.AreEqual(0, result.Moved, "the stack's parent is not the victim");
            Assert.IsFalse(result.Noticed);
        }
        Assert.AreEqual((150, 0), (owner.QueryNpcGold("stack-owner"), owner.QueryNpcGold("thief")));
    }

    [TestMethod]
    public void AStealFromTheStacksOwnerStillMovesCoinsInBothSettings()
    {
        foreach (var mode in new[] { RuleMode.Original, RuleMode.Steamwoven })
        {
            using var owner = Owner(mode);
            var moved = 0;
            for (var attempt = 0; attempt < 30 && moved == 0; attempt++) moved = owner.PickPocketByNpc(owner.Version, Steal("stack-owner")).Moved;
            Assert.AreEqual(100, moved, mode.ToString());
            Assert.AreEqual((50, 100), (owner.QueryNpcGold("stack-owner"), owner.QueryNpcGold("thief")), mode.ToString());
        }
    }
}
