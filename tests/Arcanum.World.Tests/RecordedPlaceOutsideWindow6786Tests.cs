using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// The hero comes back to the main map by an exit that opens another window than the one the fight was in, and the place where an NPC fell or stands lies in a sector the new window does not hold. A host built
/// then (after a map change, a load) stands the NPC there and not on its map data's cell. Invented sectors of the rebind tests (64 × 64 open cells), no original data.
/// </summary>
[TestClass]
public sealed class RecordedPlaceOutsideWindow6786Tests
{
    private const int Map = AreaAiHostRebindTests.Map;
    private static readonly CellCoord Near = new(63, 10), Beyond = new(64, 10), FirstCell = new(62, 10);

    private static AreaAiHost Fight(AreaAiHostRebindTests.Fixture f)
    {
        f.Loaded = AreaStepSnapshot.Union([AreaAiHostRebindTests.Sector(0, 0), AreaAiHostRebindTests.Sector(1, 0)]);
        return f.Build(f.Scene(0, f.Loaded, [AreaAiHostRebindTests.NpcA(f)], withChart: true));
    }

    // The window the hero comes back to: the NPC's row is in it, the sector it went to is not, and no sector chart is built yet.
    private static AreaAiHost Return(AreaAiHostRebindTests.Fixture f)
    {
        f.Host?.Retire();
        f.Loaded = null;
        return f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f)], withChart: true));
    }

    private static void Go(AreaAiHost host, string npc, string how)
    {
        switch (how)
        {
            case "walk":
                host.BeginCritterUntestedStep(npc, Near, false);
                host.BeginCritterUntestedStep(npc, Beyond, false);
                break;
            case "fast turn": Assert.IsTrue(host.JumpTo(npc, Near, Beyond)); break;
            case "push": Assert.IsTrue(host.PushSlide(npc, Beyond, 100, 0)); break;
            default: throw new AssertFailedException(how);
        }
        Assert.AreEqual(Beyond, host.Tile(npc), how);
    }

    private static void Down(GameSessionOwner session, string npc, string state)
    {
        var target = SessionLifeTarget.Critter(npc, new LifeFacts(), LifeState.Unharmed);
        if (state == "dead") Assert.AreEqual(GameSessionDisposition.Changed, session.Kill(session.Version, target).Disposition);
        if (state == "unconscious") Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyDamage(session.Version, target, new LifeDamage { Fatigue = 5000 }).Disposition);
    }

    [TestMethod]
    [DataRow("walk", "dead", false)]
    [DataRow("fast turn", "dead", false)]
    [DataRow("push", "dead", false)]
    [DataRow("walk", "dead", true)]
    [DataRow("push", "dead", true)]
    [DataRow("fast turn", "unconscious", false)]
    [DataRow("push", "unconscious", true)]
    [DataRow("walk", "alive", false)]
    [DataRow("walk", "alive", true)]
    public void An_npc_is_where_it_was_left_though_the_window_does_not_hold_its_sector(string how, string state, bool load)
    {
        using var f = AreaAiHostRebindTests.Open();
        var host = Fight(f);
        Go(host, f.A, how);
        Down(f.Session, f.A, state);
        var facing = host.FacingOf(f.A);
        using var loaded = load ? f.Reload() : null;
        var after = loaded ?? f;
        var back = Return(after);
        Assert.AreEqual(Beyond, back.Tile(f.A), back.TraceOf(f.A)?.Step);
        Assert.AreEqual(facing, back.FacingOf(f.A), "its last facing");
        Assert.AreEqual(Beyond, after.Session.QueryNpcPlace(f.A)?.World, "the record stays");

        // The window then moves to the sector it lies in: the host goes on and has it there still.
        after.Loaded = AreaStepSnapshot.Union([AreaAiHostRebindTests.Sector(0, 0), AreaAiHostRebindTests.Sector(1, 0)]);
        back.Rebind(after.Scene(0, after.Loaded, [AreaAiHostRebindTests.NpcA(after)], withChart: true));
        Assert.AreEqual(Beyond, back.Tile(f.A), "after the window move");
    }

    [TestMethod]
    public void The_pixel_offset_of_a_body_left_off_its_tiles_centre_comes_back_with_it()
    {
        using var f = AreaAiHostRebindTests.Open();
        var host = Fight(f);
        Go(host, f.A, "push");
        host.PushInterrupted(f.A, Beyond, (11, -6));
        Down(f.Session, f.A, "dead");
        var back = Return(f);
        Assert.AreEqual((Beyond, (11, -6)), (back.Movers.Of(f.A)!.Cell, back.Movers.Of(f.A)!.Rest));
    }

    [TestMethod]
    [DataRow(92982, 60_000_000)]
    [DataRow(128_000, 10)]
    public void A_window_refuses_a_damaged_place_off_the_map(int x, int y)
    {
        using var f = AreaAiHostRebindTests.Open();
        Assert.AreEqual(GameSessionFailure.None, f.Session.RecordNpcPlace(f.Session.Version, new(Map), f.A, new CellCoord(x, y), NeighborDirection.XPlus).Failure);
        Assert.AreEqual(FirstCell, Return(f).Tile(f.A));
        Assert.AreEqual(GameSessionFailure.None, f.Session.RecordNpcPlace(f.Session.Version, new(Map), f.A, new CellCoord(127_999, 127_999), NeighborDirection.XPlus).Failure);
        Assert.AreEqual(new CellCoord(127_999, 127_999), Return(f).Tile(f.A), "the last cell of the map");
    }

    [TestMethod]
    public void A_whole_map_refuses_a_place_it_does_not_hold_and_a_living_npc_does_not_take_the_heros_cell()
    {
        using var f = AreaAiHostRebindTests.Open();
        Assert.AreEqual(GameSessionFailure.None, f.Session.RecordNpcPlace(f.Session.Version, new(Map), f.A, new CellCoord(5000, 10), NeighborDirection.XPlus).Failure);
        Assert.AreEqual(FirstCell, f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f)])).Tile(f.A), "a whole map without that cell");
        Assert.AreEqual(GameSessionFailure.None, f.Session.RecordNpcPlace(f.Session.Version, new(Map), f.A, AreaAiHostRebindTests.HeroCell, NeighborDirection.XPlus).Failure);
        Assert.AreEqual(FirstCell, Return(f).Tile(f.A), "the hero's own cell");
        Down(f.Session, f.A, "dead");
        Assert.AreEqual(AreaAiHostRebindTests.HeroCell, Return(f).Tile(f.A), "a body may lie on it");
    }
}
