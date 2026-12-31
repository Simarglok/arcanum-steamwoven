using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Locks;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-AI-4169 (ledger DN1-DN3): who handles a door and what a lock is to it: the hero and its followers, a free NPC and an NPC that cannot handle portals, in both rule modes.
/// Invented portals; no original data.</summary>
[TestClass]
public sealed class AreaNpcDoorPassageTests
{
    private const string Follower = "oid:follower", Free = "oid:townsman";

    private static AreaPortal Portal(string entity, long x, int flags)
    {
        var key = new AreaObjectKey(new string('a', 64), 1, AreaSourceKind.Static, null, 0, x, new string('b', 64), 1);
        return new(key, entity, new(x, 5), new(OpenableKind.Portal, flags, 7, 0), new(true, 2, 7), 10, false, []);
    }

    private static GameSessionOwner Session(RuleMode mode)
    {
        var session = ConversationSessionFixture.Create();
        session.SelectRules(mode);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, Follower).Disposition);
        return session;
    }

    [TestMethod]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void AFreeNpcPassesEveryLockButAnAlwaysLockedOneAndAFollowerAsksTheLockAsTheHeroDoes(RuleMode mode)
    {
        using var session = Session(mode);
        Assert.AreEqual(15, session.QueryClockSnapshot().Hour, "the fixture's hour: a door locked by night is unlocked");
        // flags: unlocked, locked, locked by night, locked by day, always locked, jammed, magically held
        int[] flags = [0x0, 0x1, 0x41, 0x21, 0x11, 0x2, 0x4];
        var doors = flags.Select((f, i) => Portal("oid:door" + i, 10 + i, f)).ToArray();
        var portals = AreaPortals.Of(new(1), doors);
        AreaPortalPassage[] Of(string walker) => [.. doors.Select(d => portals.Passages(session, walker)[d.Key])];
        const AreaPortalPassage open = AreaPortalPassage.Open, leaving = AreaPortalPassage.LeavingOnly, wall = AreaPortalPassage.Blocked;
        CollectionAssert.AreEqual(new[] { open, open, open, open, wall, wall, wall }, Of(Free));
        CollectionAssert.AreEqual(new[] { open, leaving, open, leaving, wall, wall, wall }, Of(Follower));
        CollectionAssert.AreEqual(Of(Follower), Of(AreaHeroRunsHost.Hero), "a follower asks the lock as the hero does");
        // DN1: a walker that cannot handle portals meets every closed one as a wall; the hero is not asked.
        portals.WalkerHandlesPortals = _ => false;
        CollectionAssert.AreEqual(Enumerable.Repeat(wall, flags.Length).ToArray(), Of(Free));
        CollectionAssert.AreEqual(Enumerable.Repeat(wall, flags.Length).ToArray(), Of(Follower));
        CollectionAssert.AreEqual(new[] { open, leaving, open, leaving, wall, wall, wall }, Of(AreaHeroRunsHost.Hero));
    }

    private static SessionMapInventorySeed KeySeed(string holder, int keyId) => new(
        [new SessionSeedHolder(holder, SessionHolderKind.Npc, false, false, [], ["oid:key"])],
        [new SessionSeedItem("oid:key", new SessionItemFacts(new(SessionItemType.Key, 12000, 1, 30000), 0, 0, 0, null, []) { KeyId = keyId }, null)]);

    [TestMethod]
    [DataRow(RuleMode.Steamwoven, 7, true)]
    [DataRow(RuleMode.Original, 7, true)]
    [DataRow(RuleMode.Steamwoven, 8, false)]
    [DataRow(RuleMode.Original, 8, false)]
    public void AFreeNpcOpensAnAlwaysLockedDoorWithAKeyItOwnsAndNotWithAnother(RuleMode mode, int keyId, bool opens)
    {
        // ARC-AI-4171 (ledger LK7, LK9): the lock's key is 7; the free NPC's own list holds a key item.
        using var session = Session(mode);
        Assert.AreEqual(GameSessionDisposition.Changed, session.AttachMapInventory(new(1), KeySeed(Free, keyId)).Disposition);
        var always = Portal("oid:always", 11, 0x11);
        var portals = AreaPortals.Of(new(1), [always, Portal("oid:other", 12, 0x1)]);
        Assert.AreEqual(opens ? AreaPortalPassage.Open : AreaPortalPassage.Blocked, portals.Passages(session, Free)[always.Key]);
        var host = new AreaDoorHost(session, portals, () => [], (_, _) => { });
        Assert.AreEqual(!opens, host.DoorRefusesOpen(Free, "oid:always"));
        // The hero's party does not use the free NPC's key.
        Assert.AreEqual(AreaPortalPassage.Blocked, portals.Passages(session, Follower)[always.Key]);
        Assert.IsTrue(host.DoorRefusesOpen(Follower, "oid:always"));
    }

    private static SessionMapInventorySeed KeysSeed(params (string Holder, int KeyId)[] keys) => new(
        [.. keys.Select(k => new SessionSeedHolder(k.Holder, SessionHolderKind.Npc, false, false, [], ["oid:key-" + k.Holder]))],
        [.. keys.Select(k => new SessionSeedItem("oid:key-" + k.Holder, new SessionItemFacts(new(SessionItemType.Key, 12000, 1, 30000), 0, 0, 0, null, []) { KeyId = k.KeyId }, null))]);

    [TestMethod]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void TheKeyHolderIsTheNpcLeaderAndItsFollowerTreeAndAHeroFollowerSharesThePartysKeys(RuleMode mode)
    {
        // ARC-AI-4171 (LK9): holder = the walker's direct leader, else itself; then its follower tree (a sibling, a follower of a follower).
        using var session = Session(mode);
        void Join(string who, string leader) => Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinLeader(session.Version, who, leader).Disposition);
        const string Boss = "oid:boss", Sibling = "oid:sibling", Deep = "oid:deep", Other = "oid:other-free";
        Join(Free, Boss); Join(Sibling, Boss); Join(Deep, Sibling);
        var always = Portal("oid:always", 11, 0x11);
        var portals = AreaPortals.Of(new(1), [always]);
        AreaPortalPassage Free_() => portals.Passages(session, Free)[always.Key];
        void Keys(params (string, int)[] keys) { Assert.AreEqual(GameSessionDisposition.Changed, session.AttachMapInventory(new(1), KeysSeed(keys)).Disposition); }
        Keys((Boss, 7));
        Assert.AreEqual(AreaPortalPassage.Open, Free_(), "the NPC leader's key");
        Keys((Sibling, 7));
        Assert.AreEqual(AreaPortalPassage.Open, Free_(), "a sibling in the leader's tree");
        Keys((Deep, 7));
        Assert.AreEqual(AreaPortalPassage.Open, Free_(), "a follower of a follower");
        Keys((Deep, 8), (Boss, 9));
        Assert.AreEqual(AreaPortalPassage.Blocked, Free_(), "no key of the tree fits");
        Keys((Other, 7));
        Assert.AreEqual(AreaPortalPassage.Blocked, Free_(), "an NPC outside the tree");
        // The hero's follower and the hero search one set of keys (ARC-WORLD-5755): the follower's own list opens the door for both, and not for a free NPC.
        Keys((Follower, 7));
        Assert.AreEqual(AreaPortalPassage.Open, portals.Passages(session, Follower)[always.Key]);
        Assert.AreEqual(AreaPortalPassage.Open, portals.Passages(session, AreaHeroRunsHost.Hero)[always.Key]);
        Assert.AreEqual(AreaPortalPassage.Blocked, Free_());
        var doors = new AreaDoorHost(session, portals, () => [], (_, _) => { });
        Assert.IsFalse(doors.DoorRefusesOpen(Follower, "oid:always"));
        Assert.IsFalse(doors.DoorRefusesOpen(AreaHeroRunsHost.Hero, "oid:always"));
    }

    [TestMethod]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void AKeyOfAnotherNpcDoesNotOpenAFreeNpcsAlwaysLockedDoor(RuleMode mode)
    {
        using var session = Session(mode);
        Assert.AreEqual(GameSessionDisposition.Changed, session.AttachMapInventory(new(1), KeySeed("oid:other-npc", 7)).Disposition);
        var always = Portal("oid:always", 11, 0x11);
        Assert.AreEqual(AreaPortalPassage.Blocked, AreaPortals.Of(new(1), [always]).Passages(session, Free)[always.Key]);
    }

    [TestMethod]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void TheDoorGoalsAttemptIsTheOpenersAndAFollowerLeavingABuildingPasses(RuleMode mode)
    {
        using var session = Session(mode);
        var portals = AreaPortals.Of(new(1), [Portal("oid:locked", 10, 0x1), Portal("oid:always", 11, 0x11)]);
        var host = new AreaDoorHost(session, portals, () => [], (_, _) => { });
        Assert.IsFalse(host.DoorRefusesOpen(Free, "oid:locked"));
        Assert.IsTrue(host.DoorRefusesOpen(Follower, "oid:locked"));
        Assert.IsTrue(host.DoorRefusesOpen(Free, "oid:always"));
        host.Leaving = (opener, _) => opener == Follower;
        Assert.IsFalse(host.DoorRefusesOpen(Follower, "oid:locked"), "LV4: from inside the building the lock does not hold it");
        Assert.IsTrue(host.DoorRefusesOpen(Follower, "oid:always"), "an always locked door has no leaving pass");
        Assert.IsTrue(host.DoorRefusesOpen(AreaHeroRunsHost.Hero, "oid:locked"), "the hero is not leaving where only the follower is");
        host.Leaving = (opener, _) => opener == AreaHeroRunsHost.Hero;
        Assert.IsFalse(host.DoorRefusesOpen(AreaHeroRunsHost.Hero, "oid:locked"), "ARC-AI-4170, LV2: the hero inside the building passes a locked door");
        Assert.IsTrue(host.DoorRefusesOpen(AreaHeroRunsHost.Hero, "oid:always"), "an always locked door has no leaving pass for the hero either");
        Assert.IsTrue(host.DoorRefusesOpen(Follower, "oid:locked"));
        Assert.IsTrue(host.DoorOpenerCapable(Free));
        portals.WalkerHandlesPortals = walker => walker != Free;
        Assert.IsFalse(host.DoorOpenerCapable(Free));
        Assert.IsTrue(host.DoorOpenerCapable(Follower));
        Assert.IsTrue(host.DoorOpenerCapable(AreaHeroRunsHost.Hero));
    }

    // The portal's tile (10,10) is indoor, the tile across its raw rotation 5 (11,10) is outdoor.
    private static AreaStepSnapshot LeavingSteps(AreaObjectKey key)
    {
        var terrain = new Dictionary<AreaStepCell, AreaStepTerrainEvidence>();
        for (var x = 0; x < 24; x++) for (var y = 0; y < 24; y++)
            terrain[new(x, y)] = new(new(x, y), x > 10 ? 0x100u : 0u, CardinalTraversalCoverage.Supported, CardinalTraversalDisposition.Open, AreaStepTerrainSource.TileName, "TEST");
        return new AreaStepSnapshot(new(AreaStepInputKind.Structural, "arc-data-019-whole-map-original-rules-v1", [], "d"), 1, [(0, 0)], terrain,
            new Dictionary<AreaStepCell, AreaStepObjectEvaluation[]>(),
            new Dictionary<AreaStepCell, AreaStepWallEdge[]> { [new(10, 10)] = [new(key, new(10, 10), 5, false, AreaStepEdgeRule.Leaving, "PORTAL_LOCKED_LEAVING_ONLY", 5)] });
    }

    [TestMethod]
    public void LeavingABuildingIsAskedFromTheWalkersTileToThePortal()
    {
        var key = Portal("oid:door", 10, 0x1).Key;
        var steps = LeavingSteps(key);
        Assert.IsTrue(steps.LeavesThroughPortal(key, new(10, 10)), "on the portal's tile, inside");
        Assert.IsFalse(steps.LeavesThroughPortal(key, new(11, 10)), "across it, outside");
        Assert.IsFalse(steps.LeavesThroughPortal(key, new(13, 10)), "not beside it");
        Assert.IsFalse(steps.LeavesThroughPortal(Portal("oid:other", 3, 0).Key with { SourceIndex = 5 }, new(10, 10)), "no edge of that portal here");
    }

    [TestMethod]
    [DataRow(10, false)] // inside, on the portal's tile
    [DataRow(11, true)] // across it, outside
    public void TheHerosAttemptAtALockedPortalAnswersAsHisWayWithoutAnAiHost(int x, bool refuses)
    {
        var locked = Portal("oid:door", 10, LockRules.LockedBit);
        using var session = Session(RuleMode.Original);
        var (portals, doors) = WorldAssembly.Doors(session, null!, null!, () => null, () => [], (_, _) => { }, prepared: AreaPortals.Of(new(1), [locked]));
        Assert.IsTrue(doors.DoorRefusesOpen(AreaHeroRunsHost.Hero, "oid:door"), "no grid of the hero is bound");
        var grid = new AreaGridSession(LeavingSteps(locked.Key), SimulationTime.At(0), StepDuration.Of(1), chart: new AreaChart(0, 0, new(0, 0), "TEST"), start: new CellCoord(x, 10));
        WorldAssembly.BindHeroPassages(grid, portals, session);
        Assert.AreEqual(refuses, doors.DoorRefusesOpen(AreaHeroRunsHost.Hero, "oid:door"));
        Assert.IsTrue(doors.DoorRefusesOpen(Follower, "oid:door"), "another walker is asked of the AI host");
    }
}
