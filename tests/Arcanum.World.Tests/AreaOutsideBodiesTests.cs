using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// A window of the main map makes bodies for the rows of its nine sectors; a creature of the sectors around them that was left inside gets one of its own (<see cref="AreaOutsideBodies"/>). Invented sectors: (1, 0) is the
/// window's own, (0, 0) the ring's with the creature's first cell (62, 10). No original data.
/// </summary>
[TestClass]
public sealed class AreaOutsideBodiesTests
{
    private const int Map = AreaAiHostRebindTests.Map;
    private static readonly CellCoord Inside = new(64, 10), Ring = new(63, 10), FarRing = new(130, 10);

    private static AreaSnapshot Window(IEnumerable<AreaObjectRecord> rows, bool window = true) => new(new object(), 1,
        new AreaSourcePlan(1, Map, new(1, 0), 0, "maps/test", [], [])
        {
            Selection = window ? AreaSectorSelection.Window : AreaSectorSelection.AllSectors,
            Window = window ? new([new(new(1, 0), AreaScope.Core, null), new(new(0, 0), AreaScope.Context, null), new(new(2, 0), AreaScope.Context, null)]) : null,
        }, [], [], [.. rows], [], new AreaReconciliation(1, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0), []);

    private static AreaObjectRecord Context(AreaObjectRecord row) => row with { Scope = AreaScope.Context };

    private static AreaObjectRecord With(AreaObjectRecord row, params (int Slot, long Value)[] fields) => row with
    {
        EffectiveFields = [.. row.EffectiveFields.Where(f => !fields.Any(w => w.Slot == f.Slot)), .. fields.Select(w => AreaAiHostRebindTests.Field(w.Slot, w.Value))],
    };

    private static AreaObjectRecord Critter(AreaObjectRecord row) => With(row, (0, 0x20000000));

    private static void Stand(GameSessionOwner session, string npc, CellCoord cell, int map = Map) =>
        Assert.AreEqual(GameSessionFailure.None, session.RecordNpcPlace(session.Version, new(map), npc, cell, NeighborDirection.XPlus).Failure);

    [TestMethod]
    public void A_creature_of_the_ring_is_named_once_it_is_recorded_inside_the_window_alive_or_dead()
    {
        foreach (var dead in new[] { false, true })
        {
            using var f = AreaAiHostRebindTests.Open();
            var bodies = new AreaOutsideBodies(Window([Context(Critter(f.RowA)), Context(Critter(f.RowB))]));
            Assert.AreEqual(2, bodies.Ring);
            Assert.AreEqual(0, bodies.Here(f.Session).Count, "both on their first cells");
            Stand(f.Session, f.A, Ring);
            Assert.AreEqual(0, bodies.Here(f.Session).Count, "moved, still in the ring");
            if (dead) Assert.AreEqual(GameSessionDisposition.Changed, f.Session.Kill(f.Session.Version, SessionLifeTarget.Critter(f.A, new LifeFacts(), LifeState.Unharmed)).Disposition);
            Stand(f.Session, f.A, Inside);
            Assert.AreEqual(f.A, bodies.Here(f.Session).Single().Entity);
            Assert.AreEqual(2, bodies.Ring);
            // It goes on being drawn when it walks out of the sectors again, and is never named twice.
            Stand(f.Session, f.A, FarRing);
            Assert.AreEqual(f.A, bodies.Here(f.Session).Single().Entity);
            Stand(f.Session, f.B, Inside);
            CollectionAssert.AreEquivalent(new[] { f.A, f.B }, bodies.Here(f.Session).Select(b => b.Entity).ToArray());
        }
    }

    [TestMethod]
    public void A_load_names_it_again_from_the_record()
    {
        using var f = AreaAiHostRebindTests.Open();
        Stand(f.Session, f.A, Inside);
        using var loaded = f.Reload();
        Assert.AreEqual(f.A, new AreaOutsideBodies(Window([Context(Critter(f.RowA))])).Here(loaded.Session).Single().Entity);
    }

