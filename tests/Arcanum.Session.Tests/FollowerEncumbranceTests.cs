using System.Text;
using Arcanum.Data.Characters;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Events;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using GuardWorld = Arcanum.Session.Tests.NpcWieldItemScriptTests.World;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

/// <summary>
/// ARC-COMBAT-5649 (0x4B0980 case 0, 0x45F790, 0x45F820; the scheme's stat purchase 0x4A75E0 writes one point at a time): a follower whose auto-level scheme buys strength has its encumbrance recalculated at each point that
/// changes the level, and at no other time. A level 1 human with every primary stat 8 (it carries 4000) and ten unspent points; schemes and weights are invented.
/// </summary>
[TestClass]
public sealed class FollowerEncumbranceTests
{
    private const string Guard = "oid:guard";
    private static readonly SessionMapId Home = new(80);
    private static readonly SessionEffectDefinition Slow = new(158, [new(EffectAttributeKind.Stat, (int)CharacterStat.Speed, EffectChangeOperator.Add, -2)]);

    private static AutoLevelScheme Scheme(string text) => AutoLevelRules.Parse(Encoding.ASCII.GetBytes(text)).Scheme!;

    private static SessionAutoLevelRules Rules() => SessionAutoLevelRules.Create(new Dictionary<int, AutoLevelScheme>
    {
        [61] = Scheme("st 9"), [62] = Scheme("st 17"), [63] = Scheme("dx 10"),
    }, AutoLevelRules.DefaultSpellWillpower)!;

    private static SessionNpcAdvancement Follower(int scheme, int strength = 8) => new(Guard, new(CharacterRace.Human, false,
        [strength, .. Enumerable.Repeat(8, 7)], 0, 0, 1, 10, [.. new int[12]], [.. new int[4]], [.. new int[16]], [.. new int[8]], 0, 0, 0, 0), scheme);

