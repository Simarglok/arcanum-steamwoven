using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// The kit's face of one stone button under the followers' portraits (show and hide, scroll up and down), over the button's own art and in its rectangle: the pressed face while the button is held down under the pointer, the idle one
/// else (the arts have no hover frame). It takes no input. (ARC-UI-5960)
/// </summary>
internal sealed partial class AreaKitFollowerButton : Control
{
    private readonly Button _button;
    private readonly TextureRect _picture;
    private readonly int _art;

    internal AreaKitFollowerButton(Button button, TextureRect picture, int art)
    {
        Name = "KitFace";
        (_button, _picture, _art) = (button, picture, art);
        Size = picture.Size;
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.Linear;
        Visible = false;
        button.Draw += QueueRedraw;
    }

    /// <summary>The face drawn now, null while the button's own art stands.</summary>
    internal Texture2D? Face => Visible ? Held() : null;

    private Texture2D? Held() => AreaKitFlatFaces.Face(_art, _button.GetDrawMode() is BaseButton.DrawMode.Pressed or BaseButton.DrawMode.HoverPressed ? 1 : 0, GetViewportRect().Size);

    /// <summary>Shows the kit's face, or the button's own art without the part, with the HD option off or without the game's art.</summary>
    internal void Lay()
    {
        Visible = _picture.Texture is not null && Held() is not null;
        _picture.Visible = !Visible;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (Held() is not { } face) return;
        var rect = new Rect2(Vector2.Zero, Size);
        DrawTextureRect(face, rect, false);
        if (AreaSourceProbe.On) AreaSourceProbe.Texture(this, rect, face);
    }
}
