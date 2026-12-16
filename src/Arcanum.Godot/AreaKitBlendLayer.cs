using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-4230 (TRD "Schematic record constructor"): a layer of the schematic window, a child that draws behind the window's own draw (so the page arrows, tabs, component slots and texts lie over it), laying a kit picture with a blend mode of its
/// own, which a single <c>_Draw</c> cannot (one material per canvas item): <see cref="CanvasItemMaterial.BlendModeEnum.Mix"/> for the paper, <see cref="CanvasItemMaterial.BlendModeEnum.Mul"/> for the record's ink (<c>result = below * ink</c> per channel, the master being opaque with white for no darkening, owner decision 2026-12-09) and
/// <see cref="CanvasItemMaterial.BlendModeEnum.Sub"/> for the ruling (<c>result = max(0, below - rgb * alpha)</c>, rgb the levels taken away, alpha the coverage). Sampled linearly: the masters are about 3.6 texels to the unit.
/// </summary>
internal sealed partial class AreaKitBlendLayer : Control
{
    /// <summary>One picture to lay: the kit part it is, its texture, where it goes (view units) and the part of the texture it shows (texel rectangle; none: the whole).</summary>
    internal readonly record struct Piece(string Part, Texture2D Texture, Rect2 Rect, Rect2? Region = null);

    private Piece[] _pieces = [];

    internal AreaKitBlendLayer(string name, CanvasItemMaterial.BlendModeEnum mode)
    {
        Name = name;
        MouseFilter = MouseFilterEnum.Ignore;
        ShowBehindParent = true;
        TextureFilter = TextureFilterEnum.Linear;
        Material = new CanvasItemMaterial { BlendMode = mode };
    }

    /// <summary>What the layer lays now, in order, for the self-test.</summary>
    internal IReadOnlyList<Piece> ShownForSelfTest => _pieces;

    /// <summary>The blend mode of the layer.</summary>
    internal CanvasItemMaterial.BlendModeEnum Mode => ((CanvasItemMaterial)Material!).BlendMode;

    /// <summary>Shows exactly <paramref name="pieces"/> (none: the layer draws nothing).</summary>
    internal void Show(IReadOnlyList<Piece> pieces)
    {
        if (_pieces.SequenceEqual(pieces)) return;
        _pieces = [.. pieces];
        QueueRedraw();
    }

    public override void _Draw()
    {
        foreach (var piece in _pieces)
        {
            if (piece.Region is { } region) DrawTextureRectRegion(piece.Texture, piece.Rect, region);
            else DrawTextureRect(piece.Texture, piece.Rect, false);
            if (AreaSourceProbe.On) AreaSourceProbe.Kit(this, piece.Rect, piece.Part);
        }
    }
}