    // The guard holds one item of the weight on the map, with that many entries of effect 158.
    private static (GameSessionOwner Owner, GuardWorld World) Loaded(int weight, int entries, SessionMapId? map = null, bool rule = true)
    {
        var owner = GameSessionOwner.Create(Descriptor() with { Hero = HeroStateTests.HalfElf(), Experience = ExperienceStateTests.Rules(), AutoLevel = Rules() }).Owner!;
        var load = new SessionSeedItem("load", InventoryStateTests.Facts(SessionItemType.Generic, 3800) with { Weight = weight }, null);
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(map ?? Exterior, new SessionMapInventorySeed([new(Guard, SessionHolderKind.Npc, false, false, [], ["load"])], [load])).Failure);
        var world = new GuardWorld();
        if (entries > 0) Assert.AreEqual(GameSessionDisposition.Changed, owner.AddNpcEffect(owner.Version, world.Target, Slow, EffectCause.Item, entries).Disposition);
        if (rule) owner.AttachEncumbranceEffect(Slow);
        return (owner, world);
    }

    private static int Entries(GameSessionOwner owner, GuardWorld world) => owner.QueryNpcEffects(world.Target)!.Count(158);

    private static GameEvent[] Timers(GameSessionOwner owner) => owner.QueryEvents().Where(e => e.Kind == SessionEventKinds.NpcEncumbrance).ToArray();

    private static SessionFollowerLevelResult Level(GameSessionOwner owner, GuardWorld world, int scheme, int strength = 8)
    {
        var up = owner.LevelFollower(owner.Version, Follower(scheme, strength), AdvancementModifiers.None, new(1, 2), world.NpcWieldScripts(Exterior, Guard));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (up.Disposition, up.Failure));
        Assert.AreEqual(up.Version, owner.Version);
        return up;
    }

    [TestMethod]
    public void Bought_strength_takes_the_entries_of_the_old_level()
    {
        // 1250 of 4000 is 31 %, level 2; of the 4500 that strength 9 carries 27 %, level 1.
        var (owner, world) = Loaded(1250, 2);
        using var _ = owner;
        Assert.AreEqual(GameSessionFailure.None, Level(owner, world, 61).EncumbranceFailure);
        Assert.AreEqual(9, owner.QueryNpcAdvancement(Guard)!.Sheet.Stats[0]);
        Assert.AreEqual(1, Entries(owner, world));
        Assert.AreEqual(EffectCause.Item, owner.QueryNpcEffects(world.Target)!.Entries.Single().Cause);
        Assert.AreEqual(0, Timers(owner).Length);
    }

    [TestMethod]
    public void Each_point_recalculates_only_when_it_changes_the_level()
    {
        // Strength 9 gives level 1, 10 to 16 keep it, 17 (8500) gives level 0.
        var (owner, world) = Loaded(1250, 2);
        using var _ = owner;
        var before = owner.Version.Revision;
        Level(owner, world, 62);
        Assert.AreEqual(17, owner.QueryNpcAdvancement(Guard)!.Sheet.Stats[0]);
        Assert.AreEqual(0, Entries(owner, world));
        Assert.AreEqual(before + 4, owner.Version.Revision, "the removal and the add of the first change, the removal of the second, the level");
    }

    [TestMethod]
    [DataRow(61, 9, DisplayName = "strength that keeps the level")]
    [DataRow(63, 8, DisplayName = "no strength bought")]
    public void A_level_that_stays_changes_no_entry(int scheme, int strength)
    {
        // 1000 is level 1 of 4000 (25 %) and of 4500 (22 %). The three entries fit neither: only a change of the level may touch them (0x45F820 compares the levels, not the list).
        var (owner, world) = Loaded(1000, 3);
        using var _ = owner;
        var before = owner.Version.Revision;
        Assert.AreEqual(GameSessionFailure.None, Level(owner, world, scheme).EncumbranceFailure);
        Assert.AreEqual((strength, 3), (owner.QueryNpcAdvancement(Guard)!.Sheet.Stats[0], Entries(owner, world)));
        Assert.AreEqual(before + 1, owner.Version.Revision);
    }

    [TestMethod]
    public void A_fall_to_a_level_that_still_drains_sets_the_fatigue_timer()
    {
        // 3700 is 92 % of 4000, level 6 (eight entries), and 82 % of 4500, level 5: five entries and the 60 s timer.
        var (owner, world) = Loaded(3700, 8);
        using var _ = owner;
        Level(owner, world, 61);
        Assert.AreEqual(5, Entries(owner, world));
        var timer = Timers(owner).Single();
        Assert.AreEqual((Exterior.RuntimeMap, 60_000L), (timer.Payload.Entities[0].Map, timer.DeadlineMs - timer.Payload.Values[0]));
    }

    [TestMethod]
    public void A_fatigue_timer_that_cannot_be_set_is_reported_and_the_entries_follow_the_level()
    {
        // A timer of the follower on another map (the one-map rule of an NPC's timers).
        var (owner, world) = Loaded(3700, 8);
        using var _ = owner;
        Assert.IsTrue(owner.ScheduleFocusWipe(Guard, Home.RuntimeMap, owner.QueryClockSnapshot().GameTimestampMs));
        Assert.AreEqual(GameSessionFailure.EventConflict, Level(owner, world, 61).EncumbranceFailure);
        Assert.AreEqual((5, 0), (Entries(owner, world), Timers(owner).Length));
    }

    [TestMethod]
    public void The_strength_the_session_saved_is_the_old_level_not_the_recruits()
    {
        // The saved sheet has strength 16 (8000: 1250 is 15.6 %, level 1), one point more is level 0. The recruit's 8 would be level 2.
        var (owner, world) = Loaded(1250, 1);
        using var _ = owner;
        Assert.AreEqual(GameSessionDisposition.Changed, owner.SetAutoLevelScheme(owner.Version, SessionSchemeTarget.ForNpc(Follower(61, 16)), 62).Disposition);
        Level(owner, world, 62);
        Assert.AreEqual((17, 0), (owner.QueryNpcAdvancement(Guard)!.Sheet.Stats[0], Entries(owner, world)));
    }

    [TestMethod]
    public void A_follower_that_walked_to_another_map_carries_its_list_of_its_home_map()
    {
        // Its list stays on its home map's seed; its timer belongs to the map it walks on, and goes on there by the same list.
        var (owner, world) = Loaded(3700, 8, Home);
        using var _ = owner;
        Assert.AreEqual(GameSessionFailure.None, Level(owner, world, 61).EncumbranceFailure);
        Assert.AreEqual(5, Entries(owner, world));
        Assert.AreEqual(Exterior.RuntimeMap, Timers(owner).Single().Payload.Entities[0].Map);
        owner.AdvanceGameTime(owner.QueryClockSnapshot().Token, 60_000, ClockAdvanceReason.OrdinaryAdvance);
        var pass = owner.ProcessEvents(new StatsWorld(world));
        Assert.AreEqual((GameSessionFailure.None, 0), (pass.Failure, pass.NpcEncumbranceEnds.Count));
        Assert.AreEqual(1, Timers(owner).Length, "level 5 of its home list schedules the next");
    }

    private sealed class StatsWorld(GuardWorld world) : ISessionNpcStatsWorld
    {
        public Arcanum.Simulation.Combat.LifeFacts? CritterFacts(SessionMapId map, string entity) => entity == Guard ? world.Target.Facts : null;
        public IReadOnlyList<int>? StoredStats(SessionMapId map, string entity) => world.Stored;
    }

    [TestMethod]
    public void The_missed_steps_of_a_waiting_follower_recalculate_too()
    {
        var (owner, world) = Loaded(1250, 2);
        using var _ = owner;
        Assert.AreEqual(GameSessionDisposition.Changed, owner.JoinParty(owner.Version, Guard, PartyStateTests.Facts(), false).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.WaitParty(owner.Version, Guard).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.DeferFollowerLevel(owner.Version, Guard, new(1, 2)).Disposition);
        Assert.AreEqual(2, Entries(owner, world), "a kept step writes nothing");
        var applied = owner.ApplyMissedFollowerLevels(owner.Version, Follower(61), AdvancementModifiers.None, world.NpcWieldScripts(Exterior, Guard));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, 1), (applied.Disposition, applied.EncumbranceFailure, Entries(owner, world)));
    }

    [TestMethod]
    public void A_load_recalculates_nothing()
    {
        var (owner, world) = Loaded(1250, 2);
        using var _ = owner;
        Level(owner, world, 61);
        var text = GameSessionSnapshotCodec.Encode(owner.Capture());
        using var restored = Restore(Decode(text), RestoreOptions() with { AutoLevel = Rules(), Experience = ExperienceStateTests.Rules() });
        Assert.AreEqual((9, 1), (restored.QueryNpcAdvancement(Guard)!.Sheet.Stats[0], Entries(restored, world)));
        Assert.AreEqual(text, GameSessionSnapshotCodec.Encode(restored.Capture()));
    }

    [TestMethod]
    public void What_cannot_be_recalculated_is_reported_and_the_level_stands()
    {
        var (owner, world) = Loaded(1250, 2, rule: false);
        using var _ = owner;
        Assert.AreEqual(GameSessionFailure.EffectsUnavailable, Level(owner, world, 61).EncumbranceFailure);
        Assert.AreEqual((9, 2), (owner.QueryNpcAdvancement(Guard)!.Sheet.Stats[0], Entries(owner, world)));

        var (other, _) = Loaded(1250, 2);
        using var second = other;
        var up = other.LevelFollower(other.Version, Follower(61), AdvancementModifiers.None, new(1, 2));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.InventoryUnavailable), (up.Disposition, up.EncumbranceFailure));
    }
}
