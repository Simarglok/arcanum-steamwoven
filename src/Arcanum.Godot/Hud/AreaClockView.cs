using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-1111: the clock window of the original's top strip (ledger GB8, GB9): a 128 × 30 window at (648, 5) filled black, the sky
/// slices of the last refresh (<see cref="AreaClockFace"/>: the day strip and the moon piece, each cut at its offset) and the needle at
/// (708, 6). The window is also the hit area of the clock button, so it takes the pointer. Frames are drawn at the art's own size from
/// the strip's own coordinates (the panel scales the whole strip).
/// </summary>
public partial class AreaClockView : Control
{
    private Texture2D? _strip, _moon, _needle;
    internal AreaClockFace? _face;

    /// <summary>The slices the last draw cut (empty without a face or the art), for the self-test.</summary>
    internal IReadOnlyList<AreaClockSlice> SlicesForSelfTest { get; private set; } = [];
    /// <summary>Whether the needle was drawn at the last draw.</summary>
    internal bool NeedleForSelfTest { get; private set; }

    internal readonly AreaKitFaceLayer _kitNeedle = new() { Name = "KitNeedle" };

    public override void _Ready()
    {
        Name = "Clock";
        MouseFilter = MouseFilterEnum.Stop;
        Position = new Vector2(AreaClockLayout.WindowX, AreaClockLayout.WindowY);
        Size = CustomMinimumSize = new Vector2(AreaClockLayout.WindowWidth, AreaClockLayout.WindowHeight);
        AddChild(_kitNeedle);
    }

    // The kit's day and night, sampled linear, drawn over the arts' own units; null: the arts' frames are drawn.
    internal (CanvasTexture Day, CanvasTexture Night)? _sky;

    /// <summary>Gives the view what to draw: the face (null: the window stays black), the three arts' textures and the kit's day and night, which stand for the first two (null: the arts themselves).</summary>
    public void Set(AreaClockFace? face, Texture2D? strip, Texture2D? moon, Texture2D? needle, (Texture2D Day, Texture2D Night)? sky = null)
    {
        if (_face == face && _strip == strip && _moon == moon && _needle == needle && _sky?.Day.DiffuseTexture == sky?.Day && _sky?.Night.DiffuseTexture == sky?.Night) return;
        _face = face; _strip = strip; _moon = moon; _needle = needle;
        static CanvasTexture Sampled(Texture2D texture) => new() { DiffuseTexture = texture, TextureFilter = TextureFilterEnum.Linear };
        _sky = sky is { } kit ? (Sampled(kit.Day), Sampled(kit.Night)) : null;
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(0, 0, AreaClockLayout.WindowWidth, AreaClockLayout.WindowHeight), Colors.Black);
        var slices = new List<AreaClockSlice>();
        if (_face is { } face && _strip is not null && _moon is not null)
        {
            foreach (var slice in face.Slices(_strip.GetWidth(), _moon.GetWidth()))
            {
                var art = slice.Piece == AreaClockPiece.Strip ? _strip : _moon;
                // The source rectangle is 30 rows high; the art has 29, so its last row stays black (the window is filled first).
                var rows = Math.Min(AreaClockLayout.WindowHeight, art.GetHeight());
                var (drawn, source) = ((Texture2D)art, new Rect2(slice.SourceX, 0, slice.Width, rows));
                if (_sky is { } sky)
                {
                    drawn = slice.Piece == AreaClockPiece.Strip ? sky.Day : sky.Night;
                    // Across and down apart: the kit's pictures have not one scale for both.
                    var size = ((CanvasTexture)drawn).DiffuseTexture.GetSize() / art.GetSize();
                    source = new Rect2(source.Position * size, source.Size * size);
                }
                DrawTextureRectRegion(drawn, new Rect2(slice.DestX - AreaClockLayout.WindowX, 0, slice.Width, rows), source);
                slices.Add(slice);
            }
        }
        SlicesForSelfTest = slices;
        NeedleForSelfTest = _face is not null && _needle is not null;
        var kit = new List<AreaKitFaceLayer.Item>();
        if (NeedleForSelfTest)
        {
            var at = new Rect2(AreaClockLayout.NeedleX - AreaClockLayout.WindowX, AreaClockLayout.NeedleY - AreaClockLayout.WindowY, _needle!.GetSize());
            if (AreaKitGauges.Item(AreaClockLayout.NeedleArt, at, this) is { } own) kit.Add(own);
            else DrawTexture(_needle, at.Position);
        }
        _kitNeedle.Show(kit);
    }
}
