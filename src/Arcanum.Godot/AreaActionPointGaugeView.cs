using Arcanum.Presentation.Hud;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-3928: the hidden-interface action-point gauge drawn (<see cref="ActionPointGaugeRules"/>) in the original's 800 × 600
/// coordinates: black and the striped bands, nothing on the colour-key ring. It takes the pointer over the pixels it draws only (the
/// original's window hit test skips colour-key pixels); it has no click or hover action of its own.
/// </summary>
public partial class AreaActionPointGaugeView : Control
{
    private ActionPointGaugePixel[]? _pixels;

    internal ActionPointGaugePixel[]? PixelsForSelfTest => _pixels;

    public override void _Ready() => Size = new Vector2(ActionPointGaugeRules.Width, ActionPointGaugeRules.Height);

    public void Set(ActionPointGaugePixel[] pixels)
    {
        _pixels = pixels;
        QueueRedraw();
    }

    public override bool _HasPoint(Vector2 point)
    {
        int x = (int)MathF.Floor(point.X), y = (int)MathF.Floor(point.Y);
        return _pixels is { } pixels && x is >= 0 and < ActionPointGaugeRules.Width && y is >= 0 and < ActionPointGaugeRules.Height
            && pixels[y * ActionPointGaugeRules.Width + x] != ActionPointGaugePixel.Clear;
    }

    public override void _Draw()
    {
        if (_pixels is not { } pixels) return;
        // Row runs of one colour.
        for (var y = 0; y < ActionPointGaugeRules.Height; y++)
            for (int x = 0, end; x < ActionPointGaugeRules.Width; x = end)
            {
                var pixel = pixels[y * ActionPointGaugeRules.Width + x];
                for (end = x + 1; end < ActionPointGaugeRules.Width && pixels[y * ActionPointGaugeRules.Width + end] == pixel; end++) { }
                if (pixel != ActionPointGaugePixel.Clear) DrawRect(new Rect2(x, y, end - x, 1), ColourOf(pixel));
            }
    }

    internal static Color ColourOf(ActionPointGaugePixel pixel) => pixel switch
    {
        ActionPointGaugePixel.Left => Color.Color8(0, 255, 0),
        ActionPointGaugePixel.Cost => Color.Color8(255, 128, 0),
        ActionPointGaugePixel.Shortfall => Color.Color8(255, 0, 0),
        _ => Colors.Black,
    };
}
