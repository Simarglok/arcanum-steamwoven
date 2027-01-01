using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Arcanum.World.Tests;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>When a walking actor's grid asks for a slip: once at the centre of each walked tile, before a next step is charged or begun.</summary>
[TestClass]
public sealed class AreaGridSlipTests
{
    private readonly List<CellCoord> _asked = [], _charged = [];
    private Func<CellCoord, bool> _slips = _ => false;

    private AreaGridSession Open()
    {
        using var source = new AreaOwnerFixture(motionBodies: true);
        var steps = AreaOwnerFixture.Steps(source.Owner.LoadStrict(), source.Streams[new(AreaSourceRole.Module)].Bytes, 7);
        return new(steps, SimulationTime.At(0), StepDuration.Of(8))
        {
            Slips = cell => { _asked.Add(cell); return _slips(cell); },
            StepCharge = (key, _) => { _charged.Add(key.To); return null; },
        };
    }

    private static InputBatch Input(int time, long sequence, NeighborDirection? direction) => new(SimulationTime.At(time),
        [MovementInput.Set(sequence, direction is { } d ? ActorIntent.Toward(d) : ActorIntent.Neutral)]);

    [TestMethod]
    public void Each_walked_tile_asks_once_at_its_centre_whatever_the_length_of_the_frames()
    {
        foreach (var frame in new[] { 1, 3, 8, 24 })
        {
            _asked.Clear();
            var grid = Open();
            grid.Advance(SimulationTime.At(0), [Input(0, 0, NeighborDirection.XPlus)]);
            for (var time = frame; time <= 24; time += frame) Assert.IsNull(grid.Advance(SimulationTime.At(time), []).SlippedOn);
            CollectionAssert.AreEqual(new CellCoord[] { new(7, 1), new(8, 1), new(9, 1) }, _asked, $"frames of {frame}");
        }
    }

    [TestMethod]
    public void Nothing_is_asked_before_the_centre()
    {
        var grid = Open();
        grid.Advance(SimulationTime.At(7), [Input(0, 0, NeighborDirection.XPlus)]);
        Assert.AreEqual(new CellCoord(7, 1), grid.State.CommittedCell, "past the border");
        Assert.AreEqual(0, _asked.Count);
    }

    [TestMethod]
    public void One_that_slips_stands_on_the_tile_and_pays_no_next_step()
    {
        var grid = Open();
        _slips = cell => cell == new CellCoord(8, 1);
        var advance = grid.Advance(SimulationTime.At(40), [Input(0, 0, NeighborDirection.XPlus)]);
        Assert.AreEqual((CellCoord?)new CellCoord(8, 1), advance.SlippedOn);
        Assert.AreEqual((new CellCoord(8, 1), MovementPhase.Settled), (grid.State.CommittedCell, grid.State.Phase));
        CollectionAssert.AreEqual(new CellCoord[] { new(7, 1), new(8, 1) }, _charged);
        Assert.AreEqual(AreaGridSession.SlippedReason, advance.AreaEvidence[^1].Live!.Value.ReasonCode);
        Assert.IsNull(grid.Advance(SimulationTime.At(41), []).SlippedOn, "told once");
        Assert.AreEqual(2, _asked.Count);
    }

    [TestMethod]
    public void The_last_tile_of_a_way_asks_too()
    {
        var grid = Open();
        _slips = _ => true;
        grid.Advance(SimulationTime.At(1), [Input(0, 0, NeighborDirection.XPlus)]);
        var advance = grid.Advance(SimulationTime.At(20), [Input(8, 1, null)]);
        Assert.AreEqual((CellCoord?)new CellCoord(7, 1), advance.SlippedOn);
    }

    [TestMethod]
    public void A_step_at_once_and_a_relocation_ask_nothing()
    {
        var grid = Open();
        _slips = _ => true;
        Assert.IsNull(grid.StepAtOnce(new(7, 1))!.SlippedOn, "the fast walk of a round asks no tile");
        grid.Advance(SimulationTime.At(4), [Input(0, 1, NeighborDirection.XPlus)]);
        Assert.IsTrue(grid.Relocate(new(9, 1)), "moved away in the middle of a step");
        Assert.IsNull(grid.Advance(SimulationTime.At(5), []).SlippedOn);
        Assert.AreEqual(0, _asked.Count);
    }
}
