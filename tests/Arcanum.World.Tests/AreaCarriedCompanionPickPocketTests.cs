using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Skills;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-WORLD-5730 (PP1, PP7): the armed pick pocket finds a companion standing on the shown map by its own key, listed there or carried from another map; the strict owner fixture, no original data.</summary>
[TestClass]
public sealed class AreaCarriedCompanionPickPocketTests
{
    private static AreaCompanionGroup Group(GameSessionOwner session, out AreaCompanion companion)
    {
        using var source = new AreaOwnerFixture(motionBodies: true);
        var area = source.Owner.LoadStrict();
        var steps = AreaOwnerFixture.Steps(area, source.Streams[new(AreaSourceRole.Module)].Bytes, 7);
        var group = AreaCompanionGroup.Create([AreaVisitorTalkTests.Template()], steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0));
        companion = group.Companions.Single();
        return group;
    }

    private static AreaInventoryMap Map(string npc, AreaObjectRecord row, SessionHolderKind kind = SessionHolderKind.Npc) =>
        new(1, new([new(npc, kind, false, false, [], [])], []), new Dictionary<string, AreaObjectRecord> { [npc] = row });

    private static readonly AreaInventoryMap Empty = new(1, new([], []), new Dictionary<string, AreaObjectRecord>());

    [TestMethod]
    public void The_press_and_the_run_find_a_companion_the_shown_map_does_not_list()
    {
        using var session = ConversationSessionFixture.Create();
        var group = Group(session, out var companion);
        var row = companion.Speaker.Row;
        Assert.AreEqual((companion.Entity, row), AreaPickPocket.Pressed(Empty, group, companion.Key)!.Value, "carried here: known by its own key");
        Assert.AreSame(row, AreaPickPocket.RowOf(Empty, group, companion.Entity));
        Assert.AreEqual(companion.Entity, AreaPickPocket.Pressed(Map(companion.Entity, row), group, companion.Key)!.Value.Entity, "at home: the map's own row");
        Assert.AreEqual(companion.Entity, AreaPickPocket.Pressed(Map(companion.Entity, row), null, companion.Key)!.Value.Entity, "an NPC of the map needs no group");

        Assert.IsNull(AreaPickPocket.Pressed(Empty, null, companion.Key), "no such object here");
        Assert.IsNull(AreaPickPocket.Pressed(Empty, group, companion.Key with { ObjectIdSha256 = new string('9', 64) }), "another object");
        Assert.IsNull(AreaPickPocket.Pressed(Map("box", row, SessionHolderKind.Container), null, companion.Key), "a container is no victim");
        Assert.IsNull(AreaPickPocket.RowOf(Empty, group, "nobody"));
        Assert.IsNull(AreaPickPocket.RowOf(Empty, null, companion.Entity));
    }

    [TestMethod]
    public void A_caught_theft_from_a_carried_companion_ends_at_its_leader()
    {
        using var session = ConversationSessionFixture.Create();
        var group = Group(session, out var companion);
        var row = AreaPickPocket.RowOf(Empty, group, companion.Entity)!;
        var attacked = new List<string>();
        Assert.IsTrue(AreaPickPocket.Caught(session, row, companion.Entity, null, attacked.Add).AttackEvent, "nobody leads it yet");
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, companion.Entity).Disposition);
        var caught = AreaPickPocket.Caught(session, row, companion.Entity, null, attacked.Add);
        Assert.IsFalse(caught.AttackEvent);
        Assert.AreNotEqual(PickPocketCaughtStop.None, caught.Stop);
        Assert.AreEqual(1, attacked.Count);
        Assert.IsTrue(session.QueryCompanion(companion.Entity).LedByPc, "it stays in the party");
    }
}
