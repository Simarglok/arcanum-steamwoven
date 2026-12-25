using System.Text;
using System.Text.Json.Nodes;
using Arcanum.Data.Characters;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Events;
using Arcanum.Simulation.Party;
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
        Attach(owner, map ?? Exterior, weight);
        var world = new GuardWorld();
        if (entries > 0) Assert.AreEqual(GameSessionDisposition.Changed, owner.AddNpcEffect(owner.Version, world.Target, Slow, EffectCause.Item, entries).Disposition);
        if (rule) owner.AttachEncumbranceEffect(Slow);
        return (owner, world);
    }

    private static void Attach(GameSessionOwner owner, SessionMapId map, int weight)
    {
        var load = new SessionSeedItem("load", InventoryStateTests.Facts(SessionItemType.Generic, 3800) with { Weight = weight }, null);
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(map, new SessionMapInventorySeed([new(Guard, SessionHolderKind.Npc, false, false, [], ["load"])], [load])).Failure);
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
        Join(owner);
        Assert.AreEqual(GameSessionFailure.None, Level(owner, world, 61).EncumbranceFailure);
        Assert.AreEqual(5, Entries(owner, world));
        Assert.AreEqual(Exterior.RuntimeMap, Timers(owner).Single().Payload.Entities[0].Map);
        owner.AdvanceGameTime(owner.QueryClockSnapshot().Token, 60_000, ClockAdvanceReason.OrdinaryAdvance);
        var pass = owner.ProcessEvents(new StatsWorld(world));
        Assert.AreEqual((GameSessionFailure.None, 0), (pass.Failure, pass.NpcEncumbranceEnds.Count));
        Assert.AreEqual(1, Timers(owner).Length, "level 5 of its home list schedules the next");
    }

    private static void Join(GameSessionOwner owner) =>
        Assert.AreEqual(GameSessionDisposition.Changed, owner.JoinParty(owner.Version, Guard, PartyStateTests.Facts(), false).Disposition);

    // The guard, listed on its home map, waits on the exterior map and the hero goes on to a third one.
    private static readonly SessionMapId Third = new(81);

    private static (GameSessionOwner Owner, GuardWorld World) WaitingAway(bool timer, bool home = false)
    {
        var (owner, world) = Loaded(3700, 8, home ? Exterior : Home);
        Join(owner);
        // Where the host records a companion that stands away from home: the map on the home map's record, the cell on the map it stands on.
        if (!home) Assert.AreEqual(GameSessionDisposition.Changed, owner.ApplyChanges(owner.Version, null,
            [new(Home, MapChangeKey.ForEntity(Guard, "npc.map"), Exterior.RuntimeMap), new(Exterior, MapChangeKey.ForEntity(Guard, "npc.cell"), 8)]).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.WaitParty(owner.Version, Guard, timer ? new(1, PersuasionTraining.None, 8, false) : null).Disposition);
        Go(owner, Third);
        return (owner, world);
    }

    private static void Go(GameSessionOwner owner, SessionMapId map) =>
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ApplyChanges(owner.Version, owner.QueryActor() with { Map = map }, []).Disposition);

    private static int[] TimerMaps(GameSessionOwner owner) => [.. Timers(owner).Select(e => e.Payload.Entities[0].Map)];

    [TestMethod]
    [DataRow(true, false, DisplayName = "away from home, with its wait timer")]
    [DataRow(false, false, DisplayName = "away from home, without a wait timer")]
    [DataRow(true, true, DisplayName = "on its home map, with its wait timer")]
    [DataRow(false, true, DisplayName = "on its home map, without a wait timer")]
    public void A_waiting_followers_fatigue_timer_lies_on_the_map_it_waits_on(bool timer, bool home)
    {
        var (owner, world) = WaitingAway(timer, home);
        using var _ = owner;
        Assert.AreEqual(timer ? 1 : 0, owner.QueryEvents().Count(e => e.Kind == SessionEventKinds.PartyWait));
        Assert.AreEqual(GameSessionFailure.None, Level(owner, world, 61).EncumbranceFailure);
        Assert.AreEqual(5, Entries(owner, world));
        var drain = Timers(owner).Single();
        Assert.AreEqual((Exterior.RuntimeMap, 60_000L), (drain.Payload.Entities[0].Map, drain.DeadlineMs - drain.Payload.Values[0]));

        // Parked while the hero is elsewhere; on the map it drains once and is set again there.
        owner.AdvanceGameTime(owner.QueryClockSnapshot().Token, 60_000, ClockAdvanceReason.OrdinaryAdvance);
        Assert.AreEqual(0, owner.ProcessEvents(new StatsWorld(world)).Life.Count);
        Go(owner, Exterior);
        Assert.AreEqual(1, owner.ProcessEvents(new StatsWorld(world)).Life.Count);
        CollectionAssert.AreEqual(new[] { Exterior.RuntimeMap }, TimerMaps(owner));
        using var restored = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())), RestoreOptions() with { AutoLevel = Rules(), Experience = ExperienceStateTests.Rules() });
        CollectionAssert.AreEqual(new[] { Exterior.RuntimeMap }, TimerMaps(restored));
    }

    // A save of an older build: the follower's drain timer lies on the map the hero was on when it levelled.
    private static GameSessionOwner OldSave(GameSessionOwner owner)
    {
        var root = JsonNode.Parse(GameSessionSnapshotCodec.Encode(owner.Capture()))!;
        foreach (var timer in root["events"]!["pending"]!.AsArray())
            if ((string)timer!["kind"]! is SessionEventKinds.NpcEncumbrance or SessionEventKinds.NpcFatigue) timer["entities"]![0]!["map"] = Third.RuntimeMap;
        return Restore(Decode(root.ToJsonString()), RestoreOptions() with { AutoLevel = Rules(), Experience = ExperienceStateTests.Rules() });
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void A_timer_an_older_save_left_on_the_heros_map_moves_to_the_follower(bool timer)
    {
        var (owner, world) = WaitingAway(timer);
        using var _ = owner;
        Level(owner, world, 61);
        using var restored = OldSave(owner);
        CollectionAssert.AreEqual(new[] { Exterior.RuntimeMap }, TimerMaps(restored));
        Attach(restored, Home, 3700);
        restored.AdvanceGameTime(restored.QueryClockSnapshot().Token, 60_000, ClockAdvanceReason.OrdinaryAdvance);
        Assert.AreEqual(0, restored.ProcessEvents(new StatsWorld(world)).Life.Count, "nothing drains on the hero's map");
        Go(restored, Exterior);
        Assert.AreEqual(1, restored.ProcessEvents(new StatsWorld(world)).Life.Count);
        Assert.AreEqual(1, Timers(restored).Length);
    }

    [TestMethod]
    public void The_recovery_timer_the_drain_left_beside_it_moves_too()
    {
        var (owner, world) = WaitingAway(false);
        using var _ = owner;
        Level(owner, world, 61);
        Go(owner, Exterior);
        owner.AdvanceGameTime(owner.QueryClockSnapshot().Token, 60_000, ClockAdvanceReason.OrdinaryAdvance);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ProcessEvents(new StatsWorld(world)).Life.Single().Life.Disposition);
        Go(owner, Third);
        using var restored = OldSave(owner);
        CollectionAssert.AreEqual(new[] { Exterior.RuntimeMap, Exterior.RuntimeMap },
            restored.QueryEvents().Where(e => e.Kind is SessionEventKinds.NpcEncumbrance or SessionEventKinds.NpcFatigue).Select(e => e.Payload.Entities[0].Map).ToArray());
    }

    [TestMethod]
    public void A_follower_that_walks_with_the_hero_again_has_its_old_timer_with_it()
    {
        var (owner, world) = WaitingAway(false);
        using var _ = owner;
        Level(owner, world, 61);
        Go(owner, Exterior);
        Join(owner);
        using var restored = OldSave(owner);
        CollectionAssert.AreEqual(new[] { Exterior.RuntimeMap }, TimerMaps(restored));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "with its recovery timer beside it")]
    public void An_old_timer_whose_follower_no_record_places_goes_to_the_map_that_lists_it(bool recovery)
    {
        // It waits on its home map on its data's cell: the save names no map for it, the attached list does, when the timer is due on the hero's map.
        var (owner, world) = WaitingAway(false, home: true);
        using var _ = owner;
        Level(owner, world, 61);
        if (recovery)
        {
            Go(owner, Exterior);
            owner.AdvanceGameTime(owner.QueryClockSnapshot().Token, 60_000, ClockAdvanceReason.OrdinaryAdvance);
            owner.ProcessEvents(new StatsWorld(world));
            Go(owner, Third);
        }
        using var restored = OldSave(owner);
        CollectionAssert.AreEqual(new[] { Third.RuntimeMap }, TimerMaps(restored));
        Attach(restored, Exterior, 3700);
        restored.AdvanceGameTime(restored.QueryClockSnapshot().Token, 60_000, ClockAdvanceReason.OrdinaryAdvance);
        Assert.AreEqual(0, restored.ProcessEvents(new StatsWorld(world)).Life.Count, "nothing drains on the hero's map");
        Assert.AreEqual(recovery ? 2 : 1, FollowerTimers(restored).Length);
        Assert.IsTrue(FollowerTimers(restored).All(e => e.Payload.Entities[0].Map == Exterior.RuntimeMap));
    }

    private static GameEvent[] FollowerTimers(GameSessionOwner owner) => [.. owner.QueryEvents().Where(e => SessionEventKinds.NamesNpc(e, Guard))];

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void A_load_moves_the_timers_a_life_change_took_to_the_heros_map_together(bool timer)
    {
        // An effect that changes the waiting follower's damage takes every timer of it to the hero's map, the wait timer too.
        var (owner, world) = WaitingAway(timer);
        using var _ = owner;
        var strong = new SessionEffectDefinition(31, [new(EffectAttributeKind.Stat, (int)CharacterStat.Constitution, EffectChangeOperator.Add, 4), new(EffectAttributeKind.Stat, (int)CharacterStat.Strength, EffectChangeOperator.Add, 4)]);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.AddNpcEffect(owner.Version, world.Target, strong, EffectCause.Item, 1).Disposition);
        var before = FollowerTimers(owner);
        Assert.IsTrue(before.Length > (timer ? 1 : 0) && before.All(e => e.Payload.Entities[0].Map == Third.RuntimeMap));
        using var restored = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())), RestoreOptions() with { AutoLevel = Rules(), Experience = ExperienceStateTests.Rules() });
        var after = FollowerTimers(restored);
        Assert.AreEqual(before.Length, after.Length);
        Assert.IsTrue(after.All(e => e.Payload.Entities[0].Map == Exterior.RuntimeMap));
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
