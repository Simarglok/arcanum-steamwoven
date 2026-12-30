using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // Within the turn-based stage on the hero's subturn: the hero walks with a coin on the cursor. The coin pressed on an object leaves the walk and stays on the cursor (0x54ED30); pressed on a tile it is thrown,
    // and the walk is given up with no step paid twice (0x434F80). The rules are headless (HeroRequestsTests, HeroWalkGivenUpTests); here the viewer's own press decides what is dropped, and when.
    private void WalkGivenUpSmoke(GameSessionOwner session, Action<bool, string> require, Action frame, Action nextTurn)
    {
        nextTurn();
        var grid = (AreaGridSession)_worldActor.Session!;
        var from = grid.State.CommittedCell;
        var source = RouteSourceFor(grid);
        var way = Enum.GetValues<NeighborDirection>().Select(direction =>
        {
            var cells = new List<CellCoord>();
            for (var at = from; cells.Count < 3 && source.Assess(at, direction) == RouteStepVerdict.Open; cells.Add(at)) at = RoutePlanner.Neighbor(at, direction);
            return cells;
        }).MaxBy(cells => cells.Count)!;
        require(way.Count >= 2, $"ARC-COMBAT-6692: an open row of two tiles from {from}");
        require(HoldItemOnGameCursor(SessionHeroGrid.GoldEntity, "smoke") is not { } why, $"ARC-COMBAT-6692: a coin goes on the cursor ({HeldThrowNoticeForSelfTest}, gold {session.QueryGold()})");
        require(HeroRequests.Apply(new WalkRequest(way[^1], Ctrl: false, Runs: false)).Outcome == HeroRequestOutcome.Done, "ARC-COMBAT-6692: the hero walks");
        for (var i = 0; i < 100 && grid.State.Phase == MovementPhase.Settled; i++) frame();
        require(Main() is GoalType.MoveToTile && grid.State.Phase != MovementPhase.Settled, $"ARC-COMBAT-6692: the hero is in a step of the walk ({Main()}, {grid.State.Phase})");

        var world = grid.Chart.ToWorld(way[0]);
        var tile = new CellCoord(checked((int)world.X), checked((int)world.Y));
        var thing = _readyArea!.Snapshot.Objects.Select(o => o.Key).First(key => Flights.ThrowStartRefusal(SessionHeroGrid.GoldEntity, tile, key) == AreaHeroThrowRefusal.None);
        var points = session.QueryCombatRound()!.ActionPoints;
        require(!ThrowGameCursorItem(tile, thing) && Main() is GoalType.MoveToTile && _gameCursorItem is not null, $"ARC-COMBAT-6692: the coin pressed on an object leaves the walk and the cursor ({Main()}, {_gameCursorItem?.Item})");
        require(ThrowGameCursorItem(tile) && Main() is GoalType.ThrowItem, $"ARC-COMBAT-6692: the coin pressed on a tile is thrown ({Main()}, {HeldThrowNoticeForSelfTest})");
        require(session.QueryCombatRound()!.ActionPoints == points, $"ARC-COMBAT-6692: giving up the walk pays nothing: {points} -> {session.QueryCombatRound()!.ActionPoints}");

        CancelAreaAttack(null);
        PutBackGameCursorItem("smoke");
        for (var i = 0; i < 200 && (grid.State.Phase != MovementPhase.Settled || Main() is not null); i++) frame();
        require(Main() is null && _gameCursorItem is null, $"ARC-COMBAT-6692: nothing is left of the throw ({Main()}, {_gameCursorItem?.Item})");
        GD.Print($"ARC-COMBAT-6692 native-smoke walk-given-up PASS map={CurrentAreaMap} at={grid.State.CommittedCell} points={points}");

        GoalType? Main() => session.QueryGoals().MainRunOf(AreaHeroRunsHost.Hero)?.Bottom.Goal;
    }
}
