using Arcanum.Data.Area;
using Arcanum.Data.Lighting;
using Arcanum.Session;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Locks;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>Night scenery (ledger R5759-1, ARC-RENDER-5759) stands by the hour and the tile, whatever the map data or a script say. Invented rows, no original data; the session's clock starts at 15:00.</summary>
[TestClass]
public sealed class NightSceneryTests
{
    private const long Minute = 60_000, Hour = 60 * Minute;
    private static readonly string Digest = new('a', 64);

    private static AreaFieldValue Field(int slot, long value) => new(slot, AreaPresence.Value, AreaValueOrigin.Instance, value, [], null);

    private static AreaObjectRecord Row(int index, long objectFlags, long sceneryFlags, long x = 92928) =>
        new(new(Digest, 1, AreaSourceKind.Static, 86570436012, index, index * 100L, Digest, 100), 119, 3, 4056, Digest, Digest, Digest, Digest, AreaScope.Core, null, x + index, 82560,
            Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [],
            [Field(0, 0x40200540), Field(8, 0), Field(9, 0xFFFFFF), Field(10, 255), Field(11, 100), Field(18, objectFlags), Field(19, 0), Field(21, 1600), Field(22, 1600), Field(25, 0), Field(26, 12), Field(27, 0),
                Field(28, 0), Field(29, 2), new AreaFieldValue(30, AreaPresence.Array, AreaValueOrigin.Instance, null, [new(0, [0])], null),
                new AreaFieldValue(31, AreaPresence.Empty, AreaValueOrigin.Instance, null, [], null), Field(36, sceneryFlags), Field(38, 10), Field(24, -1)], true, true, true);

    private static readonly AreaObjectRecord Lamp = Row(0, 0x30, 0x24), StoredOff = Row(1, 0x32, 0x24), Indoor = Row(2, 0x32, 0x24), Statue = Row(3, 0, 0x20), HiddenStatue = Row(4, 0x2, 0x20);

    private static AreaObjectTargets Targets() => new(1, [Lamp, StoredOff, Indoor, Statue, HiddenStatue], new Dictionary<AreaObjectKey, (string, SessionOpenableBaseline)>(), null,
        new HashSet<AreaObjectKey> { Lamp.Key, StoredOff.Key });

    private static void Advance(GameSessionOwner session, long ms) =>
        Assert.AreEqual(ClockMutationDisposition.Changed, session.AdvanceGameTime(session.QueryClockSnapshot().Token, ms, ClockAdvanceReason.ExplicitWait).Disposition);

