using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.Simulation.Skills;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.InventoryStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

/// <summary>
/// The hero plants its coins on a victim (the plant branch of 0x4C7160 through 0x464830, ledger PP3, PP4, R5776-1): the check of any plant, min(coins, 100) into the victim's
/// one gold pile, the reaction of a noticed failure, no alignment change. ARC-SKILLS-5776. Entities and numbers are invented.
/// </summary>
[TestClass]
public sealed class PlantCoinsStateTests
{
    private const string Coins = SessionHeroGrid.GoldEntity;
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;
    private static readonly SessionInsertCheck Refuse = _ => SessionInsertVerdict.NoRoom;
    private static readonly SessionItemKind GoldPile = new(SessionItemType.Gold, 9056, 3200, 33200);

    private static GameSessionOwner Thief(int gold, int points = 20, SkillTraining training = SkillTraining.Master, ulong seed = 0)
    {
        var stats = HeroStateTests.Defaults(); stats[2] = 20;
        int[] basic = new int[12];
        basic[(int)Skill.PickPocket] = points | (int)training << 6;
        var hero = HeroStateTests.HalfElf(stats) with { Gold = gold, Advancement = SessionHeroAdvancement.None with { BasicSkills = [.. basic] } };
        var created = GameSessionOwner.Create(Descriptor() with { Hero = hero, RandomSeed = seed });
        Assert.AreEqual(GameSessionFailure.None, created.Failure);
        Assert.AreEqual(GameSessionFailure.None, created.Owner!.AttachMapInventory(Exterior, Seed()).Failure);
        return created.Owner;
    }

    private static SessionPickPocketResult Plant(GameSessionOwner owner, string npc = "virgil", int perception = 0, SessionInsertCheck? check = null, SessionItemKind? kind = null) =>
        owner.PickPocket(owner.Version, new(npc) { Perception = perception, Alignment = 200 }, PickPocketDirection.Plant, Coins, kind ?? GoldPile, check ?? Accept);

    private static string[] List(GameSessionOwner owner, string holder) =>
        [.. owner.QueryMapInventory(Exterior)!.Holders.Single(h => h.Entity == holder).Items.Select(item => item.Entity)];

