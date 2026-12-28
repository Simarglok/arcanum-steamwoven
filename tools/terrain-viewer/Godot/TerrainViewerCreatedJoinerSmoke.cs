using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // Part of the stage "created-critter" (ARC-WORLD-6229): a created critter that the AI host walked and turned joins, and is drawn, on that cell in that facing (the join 0x45DE90 writes neither), and once it left and walked on, on the newer one.
    // The host's records are written here, so no wandering decides the cells. ARC_AREA_CREATED_CRITTER_CAPTURE=PREFIX saves PREFIX-join.png, the first join, before the look at it is judged.
    private async Task CreatedCritterJoinsInPlaceAsync(GameSessionOwner session, SessionCreatedObject made, Func<Task> settle, Action<bool, string> require)
    {
        var grid = (AreaGridSession)_worldActor.Session!;
        var chart = grid.Chart;
        var free = Enum.GetValues<NeighborDirection>().Select(d => Arcanum.Simulation.Navigation.RoutePlanner.Neighbor(made.Cell, d)).Where(c => grid.Snapshot.IsAdmitted(new(c.X, c.Y))).Take(2).ToArray();
        require(free.Length == 2, "two free cells beside the one it was made on");
        for (var join = 0; join < 2; join++)
        {
            var (cell, facing) = (free[join], join == 0 ? NeighborDirection.YPlus : NeighborDirection.XMinus);
            require(session.RecordNpcPlace(session.Version, made.Map, made.Entity, cell, facing).Disposition == GameSessionDisposition.Changed, $"join {join}: the walked place is recorded");
            require(session.ForceJoinParty(session.Version, made.Entity).Disposition == GameSessionDisposition.Changed, $"join {join}: the critter joins the party");
            // At once: no frame may drive it after the hero before the look.
            SyncCreatedCompanions(session);
            var pet = _areaCompanions?.Companions.FirstOrDefault(c => c.Entity == made.Entity);
            require(pet is { Template.Created: true }, $"join {join}: it is a companion of the group");
            var stands = chart.ToWorld(pet!.Grid.State.CommittedCell);
            var drawn = AreaMovingCommands()?.Where(c => c.Identity == pet.Key).ToArray();
            var shown = pet.Facing;
            if (join == 0 && System.Environment.GetEnvironmentVariable("ARC_AREA_CREATED_CRITTER_CAPTURE") is { Length: > 0 } prefix) await Capture(prefix, drawn ?? []);
            require(stands.X == cell.X && stands.Y == cell.Y && shown == facing, $"join {join}: it stands on {stands.X},{stands.Y} facing {shown}, it had walked to {cell} facing {facing}");
            require(drawn is [var body] && body.MapX == cell.X && body.MapY == cell.Y, $"join {join}: one moving command draws it there: {string.Join(";", drawn?.Select(c => $"{c.MapX},{c.MapY}") ?? [])}");
            require(session.LeaveParty(session.Version, made.Entity, new PartyLeave(true)).Disposition != GameSessionDisposition.Rejected, $"join {join}: the critter leaves the party");
            SyncCreatedCompanions(session);
            await settle();
        }
        GD.Print($"ARC-WORLD-6229 created-joiner PASS entity={made.Entity} made={made.Cell.X},{made.Cell.Y} joined={string.Join(";", free.Select(c => $"{c.X},{c.Y}"))}");

        // Drawn without the HUD and at once, with the bodies of the moment of the join.
        async Task Capture(string prefix, IReadOnlyList<AreaDrawCommand> bodies)
        {
            var hud = _hud?.Visible ?? false;
            if (_hud is not null) _hud.Visible = false;
            _camera!.ResetWorld(WorldAnchor, WorldViewport, 2);
            for (var i = 0; i < 3; i++) { _canvas!.SetAreaMovingBodies(bodies); await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw); }
            using var image = GetViewport().GetTexture().GetImage();
            if (_hud is not null) _hud.Visible = hud;
            require(image.SavePng($"{prefix}-join.png") == Error.Ok, "the join capture was saved");
        }
    }
}
