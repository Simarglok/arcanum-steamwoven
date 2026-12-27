using Arcanum.Presentation.Hud;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// A follower portrait's frame from the kit: the metal of the part in pieces, the black line round the portrait and the two black bar slots, each on whole device pixels (<see cref="FollowerFramePixels"/>). It stands at the entry's
/// origin, which Godot rounds to a whole device pixel, and is sampled linearly. (ARC-UI-5940)
/// </summary>
internal sealed partial class AreaKitFollowerFrame : Control
{
    private Texture2D? _texture;
    private FollowerFramePixels? _pixels;
    private float _scale = 1f;

    internal AreaKitFollowerFrame()
    {
        Name = "KitFrame";
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.Linear;
        Visible = false;
    }

    /// <summary>The kit draws the frame now.</summary>
    internal bool Shown => Visible;

    /// <summary>The picture and the places drawn, null while the art stands.</summary>
    internal (Texture2D Texture, FollowerFramePixels Pixels)? Drawn => _texture is { } texture && _pixels is { } pixels ? (texture, pixels) : null;

    /// <summary>Shows <paramref name="texture"/> by <paramref name="pixels"/>, <paramref name="scale"/> device pixels being a unit of this control; null hides the frame.</summary>
    internal void Set(Texture2D? texture, FollowerFramePixels? pixels, float scale)
    {
        (_texture, _pixels, _scale) = (texture, pixels, scale);
        Visible = Drawn is not null;
        QueueRedraw();
    }

    /// <summary>A box of device pixels in the units of a control of <paramref name="scale"/> device pixels a unit.</summary>
    internal static Rect2 Units(FollowerFrameBox box, float scale) => new(box.Left / scale, box.Top / scale, box.Width / scale, box.Height / scale);

    public override void _Draw()
    {
        if (Drawn is not var (texture, pixels)) return;
        foreach (var piece in pixels.Metal(texture.GetWidth(), texture.GetHeight()))
            DrawTextureRectRegion(texture, Units(piece.Place, _scale), new Rect2((float)piece.Left, (float)piece.Top, (float)(piece.Right - piece.Left), (float)(piece.Bottom - piece.Top)), clipUV: true);
        foreach (var box in pixels.RingStrips.Append(pixels.HealthSlot).Append(pixels.FatigueSlot)) DrawRect(Units(box, _scale), Colors.Black);
        if (AreaSourceProbe.On) AreaSourceProbe.Texture(this, Units(pixels.Frame, _scale), texture);
    }
}
