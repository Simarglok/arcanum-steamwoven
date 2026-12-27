using Arcanum.Data.Area;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-RENDER-3179 native observation in map mode (ARC_AREA_MAP_SMOKE_ONLY=surround, a map that loads whole and has a neighbour sector without a file): the generated
// sectors around the map's own are drawn. The camera is stood on the first such tile past the middle of a side of an own sector; the pixels there must be terrain, not the
// viewer's empty background, while the map's own records (sectors, terrain, objects, step rules) hold nothing of that sector. SKIP on a map whose own files fill it.
public partial class ViewerToolsApp
{
    private async Task RunSurroundSmokeAsync(TerrainLoadResult result)
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-RENDER-3179 surround smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_SURROUND_SMOKE_FAILED");
        }
        var snapshot = result.Area!.Snapshot;
        if (snapshot.SurroundTerrain.Count == 0)
        {
            GD.Print($"ARC-RENDER-3179 native-smoke surround SKIP map={_readyMapName} (no generated sector next to the map's own) window={snapshot.Window is not null}");
            return;
        }
        var own = snapshot.Sectors.Select(s => s.Coordinate).ToHashSet();
        var around = snapshot.SurroundTerrain.ToDictionary(t => (t.WorldX, t.WorldY));
        Require(!around.Values.Any(t => own.Contains(new(t.WorldX / 64, t.WorldY / 64))), "a surrounding tile lies in a sector of the map");
        var edge = own.OrderBy(c => c.Packed).SelectMany(c => new[] { (c.OriginX + 64, c.OriginY + 32), (c.OriginX + 32, c.OriginY + 64), (c.OriginX - 1, c.OriginY + 32), (c.OriginX + 32, c.OriginY - 1) })
            .First(around.ContainsKey);
        var command = result.Area.Plan.Commands.Single(c => c.Visual == around[edge].Key);
        var at = new Vec2(command.Destination.X + command.Destination.Width / 2.0, command.Destination.Y + command.Destination.Height / 2.0);
        var kept = _camera!.State.Zoom;
        try
        {
            _camera.ResetWorld(at, WorldViewport, 1); _camera.HoldWorld();
            await RoofFrames(); await RoofFrames();
            Require(_canvas!.AreaVisibleCommands.Any(c => c.Visual == command.Visual), "the tile is not among the drawn commands");
            using var image = GetViewport().GetTexture().GetImage();
            var centre = _camera.Camera.Position; var zoom = _camera.Camera.Zoom.X;
            var x = (int)Math.Round((at.X - centre.X) * zoom + image.GetWidth() / 2.0); var y = (int)Math.Round((at.Y - centre.Y) * zoom + image.GetHeight() / 2.0);
            Require(x >= 8 && y >= 8 && x < image.GetWidth() - 8 && y < image.GetHeight() - 8, $"the tile is outside the view ({x},{y})");
            var background = RenderingServer.GetDefaultClearColor();
            var empty = 0;
            for (var dy = -4; dy <= 4; dy++) for (var dx = -8; dx <= 8; dx++) if (image.GetPixel(x + dx, y + dy).IsEqualApprox(background)) empty++;
            Require(empty == 0, $"{empty} of 153 pixels at the tile are the empty background");
            GD.Print("ARC-RENDER-3179 native-smoke surround PASS " + System.Text.Json.JsonSerializer.Serialize(new
            {
                Map = _readyMapName, OwnSectors = own.Count, SurroundSectors = snapshot.SurroundTerrain.Count / 4096, SurroundObjects = snapshot.SurroundObjects.Count,
                Tile = $"{edge.Item1},{edge.Item2}", Pixel = image.GetPixel(x, y).ToHtml(false),
            }));
        }
        finally { _camera.ResetWorld(WorldAnchor, WorldViewport, kept); }
    }
}
