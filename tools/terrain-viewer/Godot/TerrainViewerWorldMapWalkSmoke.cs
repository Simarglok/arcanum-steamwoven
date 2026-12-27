using Arcanum.Presentation;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// The world map while the hero walks (a part of stage "bar"): W and the Map button, pressed between two cells of a clicked walk and of a held stick, open the map (0x5607E0 asks nothing
// about movement and ends the hero's actions, 0x424070); the hero ends its step on a cell and walks no further, the held stick included. The world frames are given with the wall clock's time (an automated window has no complete input of its own). Prints outcomes only.
public partial class ViewerToolsApp
{
    private async Task RunWorldMapWalkSmokeAsync(Func<AreaBarButton, Task> click, Func<int, Task> frames, Action<bool, string> require)
    {
        require(_worldActor.Session is AreaGridSession, "map-walk: the hero stands on an area map");
        var (focused, simulatedFocus, testTime) = (_worldFocused, _worldFocusSimulationForSelfTest, _worldTestTime);
        var held = default(Vec2);
        static SimulationTime Now() => SimulationTime.At((long)Time.GetTicksMsec() + 1, 1_000); // the next whole millisecond is not behind a live observation
        MovementState State() => _worldActor.Session!.State;
        async Task Frame()
        {
            if (HeroRunsHost()?.WalkRun is not null) TickAreaClock((long)Time.GetTicksMsec()); // the table walks the hero
            WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(held) }, .016, true, Now());
            await frames(1);
        }
        async Task<bool> BetweenCells()
        {
            for (long until = 0; State().Phase == MovementPhase.Settled && SmokeWaiting(ref until, 1_000);) await Frame();
            return State().Phase != MovementPhase.Settled;
        }
        try
        {
            (_worldFocusSimulationForSelfTest, _worldTestTime) = (true, Now());
            foreach (var stickWalk in new[] { false, true })
                foreach (var key in new[] { false, true })
                {
                    var name = $"{(key ? "W" : "Map")} in a {(stickWalk ? "stick" : "click")} walk";
                    _worldFocused = true; SelectSimulatedPadForSelfTest();
                    for (var i = 0; i < 3; i++) await Frame();
                    var start = State().CommittedCell;
                    if (stickWalk)
                        foreach (var direction in new Vec2[] { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) })
                        {
                            held = direction;
                            if (await BetweenCells()) break;
                        }
                    else
                        foreach (var (dx, dy) in new[] { (10, 0), (-10, 0), (0, 10), (0, -10) })
                        {
                            var grid = (AreaGridSession)_worldActor.Session!;
                            var near = grid.Chart.ToWorld(start with { X = start.X + dx, Y = start.Y + dy });
                            if (ApproachCell(grid, near.X, near.Y, 3) is not { } goal) continue;
                            HeroRequests.Apply(new WalkRequest(goal, Ctrl: false));
                            if (await BetweenCells()) break;
                        }
                    require(State().Phase != MovementPhase.Settled && HeroWalking, $"{name}: the hero is between two cells: {State().Phase} walking={HeroWalking}");
                    var pressed = State().CommittedCell;
                    if (key) InventoryKey(Key.W); else await click(AreaBarButton.Map);
                    var waited = 0;
                    for (long until = 0; !WorldMapOpen && SmokeWaiting(ref until, 5_000); waited++) await Frame();
                    require(WorldMapOpen, $"{name}: the press opened the map: {_worldMapStatus}");
                    require(!HeroWalking && State().Phase == MovementPhase.Settled, $"{name}: the hero stands: {State().Phase} walking={HeroWalking}");
                    var stands = State().CommittedCell;
                    require(Math.Max(Math.Abs(stands.X - pressed.X), Math.Abs(stands.Y - pressed.Y)) <= 1, $"{name}: it ended its step and walked no further: {pressed} to {stands}");
                    for (long until = 0; SmokeWaiting(ref until, 500);) await Frame();
                    require(State().CommittedCell == stands && WorldMapOpen, $"{name}: it stays while the map is open: {stands} to {State().CommittedCell}");
                    held = default;
                    CloseWorldMapByPlayer();
                    await frames(2);
                    require(!WorldMapOpen, $"{name}: the map closed");
                    GD.Print($"native-smoke map-walk {name}: start={start} pressed={pressed} stands={stands} frames={waited}");
                }
            GD.Print("native-smoke map-walk PASS (W and Map, click and stick)");
        }
        finally
        {
            if (WorldMapOpen) CloseWorldMapByPlayer();
            ReleaseSimulatedPadForSelfTest();
            RestoreWorldTestTime(testTime);
            (_worldFocused, _worldFocusSimulationForSelfTest) = (focused, simulatedFocus);
        }
    }
}
