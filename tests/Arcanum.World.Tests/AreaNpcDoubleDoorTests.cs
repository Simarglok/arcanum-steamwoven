using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Locks;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.World.Tests.AreaAiRouteTests;

namespace Arcanum.World.Tests;

/// <summary>An NPC's step through a double door (ledger R6808-1 to R6808-3): it uses and pays for the first shut leaf alone; the other one stays shut in Original and swings open in Steamwoven. Invented ground, portals and NPC.</summary>
[TestClass]
public sealed class AreaNpcDoubleDoorTests
{
    private const string First = "oid:first-leaf", Second = "oid:second-leaf";
    private static readonly CellCoord Diagonal = RoutePlanner.Neighbor(NpcCell, (NeighborDirection)4), Straight = RoutePlanner.Neighbor(NpcCell, (NeighborDirection)5);

    private sealed record Walk(int Pushes, string[] Used, int Points, bool FirstOpened, bool SecondOpened);

    private static AreaObjectKey LeafKey(int index) => new(new string('d', 64), Map, AreaSourceKind.Static, null, 0, 5000 + index, index.ToString("x64"), 1);

    // The NPC takes one step; both leaves stand on its own tile, on the edges the step crosses first and later.
    private static Walk Step(RuleMode rules, bool diagonal, bool round, bool doors = true, string? openedBefore = null)
    {
        var to = diagonal ? Diagonal : Straight;
        var at = new AreaStepCell(NpcCell.X, NpcCell.Y);
        AreaPortal Leaf(int index, string entity) => new(LeafKey(index), entity, at, new(OpenableKind.Portal, 0, 0, 0), new(true, 3, 7), 10, false, []);
        AreaStepWallEdge Edge(int index, int edge) => new(LeafKey(index), at, edge, false, AreaStepEdgeRule.Block, "TEST", RawRotation: edge);
        var portals = AreaPortals.Of(new(Map), doors ? [Leaf(0, First), Leaf(1, Second)] : []);
        AreaDoorHost? host = null;
        var used = new List<string>();
        var scene = Open(Npc(0, [], 0, (1, 1), (1, 1)), rules: rules, facts: _ => new SessionCombatantFacts { Speed = 10, Life = new LifeFacts() },
            walls: doors ? new() { [at] = [Edge(0, diagonal ? 3 : 5), Edge(1, 5)] } : null,
            adjust: (session, shown) =>
            {
                host = new AreaDoorHost(session, portals, () => [], (_, _) => { }) { OpenerScript = (_, portal) => { used.Add(portal.Entity); return false; } };
                return shown with
                {
                    Shared = shown.Shared with
                    {
                        DoorWorld = () => host, PassagesOf = walker => portals.Passages(session, walker), ShutDoorOf = (walker, step) => host.FirstShut(step, walker)?.Entity,
                        OpenRestOf = (walker, step) => AreaPortalSteps.OpenRest(portals, session, host, step, walker),
                    },
                };
            });
        using var owner = scene.Session;
        var frames = new FrameStep(owner, AreaAiTestSteps.NoAi) { GoalSteps = new AreaGoalStepRouter(() => host, new AreaAiGoalSteps(() => scene.Host)) };
        AreaPortal Of(string leaf) => portals.ByEntity(leaf)!;
        if (openedBefore is not null) Assert.IsTrue(host!.OpenNow(Of(openedBefore)));
        var npc = SessionCombatant.Critter(scene.Npc);
        if (round)
        {
            var world = new AreaCombatWorld(Map, () => [new(SessionCombatant.Hero, HeroCell, 0, null), new(npc, NpcCell, 0, null)], _ => new SessionCombatantFacts { Speed = 10, Life = new LifeFacts() });
            Assert.AreEqual(GameSessionFailure.None, owner.StartCombatRound(owner.Version, world).Failure);
            Assert.AreEqual(npc, owner.QueryCombatRound()!.Actor);
            scene.Host.ObserveRound();
        }
        var points = owner.QueryCombatRound()?.ActionPoints ?? 0;
        Assert.AreEqual("started", scene.Host.OrderWalk(scene.Npc, to));
        var pushes = 0;
        var pushed = false;
        var opened = new HashSet<string>();
        var left = points;
        for (var i = 0; i < 400; i++)
        {
            frames.AdvanceHost(5);
            var now = scene.Host.RunOf(scene.Npc)?.Frames.Any(f => f.Goal is GoalType.OpenDoor or GoalType.AttemptOpenDoor) == true;
            if (now && !pushed) pushes++;
            pushed = now;
            if (doors) foreach (var leaf in new[] { First, Second }) if (host!.DoorOpen(leaf) || host.DoorBusy(leaf)) opened.Add(leaf);
            if (owner.QueryCombatRound() is { } turn && turn.Actor == npc) left = turn.ActionPoints;
            if (scene.Host.Tile(scene.Npc) == to && scene.Host.RunOf(scene.Npc) is null) break;
        }
        Assert.AreEqual(to, scene.Host.Tile(scene.Npc), scene.Host.TraceOf(scene.Npc)?.Step);
        return new(pushes, [.. used], points - left, opened.Contains(First), opened.Contains(Second));
    }

    [TestMethod]
    [DataRow(RuleMode.Original, true, false)]
    [DataRow(RuleMode.Original, false, false)]
    [DataRow(RuleMode.Steamwoven, true, true)]
    [DataRow(RuleMode.Steamwoven, false, true)]
    public void A_step_across_two_shut_leaves_uses_and_pays_for_the_first_alone(RuleMode rules, bool diagonal, bool otherOpens)
    {
        var free = Step(rules, diagonal, round: true, doors: false);
        var walk = Step(rules, diagonal, round: true);
        Assert.AreEqual(1, walk.Pushes, "goal 11 once");
        CollectionAssert.AreEqual(new[] { First }, walk.Used, "one use, one trap meeting");
        Assert.IsTrue(free.Points > 0, "the step itself is paid");
        Assert.AreEqual(2, walk.Points - free.Points, "the points of one use");
        Assert.IsTrue(walk.FirstOpened);
        Assert.AreEqual(otherOpens, walk.SecondOpened);
        var calm = Step(rules, diagonal, round: false);
        Assert.AreEqual((1, 1, otherOpens), (calm.Pushes, calm.Used.Length, calm.SecondOpened), "outside a round");
    }

    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void A_leaf_that_stands_open_leaves_the_shut_one_to_be_used(RuleMode rules)
    {
        var walk = Step(rules, diagonal: true, round: true, openedBefore: First);
        Assert.AreEqual(1, walk.Pushes);
        CollectionAssert.AreEqual(new[] { Second }, walk.Used);
    }
}
