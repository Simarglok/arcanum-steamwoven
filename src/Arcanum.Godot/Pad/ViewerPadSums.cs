using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>The signs of money and ammunition for the pad's canvas: the pictures the window that asks how many has for them.</summary>
internal sealed class ViewerPadSums
{
    private readonly Dictionary<int, Texture2D?> _signs = [];
    private AreaItemIcons? _icons;

    /// <param name="ammo">The kind of ammunition; −1: gold.</param>
    public Texture2D? Of(AreaItemIcons? icons, int ammo)
    {
        if (!ReferenceEquals(_icons, icons)) { _icons = icons; _signs.Clear(); }
        if (icons is null || QuantityPaneRules.IconArtId(ammo < 0, ammo) is not { } art) return null;
        if (!_signs.TryGetValue(ammo, out var sign)) _signs[ammo] = sign = icons.PaperFrame(art).Frame is { } frame ? ItemPictures.Texture(frame) : null;
        return sign;
    }
}
