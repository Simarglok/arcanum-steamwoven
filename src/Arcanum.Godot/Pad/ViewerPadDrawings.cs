using Arcanum.Presentation.Pad;
using Arcanum.Presentation.Steamwoven;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>The drawing of the schematic in focus, made by a worker for the pixels it is shown in (<see cref="PadDrawing"/>): from the ink of the HD kit where it has the record, else from the game's own picture.</summary>
/// <param name="art">The picture of a record of the original's window by its number; null until it is read.</param>
internal sealed class ViewerPadDrawings(Func<int, Texture2D?> art)
{
    private (string Name, int Width, int Height, object From)? _for;
    private Task<byte[]>? _work;
    private Texture2D? _made;

    /// <summary>Null for the name of another picture, and while it is made.</summary>
    public Texture2D? Picture(string name, double scale)
    {
        if (PadArt.ReadDrawing(name) is not var (number, width, height)) return null;
        var kit = AreaKitFixtures.Record(number)?.Texture;
        var (own, bare) = kit is null ? (art(number) as HdInterfaceTexture, art(SchematicRecordInk.BareSheetArt) as HdInterfaceTexture) : (null, null);
        if ((kit ?? own?.DrawnSource()) is not { } from) return null;
        var asked = (name, Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)), from);
        if (_for != asked)
        {
            // One at a time: who runs down the list gets the drawing he stops at.
            if (_work is { IsCompleted: false }) return null;
            if ((kit is not null ? ViewerPadSheetPictures.PixelsOf(kit) : own!.DrawnPixels()) is not var (rgba, wide, high)) return null;
            var (original, sheet) = (own?.FrameForBoard, bare?.FrameForBoard);
            (_for, _made) = (asked, null);
            _work = Task.Run(() => PadDrawing.Compose(asked.Item2, asked.Item3, scale, kit is not null ? rgba : original is null || sheet is null ? null : SchematicRecordInk.Of(rgba, wide, high, original.Rgba, sheet.Rgba), wide, high));
        }
        if (_work is not { IsCompletedSuccessfully: true } done) return _made;
        using HeldImage image = Image.CreateFromData(asked.Item2, asked.Item3, false, Image.Format.Rgba8, done.Result);
        (_made, _work) = (ImageTexture.CreateFromImage(image), null);
        return _made;
    }
}
