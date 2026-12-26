using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Locks;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-AI-4660: what the AI host asks at every step a route plan assesses (the portals' passages as the walker meets them, the companions'
/// cells for the overlay's stamp) answers from what the scene's providers built the step before while it still holds, so a failed plan
/// costs its step evidence and its search, not a view and a list per step. Invented rows: the winding corridor of
/// <see cref="AreaAiRouteOverlayTests"/> with a closed, unlocked door on every corridor cell; the companion of the strict owner fixture.
/// </summary>
[TestClass]
public sealed class AreaAiHostLookupTests
{
    private const int Doors = 4;

    private static AreaObjectKey DoorKey(int index) =>
        new(new string('d', 64), AreaAiRouteTests.Map, AreaSourceKind.Static, null, 0, 5000 + index, index.ToString("x64"), 1);

    // Every open corridor cell has a door on its four cardinal edges (one door per cell): a cardinal step crosses two of them, a diagonal
    // step's legs four. The doors are closed and unlocked and the walker may handle doors, so each passes (Open) and the search is the
    // corridor's own, which ends by its budget.
    private static (Dictionary<AreaStepCell, AreaStepWallEdge[]> Walls, AreaPortals Portals) DoorEverywhere()
    {
        var walls = new Dictionary<AreaStepCell, AreaStepWallEdge[]>();
        var portals = new List<AreaPortal>();
        for (var x = 0; x < 64; x++)
            for (var y = 0; y < 64; y++)
            {
                if (!AreaAiRouteOverlayTests.Winding(new(x, y))) continue;
                var key = DoorKey(portals.Count);
                var cell = new AreaStepCell(x, y);
                walls[cell] = [.. Enumerable.Range(0, Doors).Select(i => new AreaStepWallEdge(key, cell, 2 * i + 1, false, AreaStepEdgeRule.Block, "TEST", RawRotation: 0))];
                portals.Add(new(key, $"oid:door{portals.Count}", cell, new(OpenableKind.Portal, 0, 0, 0), new(true, 2, 7), 10, false, []));
            }
        return (walls, AreaPortals.Of(new(AreaAiRouteTests.Map), portals));
    }

    internal static (AreaCompanionGroup Group, GameSessionOwner Session) Group(AreaObjectKey? key = null, GameSessionOwner? owner = null)
    {
        using var source = new AreaOwnerFixture(motionBodies: true);
        var area = source.Owner.LoadStrict();
        var steps = AreaOwnerFixture.Steps(area, source.Streams[new(AreaSourceRole.Module)].Bytes, 7);
        var scenery = area.Objects.Single(o => o.WorldX == AreaGridSession.ChartOriginX + 5 && o.WorldY == AreaGridSession.ChartOriginY + 1);
        var speaker = new AreaSpeaker(0, scenery with { PrototypeNumber = AreaCompanionRoster.Virgil.Prototype }, AreaCompanionRoster.Virgil.ScriptId,
            scenery.WorldX!.Value, scenery.WorldY!.Value);
        var template = AreaCompanionTemplate.From([speaker], AreaScenePlan.Create(area), area.Visuals, AreaChart.Exterior, new(1)).Single();
        if (key is { } given) template = template with { Speaker = template.Speaker with { Row = template.Speaker.Row with { Key = given } } };
        var session = owner ?? ConversationSessionFixture.Create();
        return (AreaCompanionGroup.Create([template], steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0)), session);
    }

    // AC2: one budget-exhausted plan of the host over the corridor with a door on every cell, a companion and eight movers. The scene asks the
    // passages through AreaAiAssembly's passage views and the companions through its companion cells, as the viewer's and the headless kit's
    // scenes do. Measured 2026-12-16 (Debug, M4 Pro), over 1465 assessed steps: 643 KB for the plain corridor; 1542 KB with the doors' step
    // evidence over passages fixed in advance (the crossed doors' evidence, which this task does not change); 1743 KB with the live passages,
    // the companion and the movers (about 137 bytes a step over the evidence); 2476 KB when a new passage view and a new companion list are
    // made at every lookup, as the scene's providers did before ARC-AI-4660 (about 500 bytes a step more). In the player's scene the same
    // lookups cost the rabbit's failed wander plan about 9.7 MiB of its 23.7 MiB over 24 000 assessed steps.
    [TestMethod]
    public void A_budget_exhausted_plan_with_doors_companions_and_movers_allocates_little_more_than_its_step_evidence()
    {
        var (group, companionSession) = Group();
        using var companions = companionSession;
        var plain = Plan(reused: true, doors: false, group: null, movers: 0, out _);
        var evidence = Plan(reused: true, doors: true, group: null, movers: 0, out _, askPassages: false);
        var reused = Plan(reused: true, doors: true, group, movers: 8, out var assessed);
        var perLookup = Plan(reused: false, doors: true, group, movers: 8, out _);
        Console.WriteLine($"ARC-AI-4660 budget-exhausted host plan: {plain} bytes plain, {evidence} bytes with the doors' evidence over passages fixed in advance, " +
            $"{reused} bytes with live passages, a companion and movers ({assessed} assessed steps), {perLookup} bytes with a view and a list made at every lookup");
        Assert.IsTrue(assessed > 1000, $"assessed {assessed}");
        Assert.IsTrue(reused < 2L << 20, $"plan allocated {reused} bytes");
        Assert.IsTrue(reused - evidence < 256L * assessed, $"the host's lookups added {reused - evidence} bytes over {assessed} steps");
        Assert.IsTrue(perLookup - reused > 256L * assessed, $"the kept providers saved only {perLookup - reused} bytes over {assessed} steps");
    }

    private static long Plan(bool reused, bool doors, AreaCompanionGroup? group, int movers, out int assessed, bool askPassages = true)
    {
        var (walls, portals) = doors ? DoorEverywhere() : (null, null);
        var views = new AreaAiAssembly.PassageViews();
        var chart = new AreaChart(0, 0, new(0, 0), "TEST");
        var cells = new AreaAiAssembly.CompanionCells(chart);
        var asks = 0;
        // The passages every door has here, fixed in advance: the step evidence of the doors without a lookup in the session.
        IReadOnlyDictionary<AreaObjectKey, AreaPortalPassage> fixedOpen = portals?.All.ToDictionary(p => p.Key, _ => AreaPortalPassage.Open) ?? [];
        var scene = AreaAiRouteTests.Open(AreaAiRouteTests.Npc(0, [], 0, (10, 20), (10, 20)), rules: RuleMode.Original, size: 64,
            wall: cell => !AreaAiRouteOverlayTests.Winding(cell), walls: walls, adjust: (session, s) => s with
            {
                Shared = s.Shared with
                {
                    PassagesOf = portals is null ? _ => null : walker =>
                    {
                        asks++;
                        return !askPassages ? fixedOpen : reused ? views.Of(portals, session, walker) : portals.Passages(session, walker);
                    },
                    Companions = group is null ? () => [] : () => reused ? cells.Of(group)
                        : group.Companions.Select(c => (c.Entity, c.Key, World(chart.ToWorld(c.Grid.State.CommittedCell)))).ToArray(),
                },
            });
        using var session = scene.Session;
        // The movers stand on the walls below the rows, each a step from where the map data has it.
        for (var i = 0; i < movers; i++)
            scene.Host.Movers.Restore($"oid:mover{i}", AreaAiRouteOverlayTests.Invented(100 + i), new(2 + i, 52), new(2 + i, 53), NeighborDirection.XPlus);
        Assert.IsNull(scene.Host.PlanPath(scene.Npc, AreaAiRouteOverlayTests.To(AreaAiRouteOverlayTests.Unreachable)));
        asks = 0;
        var builds = scene.Host.OverlayBuilds;
        var bytes = AllocationProbe.BytesAllocatedBy(() => Assert.IsNull(scene.Host.PlanPath(scene.Npc, AreaAiRouteOverlayTests.To(AreaAiRouteOverlayTests.Unreachable))));
        // The probe runs the plan twice: two overlays, one per plan.
        Assert.AreEqual(2, scene.Host.OverlayBuilds - builds);
        assessed = asks / 2;
        if (doors) Assert.IsTrue(asks > 2000, $"passage lookups {asks}");
        return bytes;
    }

    private static CellCoord World(AreaStepCell cell) => new(checked((int)cell.X), checked((int)cell.Y));

    [TestMethod]
    public void The_passage_view_of_the_same_walker_is_kept_and_still_reads_the_session_at_each_lookup()
    {
        using var session = ConversationSessionFixture.Create();
        var (_, portals) = DoorEverywhere();
        var door = portals.All.First();
        var views = new AreaAiAssembly.PassageViews();
        // The hero's view: a locked door stops the hero and the critters it leads, where a free NPC opens it (ledger DN2).
        var hero = AreaHeroRunsHost.Hero;
        var view = views.Of(portals, session, hero);
        Assert.AreSame(view, views.Of(portals, session, hero));
        Assert.AreEqual(0, AllocationProbe.BytesAllocatedBy(() => views.Of(portals, session, hero)));
        Assert.AreEqual(AreaPortalPassage.Open, view[door.Key]);
        // A lock written after the view was made: the same view answers it (a locked door passes only a step leaving a building).
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetOpenableLocked(session.Version, portals.Openable(door), door.Baseline, locked: true).Disposition);
        Assert.AreSame(view, views.Of(portals, session, hero));
        Assert.AreEqual(AreaPortalPassage.LeavingOnly, view[door.Key]);
        Assert.AreEqual(AreaPortalPassage.LeavingOnly, portals.Passages(session, hero)[door.Key]);
        // Another walker, session or map's portals takes its own view.
        Assert.AreNotSame(view, views.Of(portals, session, "oid:other"));
        Assert.AreEqual(AreaPortalPassage.Open, views.Of(portals, session, "oid:other")[door.Key], "a free NPC opens the locked door");
        using var other = ConversationSessionFixture.Create();
        Assert.AreEqual(AreaPortalPassage.Open, views.Of(portals, other, "oid:other")[door.Key]);
        var (_, otherPortals) = DoorEverywhere();
        Assert.AreNotSame(views.Of(portals, other, "oid:other"), views.Of(otherPortals, other, "oid:other"));
    }

    [TestMethod]
    public void The_companion_cells_are_kept_while_no_companion_moves_and_a_move_makes_a_new_list()
    {
        var (group, companionSession) = Group();
        using var session = companionSession;
        var cells = new AreaAiAssembly.CompanionCells(AreaChart.Exterior);
        var first = cells.Of(group);
        var companion = group.Companions.Single();
        Assert.AreEqual((companion.Entity, companion.Key), (first.Single().Entity, first.Single().Key));
        Assert.AreSame(first, cells.Of(group));
        Assert.AreEqual(0, AllocationProbe.BytesAllocatedBy(() => cells.Of(group)));
        var before = first.Single().Cell;
        var to = companion.Grid.State.CommittedCell with { X = companion.Grid.State.CommittedCell.X + 1 };
        Assert.IsTrue(companion.Grid.Relocate(to), "the fixture admits the cell east of the companion");
        var moved = cells.Of(group);
        Assert.AreNotSame(first, moved);
        Assert.AreEqual(new CellCoord(before.X + 1, before.Y), moved.Single().Cell);
        Assert.AreEqual(before, first.Single().Cell, "the list answered before keeps what it said");
        Assert.AreSame(moved, cells.Of(group));
    }

    // The overlay's stamp still sees a companion that moves during a plan when the provider answers a new list (the host compares a new list
    // by its entries): the companion steps into the way at the second passage lookup and the plan goes around it.
    [TestMethod]
    public void A_companion_that_steps_into_the_way_during_a_plan_is_gone_around()
    {
        var aside = new[] { ("oid:companion", AreaAiRouteOverlayTests.Invented(900), new CellCoord(3, 3)) };
        IReadOnlyList<(string, AreaObjectKey, CellCoord)> companions = aside;
        var lookups = 0;
        IReadOnlyDictionary<AreaObjectKey, AreaPortalPassage>? Passages()
        {
            if (++lookups == 2) companions = [("oid:companion", AreaAiRouteOverlayTests.Invented(900), new CellCoord(20, 20))];
            return null;
        }
        var scene = AreaAiRouteTests.Open(AreaAiRouteTests.Npc(0, [], 0, (10, 20), (10, 20)), size: 64, passages: Passages, others: () => companions);
        using var session = scene.Session;
        var before = scene.Host.OverlayBuilds;
        var path = scene.Host.PlanPath(scene.Npc, AreaAiRouteOverlayTests.To(new(30, 20)));
        Assert.IsNotNull(path);
        CollectionAssert.DoesNotContain(path.Steps.ToArray(), new CellCoord(20, 20));
        Assert.AreEqual(2, scene.Host.OverlayBuilds - before);
    }
}
