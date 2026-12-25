using Arcanum.Presentation;
using Arcanum.Presentation.Steamwoven;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-1365: the experience progress strip of the bottom interface strip, under the hot-key bar (ledger GB13, GB14): the pieces
/// <see cref="AreaExperienceStripLayout.Pieces"/> picks for the hero's progress toward the next level, each drawn from its own interface
/// art at the table's place in the strip's own coordinates (the panel scales the whole strip), the last row cut to its percent of the
/// art's width. The strip's art under it is the original's empty track, so nothing is repainted first. The view takes no pointer.
/// </summary>
public partial class AreaExperienceStripView : Control
{
    private IReadOnlyDictionary<int, Texture2D[]> _art = new Dictionary<int, Texture2D[]>();
    private int? _progress;

    private Transform2D _drawnDevice;
    private IReadOnlyDictionary<int, (Texture2D Texture, SteamwovenKitDraw Draw)>? _kit;

    /// <summary>ARC-UI-5805: the kit's lit sections by art number while the kit's strip lies under the view (null: the whole pieces are drawn from their own arts).</summary>
    internal IReadOnlyDictionary<int, (Texture2D Texture, SteamwovenKitDraw Draw)>? Kit
    {
        get => _kit;
        set
        {
            if (_kit is null && value is null) return;
            _kit = value;
            // As the kit's strip: the baked pixels are the device pixels, or the parts are scaled smoothly.
            TextureFilter = value is null ? TextureFilterEnum.ParentNode : value.Values.All(item => item.Draw.Exact) ? TextureFilterEnum.Nearest : TextureFilterEnum.Linear;
            QueueRedraw();
        }
    }

    /// <summary>The pieces the last draw put on the strip, with the width each one was cut to, for the self-test.</summary>
    internal IReadOnlyList<(AreaExperiencePiece Piece, int Width)> DrawnForSelfTest { get; private set; } = [];

    /// <summary>ARC-UI-3060: how many rectangles the last draw made by code for the remainder piece (art 772, under the HD option) instead of the art's pixels.</summary>
    internal int CodeRectsForSelfTest { get; private set; }

    public override void _Ready()
    {
        Name = "ExperienceStrip";
        MouseFilter = MouseFilterEnum.Ignore;
        Position = Vector2.Zero;
        Size = CustomMinimumSize = new Vector2(AreaGameBarLayout.ScreenWidth, AreaGameBarLayout.BottomHeight);
        // ARC-UI-3060: the code-drawn remainder piece follows the HD option and the device scale.
        SetNotifyTransform(true);
    }

    public override void _EnterTree()
    {
        InterfaceHd.Changed += QueueRedraw;
        GetViewport().SizeChanged += QueueRedraw; // the stretch (a window resize) moves the device pixel grid without moving the strip's own transform
    }

    public override void _ExitTree()
    {
        InterfaceHd.Changed -= QueueRedraw;
        if (GetViewport() is { } viewport) viewport.SizeChanged -= QueueRedraw;
    }

    public override void _Notification(int what)
    {
        if (what == NotificationTransformChanged && AreaThinBarDraw.Active && IsInsideTree() && AreaThinBarDraw.Device(this) != _drawnDevice) QueueRedraw();
    }

    /// <summary>Gives the view the hero's progress in thousandths (null: nothing drawn) and the arts' frames by number.</summary>
    public void Set(int? progress, IReadOnlyDictionary<int, Texture2D[]> art)
    {
        if (_progress == progress && ReferenceEquals(_art, art)) return;
        _progress = progress; _art = art;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var drawn = new List<(AreaExperiencePiece, int)>();
        CodeRectsForSelfTest = 0;
        foreach (var piece in AreaExperienceStripLayout.Pieces(_progress))
        {
            if (!_art.TryGetValue(piece.Art, out var frames) || frames.Length == 0) continue;
            var texture = frames[0];
            var width = piece.WidthPercent >= 100 ? texture.GetWidth() : AreaExperienceStripLayout.CutWidth(texture.GetWidth(), piece.WidthPercent);
            if (width <= 0) continue;
            // ARC-UI-3060: the pack has no frame for art 772 (372 × 3), so under the HD option the remainder piece is a fill by value at the same rectangle.
            if (piece.Art == AreaThinBarCode.ExperienceArt && AreaThinBarDraw.Active)
            {
                _drawnDevice = AreaThinBarDraw.Device(this);
                CodeRectsForSelfTest += AreaThinBarDraw.Draw(this, piece.Art, piece.X, piece.Y, width);
                drawn.Add((piece, width));
                continue;
            }
            // ARC-UI-5805: over the kit's strip a lit section is the kit's clear layer, at the device rectangle the composer gives it.
            if (_kit is not null && _kit.TryGetValue(piece.Art, out var lit))
            {
                DrawSetTransformMatrix(GetGlobalTransformWithCanvas().AffineInverse());
                var rect = Rect(lit.Draw.Rect);
                if (AreaSourceProbe.On) AreaSourceProbe.Kit(this, rect, lit.Draw.PartId);
                DrawTextureRect(lit.Texture, rect, false);
                DrawSetTransformMatrix(Transform2D.Identity);
                drawn.Add((piece, width));
                continue;
            }
            // ARC-UI-5805: the pack's frames of the sections have a grey line along their edges; it stays off the strip.
            if (piece.WidthPercent >= 100 && texture is HdInterfaceTexture { DrawsPack: true })
            {
                _drawnDevice = AreaThinBarDraw.Device(this);
                var region = AreaExperienceStripLayout.PackRegion(width, texture.GetHeight(), _drawnDevice.Scale.X);
                DrawTextureRectRegion(texture, new Rect2(piece.X + region.X, piece.Y + region.Y, region.Width, region.Height), new Rect2(region.X, region.Y, region.Width, region.Height));
                // The light runs on over the edges left out, one device row at a time, on the strip's own art.
                var row = 1 / _drawnDevice.Scale.Y;
                for (var y = region.Y; y < texture.GetHeight() - row / 2; y += row)
                {
                    var light = new Color(Color.Color8(AreaExperienceStripLayout.EdgeLightRgb >> 16, AreaExperienceStripLayout.EdgeLightRgb >> 8 & 0xFF, AreaExperienceStripLayout.EdgeLightRgb & 0xFF), AreaExperienceStripLayout.EdgeLight(y + row / 2));
                    DrawRect(new Rect2(piece.X, piece.Y + y, region.X, row), light);
                    DrawRect(new Rect2(piece.X + width - region.X, piece.Y + y, region.X, row), light);
                }
                drawn.Add((piece, width));
                continue;
            }
            DrawTextureRectRegion(texture, new Rect2(piece.X, piece.Y, width, texture.GetHeight()), new Rect2(0, 0, width, texture.GetHeight()));
            drawn.Add((piece, width));
        }
        DrawnForSelfTest = drawn;
    }

    private static Rect2 Rect(PixelRect rect) => new(rect.X, rect.Y, rect.Width, rect.Height);
}