    [TestMethod]
    public void What_the_plan_draws_or_leaves_out_by_its_flags_gets_no_second_body()
    {
        using var f = AreaAiHostRebindTests.Open();
        Stand(f.Session, f.A, Inside);
        int Named(AreaObjectRecord row, bool window = true) => new AreaOutsideBodies(Window([row], window)).Here(f.Session).Count;
        var row = Context(Critter(f.RowA));
        Assert.AreEqual(1, Named(row));
        Assert.AreEqual(0, Named(row with { Scope = AreaScope.Core }), "its first cell is in the window: the plan draws it");
        Assert.AreEqual(0, Named(row, window: false), "a map shown whole");
        Assert.AreEqual(0, Named(row with { Type = 15 }), "no creature");
        foreach (var flags in new[] { 0x1L, 0x100L, 0x200L, 0x1000L }) Assert.AreEqual(0, Named(With(row, (18, flags))), $"flags 0x{flags:X}");
        Assert.AreEqual(1, Named(With(row, (18, 0x4))), "one that lies flat");
        Assert.AreEqual(0, Named(row with { EffectiveFields = [.. row.EffectiveFields.Where(field => field.Slot != 0)] }), "no art");
    }

    [TestMethod]
    public void One_that_is_on_another_map_or_is_led_by_the_hero_is_not_named()
    {
        using var f = AreaAiHostRebindTests.Open();
        var bodies = new AreaOutsideBodies(Window([Context(Critter(f.RowA)), Context(Critter(f.RowB))]));
        Stand(f.Session, f.A, Inside, Map + 1);
        Stand(f.Session, f.B, Inside);
        Assert.AreEqual(GameSessionFailure.None, f.Session.ApplyChanges(f.Session.Version, null, [new(new(Map), AreaCompanionPlacement.MapKey(f.B), Map + 1)]).Failure);
        Assert.AreEqual(0, bodies.Here(f.Session).Count);
        Assert.AreEqual(GameSessionFailure.None, f.Session.ApplyChanges(f.Session.Version, null, [new(new(Map), AreaCompanionPlacement.MapKey(f.B), null)]).Failure);
        Assert.AreNotEqual(GameSessionDisposition.Rejected, f.Session.ForceJoinParty(f.Session.Version, f.B).Disposition);
        Assert.IsTrue(WorldAssembly.Leads(f.Session, f.B));
        Assert.AreEqual(0, bodies.Here(f.Session).Count, "the group draws it");
    }

    [TestMethod]
    public void The_place_asked_for_one_creature_is_the_one_the_host_stands_it_on()
    {
        using var f = AreaAiHostRebindTests.Open();
        Stand(f.Session, f.A, Inside);
        // The body of a companion that died here has the group's record alone.
        Assert.AreEqual(GameSessionFailure.None, f.Session.ApplyChanges(f.Session.Version, null, [new(new(Map), AreaCompanionPlacement.Key(f.B), AreaCompanionPlacement.Encode(Ring, NeighborDirection.XPlus))]).Failure);
        var all = AreaCompanionPlacement.StandingPlaces(f.Session, new(Map)).ToDictionary(place => place.Entity, place => (CellCoord?)place.World);
        Assert.AreEqual(2, all.Count);
        foreach (var (npc, cell) in all) Assert.AreEqual(cell, AreaCompanionPlacement.StandingCell(f.Session, new(Map), npc), npc);
        Assert.IsNull(AreaCompanionPlacement.StandingCell(f.Session, new(Map), "oid:nobody"));
    }

    [TestMethod]
    public void Its_body_is_the_one_the_plan_would_make_of_the_row()
    {
        using var f = AreaAiHostRebindTests.Open();
        var chart = AreaChart.Exterior;
        foreach (var flags in new[] { 0L, 0x4L, 0x80L })
            foreach (var (x, y) in new[] { (0, 0), (13, -9) })
            {
                var name = $"flags 0x{flags:X} offset {x},{y}";
                var row = With(f.RowA, (0, 0x20000000), (2, x), (3, y), (8, 0), (9, 0xFFFFFF), (10, 255), (11, 75), (18, flags)) with { WorldX = 92930, WorldY = 82562 };
                AreaVisualRecord Art(AreaObjectKey? of, int ox, int oy) => new(new(AreaSourceKind.Mobile, new("art", 0, 0), 7, "x", Object: of), 0x20000000, 0, new(new(AreaSourceRole.Resource2), 1, 0, 100, 100, 0, "n"), "p", 100, 0, 0, 0, 0, 0, 0,
                    false, 121, 81, 61, 71, 0, 0, ox, oy, 100, 1, 121 * 81 * 4, "r", "synthetic");
                var plan = AreaScenePlan.Create([], [row], [Art(row.Key, x, y)], chart).Commands.Single();
                var (command, visual) = AreaOutsideBodies.Body(chart, row, Art(null, 0, 0));
                Assert.AreEqual(plan, command, name);
                Assert.AreEqual((x, y, (AreaObjectKey?)row.Key), (visual.ObjectOffsetX, visual.ObjectOffsetY, visual.Key.Object), name);
            }
    }
}
