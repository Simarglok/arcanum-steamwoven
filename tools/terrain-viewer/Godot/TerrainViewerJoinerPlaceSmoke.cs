using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // Native observation of ARC-WORLD-5873 (the follow smoke of the transfer and follower-home stages): an NPC with a dialog that the AI host stood off its map data's cell, turned by its greeting, joins while the conversation is open and
    // stands in the companion group, and is drawn, on that cell in that facing (the join 0x45DE90 writes neither). It leaves again, so the follow smoke's own join comes after it as a former companion's: it stands there still.
    // Each look brings the companion into the view first (ARC-DEV-6265): placing the hero moves no camera, and in the town window it was left more than a thousand pixels away.
    // ARC_JOINER_PLACE_CAPTURE (a path prefix) saves views; they stay local.
    private async Task CheckJoinerPlaceSmokeAsync(AreaMapRuntime map, AreaCompanionTemplate template, Action<bool, string> require)
    {
        var (aiBefore, hudWas, entity) = (_aiForSmoke, _hud?.Visible ?? false, template.Entity);
        var capture = System.Environment.GetEnvironmentVariable("ARC_JOINER_PLACE_CAPTURE");
        CellCoord World(CellCoord cell) { var at = map.Chart.ToWorld(cell); return new(checked((int)at.X), checked((int)at.Y)); }
        (CellCoord Cell, NeighborDirection Facing)? Stands() => _areaCompanions?.Companions.SingleOrDefault(c => c.Entity == entity) is { } companion
            ? (World(companion.Grid.State.CommittedCell), companion.Facing) : null;
        // For the line of a failed look: where the body is drawn and what the view holds.
        string Drawn()
        {
            var body = AreaMovingCommands()?.FirstOrDefault(c => c.Identity == template.Key);
            var view = _canvas!.GetGlobalTransformWithCanvas().AffineInverse() * GetViewport().GetVisibleRect();
            return $"body {(body is null ? "none" : $"on {body.MapX},{body.MapY} at {body.Destination}")}, view {view} with {_canvas.AreaVisibleCommands.Count} commands, "
                + $"the body among them {_canvas.AreaVisibleCommands.Any(c => c.Identity == template.Key)}, hero at {WorldAnchor}, map data {template.HomeWorld}";
        }
        async Task Show(string name, IReadOnlyList<AreaDrawCommand>? bodies)
        {
            var at = template.Commands.Single(c => c.Identity == template.Key).Destination;
            _camera!.ResetWorld(new GamepadLab.Core.Vec2(at.X + at.Width / 2d, at.Y + at.Height / 2d), WorldViewport, 2);
            if (capture is { Length: > 0 } && _hud is not null) _hud.Visible = false;
            // The moved view publishes the world's own bodies again; the asked ones are set over them.
            for (var i = 0; i < 3; i++) { _canvas!.SetAreaMovingBodies(bodies); await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw); }
            if (capture is not { Length: > 0 }) return;
            using var image = GetViewport().GetTexture().GetImage();
            if (_hud is not null) _hud.Visible = hudWas;
            require(image is not null && image.SavePng($"{capture}-{name}.png") == Error.Ok, "the view was not saved: " + name);
        }
        var testTime = _worldTestTime;
        try
        {
            // The place a walk of the AI host would have recorded, a free cell beside its map data's, with the hero two cells off on a side its map data does not face: the greeting turns it there.
            bool Free(CellCoord c) => map.Chart.Contains(c) && map.Steps.IsAdmitted(map.Chart.ToWorld(c));
            static CellCoord Next(CellCoord c, NeighborDirection d) => Arcanum.Simulation.Navigation.RoutePlanner.Neighbor(c, d);
            var sides = Enum.GetValues<NeighborDirection>();
            var (stood, hero) = sides.Select(d => Next(template.HomeOrigin, d)).Where(Free)
                .SelectMany(c => sides.Where(d => d != template.MapFacing).Select(d => (Stood: c, Hero: Next(Next(c, d), d)))).First(p => Free(p.Hero) && p.Hero != template.HomeOrigin);
            var walked = World(stood);
            AreaSmokePlace(map, hero);
            var away = (NeighborDirection)(((int)template.MapFacing + 4) % 8);
            var session = _areaSession!;
            require(session.RecordNpcPlace(session.Version, new(CurrentAreaMap), entity, walked, away).Failure == GameSessionFailure.None, "the walked place is recorded");
            RetireAiHost(); _aiHostStamp = null; _aiForSmoke = true;
            var built = AreaAiHostNow();
            require(built?.Tile(entity) == walked, $"the AI host stands it where it walked to, {walked}: host {built is not null}, tile {built?.Tile(entity)}, {built?.TraceOf(entity)?.Step}, hero {session.QueryActor().Cell}");
            BeginConversation(template.Speaker);
            AreaSmokeFramesUntilConversation(); require(ConversationOpen, "a conversation with the walked NPC opened: " + _conversationNotice);
            var host = AreaAiHostNow()!;
            require(host.Tile(entity) is { } && host.FacingOf(entity) is { }, "the host has its cell and facing");
            var (cell, facing) = (host.Tile(entity)!.Value, host.FacingOf(entity)!.Value);
            require(cell != template.HomeWorld && facing != template.MapFacing, $"it stands off its map data's cell and facing: {cell} {facing}");
            await Show("talking", AreaMovingCommands());
            var joined = session.ForceJoinParty(session.Version, entity);
            require(joined.Disposition != GameSessionDisposition.Rejected, "joined: " + joined.Failure);
            for (var close = 0; close < 4 && ConversationOpen; close++) _conversationPanel!._leave.EmitSignal(BaseButton.SignalName.Pressed);
            require(!ConversationOpen, "the conversation closed");
            require(Stands() == (cell, facing), $"it joined on {cell} facing {facing}: it stands {Stands()}, its map data {template.HomeWorld} {template.MapFacing}");
            require(session.QueryNpcPlace(entity) is null, "the walked place was used up by the join");
            await Show("before", [.. template.Commands]);
            await Show("after", AreaMovingCommands());
            require(_canvas!.AreaVisibleCommands.Any(c => c.Identity == template.Key && c.MapX == cell.X && c.MapY == cell.Y) || _canvas.AreaRoofCovers(template.Key), $"it is drawn on {cell}: {Drawn()}");
            require(session.LeaveParty(session.Version, entity, new PartyLeave(Force: true)).Disposition == GameSessionDisposition.Changed && RecordAreaCompanions("smoke"), "it left again");
            BindAreaCompanions();
            require(Stands() == (cell, facing), "a former companion stands where it left");
            GD.Print($"ARC-WORLD-5873 native-smoke joiner-place PASS entity={entity} map={CurrentAreaMap} cell={cell.X},{cell.Y} facing={(int)facing} mapCell={template.HomeWorld.X},{template.HomeWorld.Y} mapFacing={(int)template.MapFacing}");
        }
        finally
        {
            if (_hud is not null) _hud.Visible = hudWas;
            _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
            _aiForSmoke = aiBefore; RetireAiHost(); _aiHostStamp = null; RestoreWorldTestTime(testTime);
        }
    }
}