    private static void Write(GameSessionOwner session, AreaObjectRecord row, string property, long value) =>
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyChanges(session.Version, null, [new(new(1), MapChangeKey.ForEntity(AreaUseScriptHost.EntityId(row), property), value)]).Disposition);

    private static void Same(IEnumerable<AreaObjectRecord> expected, IReadOnlySet<AreaObjectKey> gone, string why) =>
        CollectionAssert.AreEquivalent(expected.Select(r => r.Key).ToArray(), gone.ToArray(), why);

    [TestMethod]
    public void Night_scenery_goes_and_comes_at_both_ends_of_the_night_on_the_shown_map()
    {
        using var session = ConversationSessionFixture.Create();
        var targets = Targets();
        void Day(string why)
        {
            var gone = targets.Gone(session);
            Same([Lamp, StoredOff, HiddenStatue], gone, why);
            Assert.AreSame(gone, targets.Gone(session), "kept while nothing changed");
            Assert.IsTrue(targets.IsGone(session, Lamp.Key) && targets.IsGone(session, StoredOff.Key) && !targets.IsGone(session, Indoor.Key), why);
            Assert.IsNull(targets.Target(session, Lamp.Key), $"{why}: neither hovered nor clicked");
            Assert.IsNotNull(targets.Target(session, Indoor.Key), why);
        }
        void Night(string why)
        {
            Same([HiddenStatue], targets.Gone(session), why);
            Same([HiddenStatue], targets.Undrawn(session), why);
            Assert.IsNotNull(targets.Target(session, Lamp.Key), why);
            Assert.IsNotNull(targets.Target(session, StoredOff.Key), $"{why}: what the map data store in the off flag does not count");
        }
        Day("15:00");
        var revision = session.Version;
        Advance(session, 2 * Hour + 59 * Minute);
        Day("17:59");
        Advance(session, Minute);
        Night("18:00");
        Assert.AreEqual(revision, session.Version, "the clock alone moves no revision, so a reader that keeps the set under it needs the standing stamp");
        Advance(session, 11 * Hour + 59 * Minute);
        Night("05:59");
        Advance(session, Minute);
        Day("06:00");
        // A rest or a journey jumps over the whole day.
        Advance(session, 16 * Hour);
        Night("22:00 after a jump");
        Advance(session, 24 * Hour);
        Night("22:00 the next night");
    }

    [TestMethod]
    public void A_script_does_not_hold_night_scenery_and_a_broken_one_stays_away_until_its_respawn()
    {
        using var session = ConversationSessionFixture.Create();
        var targets = Targets();
        Write(session, Lamp, ObjectStateVocabulary.OffProperty, 0);
        Assert.IsTrue(targets.IsGone(session, Lamp.Key), "switched on by a script by day: the hour writes the flag again");
        Advance(session, 5 * Hour);
        Write(session, Lamp, ObjectStateVocabulary.OffProperty, 1);
        Assert.IsFalse(targets.IsGone(session, Lamp.Key), "switched off by a script at night");
        Assert.AreEqual(0, targets.SceneryOffStates(session).Count, "its light follows the hour too");
        Write(session, Lamp, GameSessionOwner.ObjectConditionProperty, (long)SessionObjectCondition.Off);
        Assert.IsTrue(targets.IsGone(session, Lamp.Key), "broken, waiting for its respawn (scenery flag 0x400)");
        Advance(session, 24 * Hour);
        Assert.IsTrue(targets.IsGone(session, Lamp.Key), "the evening does not bring it back");
    }

    private sealed class Live(GameSessionOwner session, AreaObjectTargets targets) : IPcOccupancyLive
    {
        public GameSessionOwner? Session => session;
        public AreaGridSession? Grid => null;
        public int Map => 1;
        public AreaObjectTargets? ObjectTargets() => targets;
        public AreaAiHost? Ai => null;
        public AreaCompanionGroup? Companions => null;
        public AreaCombatHost? Combat => null;
    }

    [TestMethod]
    public void The_walkers_overlay_frees_the_cell_by_day_and_gives_it_back_at_night()
    {
        using var session = ConversationSessionFixture.Create();
        var overlay = new AreaPcOverlay(new Live(session, Targets()));
        Assert.IsTrue(overlay.Pc()!.Moved.Contains(Lamp.Key) && overlay.Pc()!.Moved.Contains(StoredOff.Key));
        Advance(session, 5 * Hour);
        Assert.IsFalse(overlay.Pc()!.Moved.Contains(Lamp.Key) || overlay.Pc()!.Moved.Contains(StoredOff.Key));
    }

    [TestMethod]
    public void The_scene_plan_and_the_loop_keep_night_scenery_stored_off_and_the_line_of_fire_meets_it()
    {
        var visual = new AreaVisualRecord(new(AreaSourceKind.Static, new(Digest, 5051, StoredOff.Key.Sector!.Value), StoredOff.Key.SourceIndex, Digest, Object: StoredOff.Key), 0x40000000u, 0,
            new(new(AreaSourceRole.Resource2), 1, 0, 100, 100, 0, Digest), Digest, 100, 0, 0, 0, 0, 0, 0, false, 120, 240, 60, 220, 0, 0, 0, 0, 100, 1, 120 * 240 * 4, Digest, "synthetic");
        var plan = AreaScenePlan.Create([], [StoredOff, HiddenStatue], [visual]);
        Assert.AreEqual(StoredOff.Key, plan.Commands.Single().Identity, "the hour hides it, not the plan");
        Assert.AreEqual(0u, AreaSceneryAnimation.ObjectFlags(StoredOff) & 0x3, "its loop starts though it is stored off");
        Assert.AreEqual(0x2u, AreaSceneryAnimation.ObjectFlags(HiddenStatue) & 0x3);

        var steps = new Arcanum.Data.Traversal.AreaStepSnapshot(new(Arcanum.Data.Traversal.AreaStepInputKind.Structural, "arc-data-019-whole-map-original-rules-v1", [], "d"), 1, [(0, 0)],
            new Dictionary<Arcanum.Data.Traversal.AreaStepCell, Arcanum.Data.Traversal.AreaStepTerrainEvidence>(), new Dictionary<Arcanum.Data.Traversal.AreaStepCell, Arcanum.Data.Traversal.AreaStepObjectEvaluation[]>(), null);
        AreaLineOfFire Fire(bool gone) => new(steps, [StoredOff, HiddenStatue], new HashSet<AreaObjectKey>(), [], _ => gone, _ => false, _ => null);
        CellCoord At(AreaObjectRecord row) => new((int)row.WorldX!.Value, (int)row.WorldY!.Value);
        Assert.AreEqual(StoredOff.Key, Fire(gone: false).Objects(At(StoredOff)).Single().Object.Key);
        Assert.AreEqual(0, Fire(gone: true).Objects(At(StoredOff)).Count());
        Assert.AreEqual(0, Fire(gone: false).Objects(At(HiddenStatue)).Count());
    }

    /// <summary>Opt-in (<c>DAT_ROOT</c>): the night scenery of an installed map stored off (flags 0x500C36, outdoor tiles) has its picture, so it is there at night.</summary>
    [TestMethod, TestCategory("RealData")]
    public void Installed_night_scenery_stored_off_has_a_body()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in check; this is not a synthetic pass."); return; }
        var snapshot = InteriorLoads.Load(root, "tulla interior - battle - conveyance")!.Snapshot;
        var night = snapshot.Objects.Where(NightScenery.Is).ToArray();
        Assert.AreEqual(4, night.Length);
        Assert.IsTrue(night.All(AreaObjectTargets.DataOff));
        Assert.AreEqual(4, NightScenery.OutdoorOf(snapshot).Count);
        var drawn = snapshot.Visuals.Where(v => v.Key.Layer == AreaLayerKind.Body).Select(v => v.Key.Object).ToHashSet();
        Assert.IsTrue(night.All(row => row.Disposition == Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally && drawn.Contains(row.Key)));
    }
}
