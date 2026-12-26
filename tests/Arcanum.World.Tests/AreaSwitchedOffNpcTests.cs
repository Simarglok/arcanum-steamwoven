using Arcanum.Data.Area;
using Arcanum.Data.Scripts;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.Scripting.Scr;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-WORLD-1474: the cells an NPC the map data stores off, or a script switched off, holds in the planner's overlay and the hero's:
/// a switched-on one its data cell (ARC-WORLD-1436), one with a recorded place that place, a switched-off one none.</summary>
[TestClass]
public sealed class AreaSwitchedOffNpcTests
{
    private const int OffBit = 0x2, Map = AreaAiHostRebindTests.Map;
    // The mover (the fixture's NPC A) stands on Start; Next is the cell one step off, on its straight way to Goal.
    private static readonly CellCoord Start = new(62, 10), Next = new(61, 10), Goal = new(58, 10), Far = new(40, 25), Placed = new(62, 11);
    private static readonly string Companion = "oid:" + new string('z', 64);

    private sealed class Live(AreaAiHostRebindTests.Fixture f, AreaGridSession grid) : IPcOccupancyLive
    {
        public GameSessionOwner? Session => f.Session;
        public AreaGridSession? Grid => grid;
        public int Map => AreaSwitchedOffNpcTests.Map;
        public AreaObjectTargets? ObjectTargets() => null;
        public AreaAiHost? Ai => f.Host;
        public AreaCompanionGroup? Companions => null;
        public AreaCombatHost? Combat => f.Combat;
    }

