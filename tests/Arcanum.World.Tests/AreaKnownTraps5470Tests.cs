using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Locks;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.Simulation.Traps;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-WORLD-5470 (ledger DC8, 0x4BBFE0): which traps the plans of the AI host and the drop map go round, by who plans.</summary>
[TestClass]
public sealed class AreaKnownTraps5470Tests
{
    private static readonly CellCoord Start = AreaAiRouteTests.NpcCell;
    private static CellCoord East(int steps) => new(Start.X + steps, Start.Y);

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, true)]
    [DataRow(true, false)]
    public void An_NPC_goes_round_the_traps_its_side_knows(bool companion, bool led)
    {
        var cells = AreaTrapCells.None;
        var scene = AreaAiRouteTests.Open(AreaAiRouteTests.Npc(0, [], 0, (1, 1), (1, 1)), hero: () => new(30, 30), companion: companion, led: led, adjust: (_, s) => s with { Shared = s.Shared with { KnownTraps = () => cells } });
        using var session = scene.Session;
        bool Round(AiPathKind kind, bool shortOf = false)
        {
            var path = scene.Host.PlanPath(scene.Npc, new AiPathRequest(kind, null, East(6), 1, false, false) { StopsShort = shortOf })!;
            return !path.Steps.Contains(East(3));
        }
        foreach (var (kind, shortOf) in new[] { (AiPathKind.ToTile, false), (AiPathKind.ToTile, true), (AiPathKind.Near, false), (AiPathKind.Attack, false), (AiPathKind.Escape, false) })
        {
            cells = AreaTrapCells.None;
            Assert.IsFalse(Round(kind, shortOf), $"{kind}: no trap");
            cells = AreaTrapCells.Of([(East(3), 0)]);
            Assert.AreEqual(!led, Round(kind, shortOf), $"{kind}: a trap nobody spotted");
            cells = AreaTrapCells.Of([(East(3), TrapRules.SpottedFlag)]);
            Assert.IsTrue(Round(kind, shortOf), $"{kind}: a spotted trap");
            cells = AreaTrapCells.Of([(East(3), TrapRules.PlacedByPcFlag | TrapRules.SpottedFlag)]);
            Assert.AreEqual(led, Round(kind, shortOf), $"{kind}: the hero's own trap");
        }
        Assert.AreEqual(AiStepBlock.Clear, scene.Host.StepBlocked(scene.Npc, East(1), false), "a step planned already is not refused");
    }

    [TestMethod]
    public void The_first_trap_object_of_a_tile_decides_alone()
    {
        var cells = AreaTrapCells.Of([(East(1), 0), (East(1), TrapRules.SpottedFlag)]);
        Assert.AreEqual((0, 1), (cells.PcSide.Count, cells.FreeNpc.Count));
    }
}

public sealed partial class AreaTrapsTests
{
    // ARC-WORLD-5470: the sets follow every change of a trap, and only those.
    [TestMethod]
    public void The_known_trap_cells_follow_a_trap_laid_spotted_and_removed_and_are_read_only_then()
    {
        using var session = LayingHero();
        AreaObjectRecord[] rows = [Row(1, 17, 30001), Row(2, 17, 30001, objectFlags: (uint)TrapRules.SpottedFlag), Row(3, 17, 30001, objectFlags: 0x2), Row(4, 3, 30001)];
        var targets = new AreaObjectTargets(1, rows, new Dictionary<AreaObjectKey, (string, SessionOpenableBaseline)>(), null);
        CellCoord At(int n) => new((int)rows[n - 1].WorldX!.Value, (int)rows[n - 1].WorldY!.Value);
        var known = new AreaKnownTraps();
        AreaTrapCells Cells() => known.World(session, 1, targets);
        void Same(CellCoord[] pcSide, CellCoord[] free, string why)
        {
            CollectionAssert.AreEquivalent(pcSide, Cells().PcSide.ToArray(), why + ": the PC's side");
            CollectionAssert.AreEquivalent(free, Cells().FreeNpc.ToArray(), why + ": a free NPC");
        }
        Same([At(2)], [At(1), At(2)], "the map's own; an off trap and a trapped scenery are none");
        var reads = known.Reads;
        var before = Cells();
        Assert.AreEqual(GameSessionDisposition.Changed, session.PlaceActor(session.Version, session.QueryActor() with { Cell = new(3, 3) }).Disposition);
        Assert.AreSame(before, Cells());
        Assert.AreEqual(reads, known.Reads, "another change of the session reads no trap");

        var marker = Lay(session);
        Same([At(2), LaidCell], [At(1), At(2)], "laid");
        var trapped = new SessionTrapped(new(1), AreaUseScriptHost.EntityId(rows[0]));
        var baseline = new SessionTrapBaseline(TrapCarrier.TrapObject, 30001, 0x1, 0, 0);
        Assert.AreEqual(GameSessionDisposition.Changed, session.MarkTrapSpotted(session.Version, trapped, baseline, TrapObserver.LedNpc).Disposition);
        Same([At(1), At(2), LaidCell], [At(1), At(2)], "spotted by a companion");
        using (var loaded = ConversationSessionFixture.SaveAndLoad(session))
        {
            Assert.IsTrue(known.World(loaded, 1, targets).PcSide.SetEquals(Cells().PcSide), "after a load");
            Assert.AreEqual(0, known.World(loaded, 2, null).PcSide.Count, "another map");
        }
        Assert.IsFalse(session.DisarmTrap(session.Version, trapped, baseline, TrapObserver.Player, true, false, 0).Mutation.Disposition == GameSessionDisposition.Rejected);
        Same([At(2), LaidCell], [At(2)], "disarmed");
        Assert.AreEqual(GameSessionDisposition.Changed, session.DestroyCreatedObject(session.Version, marker.Entity).Disposition);
        Same([At(2)], [At(2)], "the marker is gone");
        // On another chart the same cells move with its origin and keep their instance.
        var chart = new AreaChart(0, 0, new(5, 5), "TEST");
        var charted = known.On(chart, session, 1, targets);
        CollectionAssert.AreEqual(new[] { chart.ToChart(new(At(2).X, At(2).Y)) }, charted.PcSide.ToArray());
        Assert.AreSame(charted, known.On(chart, session, 1, targets));
    }

    [TestMethod]
    public void A_fired_laid_trap_leaves_the_known_cells()
    {
        WithContent(content =>
        {
            using var session = LayingHero();
            Lay(session);
            var known = new AreaKnownTraps();
            Assert.IsTrue(known.World(session, 1, null).PcSide.Contains(LaidCell));
            var effects = new Effects();
            var (_, traps) = Hosts(session, content, () => effects.Side, null);
            Assert.AreEqual(SessionTrapOutcome.Fired, traps.Step(LaidCell)!.Outcome);
            Assert.AreEqual(0, known.World(session, 1, null).PcSide.Count);
        });
    }
}