    [TestMethod]
    public void AtMostAHundredCoinsMoveInOneRevisionIntoOnePileAndTheAlignmentStays()
    {
        using var owner = Thief(gold: 250);
        var (revision, draws, before) = (owner.Version.Revision, owner.QueryRandom().Draws, List(owner, "virgil"));
        var first = Plant(owner);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, true, 100), (first.Disposition, first.Failure, first.Check!.Success, first.Moved));
        Assert.AreEqual((revision + 1, draws + 2), (owner.Version.Revision, owner.QueryRandom().Draws), "the check and the move: one revision, two draws");
        Assert.AreEqual((150, (int?)100), (owner.QueryGold(), owner.QueryNpcGold("virgil")));
        Assert.AreEqual((false, (int?)null, 0), (first.Noticed, first.Alignment, owner.QueryHero()!.Alignment), "a plant changes no alignment");
        var pile = List(owner, "virgil").Except(before).Single();
        Assert.AreEqual(100, Plant(owner).Moved);
        // The last coins: all of them move and the hero's pile leaves its grid.
        Assert.AreEqual(50, Plant(owner).Moved);
        Assert.AreEqual((0, (int?)250), (owner.QueryGold(), owner.QueryNpcGold("virgil")));
        CollectionAssert.AreEqual(before.Append(pile).ToArray(), List(owner, "virgil"), "the coins join the pile the victim has");
        Assert.IsFalse(owner.QueryHeroGrid().Items.Any(item => item.Entity == Coins));
        using var loaded = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())));
        Assert.AreEqual(GameSessionFailure.None, loaded.AttachMapInventory(Exterior, Seed()).Failure);
        Assert.AreEqual((0, (int?)250), (loaded.QueryGold(), loaded.QueryNpcGold("virgil")), "after a save and load");
    }

    [TestMethod]
    public void TheCoinsJoinThePileTheMapGaveTheVictim()
    {
        using var owner = Thief(gold: 30);
        var before = List(owner, "merchant");
        Assert.AreEqual(5, owner.QueryNpcGold("merchant"));
        Assert.AreEqual(30, Plant(owner, "merchant", check: Refuse).Moved, "a pile that grows asks no insert check");
        Assert.AreEqual((0, (int?)35), (owner.QueryGold(), owner.QueryNpcGold("merchant")));
        CollectionAssert.AreEqual(before, List(owner, "merchant"));
    }

    // The pile's inventory art gives the size term of the check (5 × width × height, SC11, 0x4C8430), as for any planted item.
    [TestMethod]
    public void TheCheckCountsTheSizeOfThePilesArt()
    {
        using var small = Thief(gold: 30, training: SkillTraining.None);
        using var large = Thief(gold: 30, training: SkillTraining.None);
        small.AttachItemArtSizes((_, _) => (32, 32));
        large.AttachItemArtSizes((_, _) => (64, 64));
        Assert.AreEqual(15, Plant(large).Check!.Difficulty.Skill - Plant(small).Check!.Difficulty.Skill);
    }

    [TestMethod]
    public void AFailureKeepsTheCoinsAndIsNoticedByTheVictimsRollOrWhenItIsCritical()
    {
        bool rolled = false, critical = false;
        for (ulong seed = 0; seed < 400 && !(rolled && critical); seed++)
        {
            using var owner = Thief(gold: 250, points: 0, training: SkillTraining.None, seed);
            var result = Plant(owner, perception: 10);
            if (result.Check!.Success) continue;
            Assert.AreEqual((0, 250, (int?)0), (result.Moved, owner.QueryGold(), owner.QueryNpcGold("virgil")));
            if (result.Check.Critical) { Assert.AreEqual((true, (int?)null), (result.Noticed, result.PerceptionRoll)); critical = true; }
            else { Assert.AreEqual(result.PerceptionRoll!.Value <= 10, result.Noticed); rolled = true; }
        }
        Assert.IsTrue(rolled && critical, "both failures within 400 seeds");
    }

    [TestMethod]
    public void AMastersCriticalFailureIsNeverNoticed()
    {
        for (ulong seed = 0; seed < 400; seed++)
        {
            using var owner = Thief(gold: 250, points: 0, training: SkillTraining.Master, seed);
            var result = Plant(owner, perception: 20);
            if (result.Check!.Success || !result.Check.Critical) continue;
            Assert.AreEqual((false, 0, 250), (result.Noticed, result.Moved, owner.QueryGold()));
            return;
        }
        Assert.Fail("no critical failure in 400 seeds");
    }

    // A victim without a pile gets a new one (0x464970, then 0x4617F0 whose answer 0x464830 ignores): a refused one lies on the victim's tile and the plant still succeeded (R5776-1).
    [TestMethod]
    public void ANewPileTheVictimHasNoRoomForLiesOnItsTileAndThePlantSucceeded()
    {
        using var owner = Thief(gold: 250);
        owner.AttachHolderCells(_ => new CellCoord(7, 9));
        var result = Plant(owner, check: Refuse);
        Assert.AreEqual((GameSessionDisposition.Changed, 100, false), (result.Disposition, result.Moved, result.Noticed));
        Assert.AreEqual((150, (int?)0), (owner.QueryGold(), owner.QueryNpcGold("virgil")));
        var ground = owner.QueryPlacedItems().Single();
        Assert.AreEqual((SessionItemType.Gold, new CellCoord(7, 9)), (ground.Kind.Type, ground.Cell));
    }

    [TestMethod]
    public void NoCoinsOrAPileKindThatIsNotGoldIsRefusedBeforeAnyRoll()
    {
        using var poor = Thief(gold: 0);
        using var owner = Thief(gold: 250);
        foreach (var (session, result, failure) in new[]
        {
            (poor, Plant(poor), GameSessionFailure.ItemNotAvailable),
            (owner, Plant(owner, kind: default(SessionItemKind)), GameSessionFailure.InvalidItem),
        })
        {
            Assert.AreEqual((GameSessionDisposition.Rejected, failure), (result.Disposition, result.Failure));
            Assert.AreEqual((0L, 0L), (session.Version.Revision, (long)session.QueryRandom().Draws));
        }
    }
}
