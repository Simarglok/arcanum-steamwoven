using System.Text;
using Arcanum.Simulation.Character;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using GuardWorld = Arcanum.Session.Tests.NpcWieldItemScriptTests.World;
using static Arcanum.Session.Tests.InventoryStateTests;
using static Arcanum.Session.Tests.NpcWieldItemScriptTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// ARC-SCRIPT-4021 (ledger IV101; 0x4B0980 cases 22 and 23, 0x465530): each magick or tech point write of a follower's auto-level scheme rewields the NPC. Over a synthetic guard wearing a helmet whose wield-off
// script prints a line (one line a rewield); schemes and script numbers are invented.
[TestClass]
public sealed class NpcAutoLevelRewieldTests
{
    private const string Guard = "oid:guard";

    private static AutoLevelScheme Scheme(string text) => AutoLevelRules.Parse(Encoding.ASCII.GetBytes(text)).Scheme!;

    private static (GameSessionOwner Owner, GuardWorld World) Wearing()
    {
        var rules = SessionAutoLevelRules.Create(new Dictionary<int, AutoLevelScheme> { [61] = Scheme("fire 2"), [62] = Scheme("st 9"), [63] = Scheme("gun_smithy 1, repair 4") },
            AutoLevelRules.DefaultSpellWillpower)!;
        var owner = GameSessionOwner.Create(Descriptor() with { Hero = HeroStateTests.HalfElf(), Experience = ExperienceStateTests.Rules(), AutoLevel = rules }).Owner!;
        var helm = new SessionSeedItem("helm", Facts(SessionItemType.Armor, 3800, 1000, 0, null, SessionScriptPoint.WieldOff), null);
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior,
            new SessionMapInventorySeed([new(Guard, SessionHolderKind.Npc, false, false, [], ["helm"])], [helm])).Failure);
        var world = new GuardWorld();
        world.Scripts.Slots[("helm", SessionScriptPoint.WieldOff)] = Say;
        return (owner, world);
    }

    // A level 1 human with every primary stat 8 and ten unspent points.
    private static SessionNpcAdvancement Follower(int scheme) => new(Guard, new(CharacterRace.Human, false,
        [.. Enumerable.Repeat(8, 8)], 0, 0, 1, 10, [.. new int[12]], [.. new int[4]], [.. new int[16]], [.. new int[8]], 0, 0, 0, 0), scheme);

    [TestMethod]
    public void EverySpellASchemeLearnsRewieldsTheNpcOverTheMagickPointsAsWritten()
    {
        var (owner, world) = Wearing();
        using var session = owner;
        var seen = new List<(int Magick, int Rank)>();
        world.Scripts.Printed = () => { var sheet = owner.QueryNpcAdvancement(Guard)!.Sheet; seen.Add((sheet.MagickPoints, sheet.Colleges[4])); };
        var up = owner.LevelFollower(owner.Version, Follower(61), AdvancementModifiers.None, new(1, 2), world.NpcWieldScripts(Exterior, Guard));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, GameSessionFailure.None), (up.Disposition, up.Failure, up.RewieldFailure));
        // The points are stored before the rewield and the rank after it.
        CollectionAssert.AreEqual(new[] { (1, 0), (2, 1) }, seen);
        CollectionAssert.AreEqual(new[] { "npc line", "npc line" }, up.Messages.Select(message => message.Text).ToArray());
        Assert.AreEqual((2, 2), (owner.QueryNpcAdvancement(Guard)!.Sheet.MagickPoints, owner.QueryNpcAdvancement(Guard)!.Sheet.Colleges[4]));
        Assert.AreEqual(up.Version, owner.Version);
    }

    [TestMethod]
    public void ADegreeAndEachTechSkillPointRewield()
    {
        var (owner, world) = Wearing();
        using var session = owner;
        var up = owner.LevelFollower(owner.Version, Follower(63), AdvancementModifiers.None, new(1, 2), world.NpcWieldScripts(Exterior, Guard));
        var writes = up.Scheme!.Purchases.Count(purchase => purchase.Track is AdvancementTrack.TechDiscipline or AdvancementTrack.TechSkill);
        Assert.IsTrue(writes > 1);
        Assert.AreEqual((GameSessionFailure.None, writes), (up.RewieldFailure, up.Messages.Count));
    }

    [TestMethod]
    public void TheMissedStepsOfAWaitingFollowerRewieldToo()
    {
        var (owner, world) = Wearing();
        using var session = owner;
        Assert.AreEqual(GameSessionDisposition.Changed, owner.JoinParty(owner.Version, Guard, PartyStateTests.Facts(), false).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.WaitParty(owner.Version, Guard).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.DeferFollowerLevel(owner.Version, Guard, new(1, 2)).Disposition);
        var applied = owner.ApplyMissedFollowerLevels(owner.Version, Follower(61), AdvancementModifiers.None, world.NpcWieldScripts(Exterior, Guard));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, 2), (applied.Disposition, applied.RewieldFailure, applied.Messages.Count));
        Assert.AreEqual(applied.Version, owner.Version);
    }

    [TestMethod]
    public void ARewieldRefusedPartWayChangesNothingOfItsOwnAndTheLevelStands()
    {
        var (owner, world) = Wearing();
        using var session = owner;
        // After the first rewield's line the script becomes one the session cannot apply (an effect on the item).
        world.Scripts.Printed = () => world.Scripts.Programs[Say] = world.Scripts.Programs[Broken];
        var up = owner.LevelFollower(owner.Version, Follower(61), AdvancementModifiers.None, new(1, 2), world.NpcWieldScripts(Exterior, Guard));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.ItemScriptUnsupported, 1), (up.Disposition, up.RewieldFailure, up.Messages.Count));
        Assert.AreEqual((2, 2), (owner.QueryNpcAdvancement(Guard)!.Sheet.MagickPoints, owner.QueryNpcAdvancement(Guard)!.Sheet.Colleges[4]));
        Assert.AreEqual(up.Version, owner.Version);
    }

    [TestMethod]
    public void TheEyeCandyEachRewieldPlaysIsKeptInTheResult()
    {
        var (owner, world) = Wearing();
        using var session = owner;
        world.Scripts.Slots[("helm", SessionScriptPoint.WieldOff)] = Play;
        var up = owner.LevelFollower(owner.Version, Follower(61), AdvancementModifiers.None, new(1, 2), world.NpcWieldScripts(Exterior, Guard));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (up.Disposition, up.RewieldFailure));
        CollectionAssert.AreEqual(new[] { 7, 7 }, up.EyeCandies.Select(candy => candy.Number).ToArray(), "one rewield after each of the two point writes");
    }

    // The hero and the guard went to the cave: the guard's list stays on its home map's seed, which is still attached; the cave's seed does not list it.
    private static (GameSessionOwner Owner, GuardWorld World) Away()
    {
        var (owner, world) = Wearing();
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Cave, new([], [])).Failure);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.PlaceActor(owner.Version, Start with { Map = Cave }).Disposition);
        return (owner, world);
    }

    [TestMethod]
    public void AFollowerAwayFromItsHomeMapIsRewieldedByThePointsItsSchemeBuys_ARC_SCRIPT_5708()
    {
        var (owner, world) = Away();
        using var session = owner;
        world.Scripts.Carried["helm"] = [SessionScriptPoint.WieldOff];
        var up = owner.LevelFollower(owner.Version, Follower(61), AdvancementModifiers.None, new(1, 2), world.NpcWieldScripts(Cave, Guard));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, 2), (up.Disposition, up.RewieldFailure, up.Messages.Count), "wield off after each of the two point writes");
        Assert.AreEqual(up.Version, owner.Version);
    }

    [TestMethod]
    public void AFollowerAwayFromItsHomeMapWithNoWieldScriptReportsNothing_ARC_SCRIPT_5708()
    {
        var owner = GameSessionOwner.Create(Descriptor() with { Hero = HeroStateTests.HalfElf(), Experience = ExperienceStateTests.Rules(),
            AutoLevel = SessionAutoLevelRules.Create(new Dictionary<int, AutoLevelScheme> { [61] = Scheme("fire 2") }, AutoLevelRules.DefaultSpellWillpower)! }).Owner!;
        using var session = owner;
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, new([new(Guard, SessionHolderKind.Npc, false, false, [], ["helm"])],
            [new("helm", Facts(SessionItemType.Armor, 3800, 1000), null)])).Failure);
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Cave, new([], [])).Failure);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.PlaceActor(owner.Version, Start with { Map = Cave }).Disposition);
        var up = owner.LevelFollower(owner.Version, Follower(61), AdvancementModifiers.None, new(1, 2), new GuardWorld().NpcWieldScripts(Cave, Guard));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, 0), (up.Disposition, up.RewieldFailure, up.Messages.Count));
    }

    [TestMethod]
    public void AFollowerAwayWhoseItemRowTheHostCannotReadIsStillReported_ARC_SCRIPT_5708()
    {
        var (owner, world) = Away();
        using var session = owner;
        var up = owner.LevelFollower(owner.Version, Follower(61), AdvancementModifiers.None, new(1, 2), world.NpcWieldScripts(Cave, Guard));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.ItemScriptUnsupported, 0), (up.Disposition, up.RewieldFailure, up.Messages.Count));
    }

    [TestMethod]
    public void ASchemeThatWritesNoPointRewieldsNothing()
    {
        var (owner, world) = Wearing();
        using var session = owner;
        var up = owner.LevelFollower(owner.Version, Follower(62), AdvancementModifiers.None, new(1, 2), world.NpcWieldScripts(Exterior, Guard));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, 0), (up.Disposition, up.RewieldFailure, up.Messages.Count));
    }

    [TestMethod]
    public void WithoutAScriptHostTheLevelStandsAndTheRewieldIsReported()
    {
        var (owner, _) = Wearing();
        using var session = owner;
        var up = owner.LevelFollower(owner.Version, Follower(61), AdvancementModifiers.None, new(1, 2));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.ItemScriptUnsupported, 0), (up.Disposition, up.RewieldFailure, up.Messages.Count));
        Assert.AreEqual(2, owner.QueryNpcAdvancement(Guard)!.Sheet.Colleges[4]);
    }
}
