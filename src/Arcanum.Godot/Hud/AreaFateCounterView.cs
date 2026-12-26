using Arcanum.Presentation.Hud;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-4193: the top bar's fate point counter (slot 2 of 0x5C63F8, rectangle (190, 17, 24 × 12), written by 0x54AD00 from 0x551160 and 0x54A220): the hero's
/// fate points as two zero-padded digits, "00" at zero, drawn as an <see cref="AreaBarNumber"/> (black fill, bar font art 171). Draws only; the host sets the text.
/// </summary>
public partial class AreaFateCounterView : Control
{
    internal AreaBarNumber _number = null!;

    public override void _Ready()
    {
        Name = "FateCounter";
        MouseFilter = MouseFilterEnum.Ignore;
        var slot = BarCounterRules.FateCounterRect;
        _number = new AreaBarNumber { Name = "FateCounterNumber", MouseFilter = MouseFilterEnum.Ignore, Position = new Vector2(slot.X, slot.Y), Size = new Vector2(slot.Width, slot.Height) };
        AddChild(_number);
    }

    public void Bind(string text, AreaArtFontFace? font)
    {
        _number.Face = font;
        _number.Text = text;
    }

    internal string TextForSelfTest() => _number.Text;
    internal Rect2 RectForSelfTest() => new(_number.Position, _number.Size);
}