    // The map's two NPCs, B on origin; B reads as gone while its session off bit is set.
    private static (AreaAiHostRebindTests.Fixture F, Func<AreaAiHost> Build) Open(CellCoord origin,
        Func<AreaAiHostRebindTests.Fixture, IReadOnlyList<(AreaObjectKey, string, CellCoord)>>? switchedOn = null)
    {
        var f = AreaAiHostRebindTests.Open(changeB: row => row with { WorldX = origin.X, WorldY = origin.Y });
        var scene = f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f), new(f.B, f.RowB, origin)]) with
        {
            Shared = AreaAiEmptyScene.Shared with
            {
                Removed = () => IsOff() ? new HashSet<AreaObjectKey> { f.RowB.Key } : [], IsRemoved = key => key == f.RowB.Key && IsOff(),
                SwitchedOn = switchedOn is null ? () => [] : () => switchedOn(f),
            },
        };
        bool IsOff() => (f.Session.QueryObjectFlags(f.B).Object(0) & OffBit) != 0;
        AreaAiHost Build() => f.Build(scene);
        Build();
        return (f, Build);
    }

    private static void Off(AreaAiHostRebindTests.Fixture f, bool off) =>
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.WriteObjectFlag(f.Session.Version, f.B, SessionObjectFlagField.Object, OffBit, off, false).Disposition);

    private static void Record(AreaAiHostRebindTests.Fixture f, CellCoord cell) =>
        Assert.AreEqual(GameSessionDisposition.Changed,
            f.Session.RecordNpcPlace(f.Session.Version, new SessionMapId(Map), f.B, cell, NeighborDirection.XPlus).Disposition);

    private static bool Plans(AreaAiHostRebindTests.Fixture f, string? target)
    {
        var path = f.Host!.PlanPath(f.A, new(AiPathKind.ToTile, target, Goal, 0, false, false));
        Assert.IsNotNull(path);
        return path.Steps.Contains(Next);
    }

    [TestMethod]
    public void A_switched_on_npc_holds_its_data_cell_in_the_planner_overlay()
    {
        var (f, _) = Open(Far, f => [(f.RowB.Key, f.B, Next)]);
        using var fixture = f;
        Assert.IsFalse(f.Host!.StepClear(f.A, Next), "held");
        Assert.IsFalse(Plans(f, null), "a plan goes around it");
        Assert.IsTrue(Plans(f, f.B), "the target's own cell does not block a path into it");
        Off(f, true);
        Assert.IsTrue(f.Host.StepClear(f.A, Next), "switched off again: not held");
        Assert.IsTrue(Plans(f, null));
    }

    [TestMethod]
    public void The_mover_and_a_critter_the_host_has_no_row_for_hold_no_switched_on_cell()
    {
        var (mover, _) = Open(Far, f => [(f.RowA.Key, f.A, Next)]);
        using var first = mover;
        Assert.IsTrue(mover.Host!.StepClear(mover.A, Next), "its own cell of the data");
        var (companion, _) = Open(Far, f => [(f.RowB.Key, Companion, Next)]);
        using var second = companion;
        Assert.IsTrue(companion.Host!.StepClear(companion.A, Next), "a companion is held by its own walk, not by the data's cell");
    }

    [TestMethod]
    public void A_moved_switched_on_npc_holds_the_cell_it_stands_on_not_its_data_cell()
    {
        var (f, build) = Open(Far, f => [(f.RowB.Key, f.B, Next)]);
        using var fixture = f;
        Record(f, Placed);
        var host = build();
        Assert.IsTrue(host.StepClear(f.A, Next), "the data cell is left");
        Assert.IsFalse(host.StepClear(f.A, Placed), "the recorded place is held");
    }

    [TestMethod]
    public void A_switched_off_critter_refuses_no_step()
    {
        var (f, _) = Open(Next);
        using var fixture = f;
        Assert.AreEqual(AiStepBlock.Occupied, f.Host!.StepBlocked(f.A, Next, false, lastOfPath: true));
        Off(f, true);
        Assert.AreEqual(AiStepBlock.Clear, f.Host.StepBlocked(f.A, Next, false, lastOfPath: true));
    }

    [TestMethod]
    public void A_host_built_while_the_npc_is_off_stands_it_on_its_recorded_place_once_on()
    {
        // B's data cell is Next; the session placed it on Placed and switched it off.
        var (f, build) = Open(Next, f => [(f.RowB.Key, f.B, Next)]);
        using var fixture = f;
        Record(f, Placed);
        Off(f, true);
        var host = build();
        Assert.AreEqual(Placed, host.Tile(f.B));
        Assert.IsTrue(host.StepClear(f.A, Placed), "off: no cell held");
        Off(f, false);
        Assert.AreEqual(Placed, host.Tile(f.B));
        Assert.IsFalse(host.StepClear(f.A, Placed), "on: the place is held");
        Assert.IsTrue(host.StepClear(f.A, Next), "the old data cell is free");
    }

    [TestMethod]
    public void A_moved_npc_that_is_switched_off_leaves_no_cell_held_in_either_overlay()
    {
        var (f, build) = Open(Far);
        using var fixture = f;
        Record(f, Next);
        var host = build();
        var grid = new AreaGridSession(host.Scene.Steps!, SimulationTime.At(0), StepDuration.Of(1), chart: host.Scene.Chart, start: AreaAiHostRebindTests.HeroCell);
        var overlay = new AreaPcOverlay(new Live(f, grid));
        CollectionAssert.Contains(overlay.Pc()!.Occupied.ToArray(), Next);
        Assert.IsFalse(host.StepClear(f.A, Next));
        Off(f, true);
        CollectionAssert.DoesNotContain(overlay.Pc()!.Occupied.ToArray(), Next, "the hero's step");
        CollectionAssert.DoesNotContain(overlay.ForCompanion(AreaOccupancy.None).Occupied.ToArray(), Next, "a companion's step");
        Assert.IsTrue(host.StepClear(f.A, Next), "an NPC's step");
        Off(f, false);
        CollectionAssert.Contains(overlay.Pc()!.Occupied.ToArray(), Next, "on again");
    }

    // AreaUseScriptHost.IsSwitchedOff for an NPC row of a map that is not the shown one: the data's off flag under the session's bit.
    [TestMethod]
    public void A_script_reads_a_stored_off_npc_of_another_map()
    {
        AreaHeartbeatScriptTests.WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var row = AreaHeartbeatScriptTests.Row(1, 16, 806, OffBit);
            var entity = AreaHeartbeatScriptTests.Ref(1).Code;
            var other = new AreaInventoryMap(2, new([new(entity, SessionHolderKind.Npc, false, false, [], [])], []), new Dictionary<string, AreaObjectRecord> { [entity] = row });
            var host = new AreaUseScriptHost(session, 1, [], [other], content, new AreaScriptWorld(() => null, _ => false, _ => null, () => null, null));
            var npc = new ScrObjectRef(2, entity);
            Assert.AreEqual(true, host.IsSwitchedOff(npc), "stored off");
            Assert.AreEqual(GameSessionDisposition.Changed, session.WriteObjectFlag(session.Version, entity, SessionObjectFlagField.Object, OffBit, false, true).Disposition);
            Assert.AreEqual(false, host.IsSwitchedOff(npc), "switched on by the session");
        });
    }

    // The hidden set of a map with no inventory host (the viewer's refused seed): targets built without one.
    [TestMethod]
    public void Without_an_inventory_the_gone_set_holds_a_stored_off_npc_until_the_session_switches_it_on()
    {
        using var session = ConversationSessionFixture.Create();
        var stored = AreaHeartbeatScriptTests.Row(1, 16, 806, OffBit);
        var on = AreaHeartbeatScriptTests.Row(2, 16, 806);
        var targets = new AreaObjectTargets(1, [stored, on], new Dictionary<AreaObjectKey, (string, SessionOpenableBaseline)>(), null);
        CollectionAssert.AreEquivalent(new[] { stored.Key }, targets.Gone(session).ToArray(), "stored off and still off");
        var entity = AreaHeartbeatScriptTests.Ref(1).Code;
        Assert.AreEqual(GameSessionDisposition.Changed, session.WriteObjectFlag(session.Version, entity, SessionObjectFlagField.Object, OffBit, false, true).Disposition);
        Assert.AreEqual(0, targets.Gone(session).Count, "switched on");
        Assert.AreEqual(GameSessionDisposition.Changed, session.WriteObjectFlag(session.Version, AreaHeartbeatScriptTests.Ref(2).Code, SessionObjectFlagField.Object, OffBit, true, false).Disposition);
        CollectionAssert.AreEquivalent(new[] { on.Key }, targets.Gone(session).ToArray(), "switched off by the session");
    }
}
