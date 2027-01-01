using Arcanum.Presentation.Pad;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>The parts of the kit as a box of the engine: any control is dressed with it in place of a flat one, and its place, focus and presses stay as they are. (ARC-UI-6420)</summary>
public sealed partial class LauncherPartBox : StyleBox
{
    private readonly LauncherParts? _parts;
    private readonly IReadOnlyList<PadLaid> _laid = [];
    private readonly LauncherPartSize _size;
    private readonly double _unit;
    private readonly float _device = 1;

    public LauncherPartBox() { }

    /// <param name="unit">The pixels of the screen for one unit of a part.</param>
    /// <param name="device">The pixels of the screen for one of the canvas, which the engine may stretch to the window.</param>
    internal LauncherPartBox(LauncherParts parts, IReadOnlyList<PadLaid> laid, LauncherPartSize size, double unit, float device) => (_parts, _laid, _size, _unit, _device) = (parts, laid, size, unit, device);

    /// <summary>The names of the parts, from the lowest up.</summary>
    internal IEnumerable<string> Names => _laid.Select(laid => laid.Part.Name);

    public override void _Draw(Rid toCanvasItem, Rect2 rect)
    {
        foreach (var (part, inset) in _laid)
        {
            if (_parts?.Texture(part.Name, _size) is not { } texture) continue;
            double At(double canvas) => Math.Round(canvas * _device);
            var by = Math.Round(inset * _unit);
            var (left, top) = (At(rect.Position.X) + by, At(rect.Position.Y) + by);
            var place = new PadBox(left, top, At(rect.End.X) - by - left, At(rect.End.Y) - by - top);
            if (place.Width <= 0 || place.Height <= 0) continue;
            foreach (var (from, to) in PadPartPieces.Lay(part, place, _unit, texture.GetWidth(), texture.GetHeight()))
                RenderingServer.CanvasItemAddTextureRectRegion(toCanvasItem, new((float)to.X / _device, (float)to.Y / _device, (float)to.Width / _device, (float)to.Height / _device), texture.GetRid(),
                    new((float)from.X, (float)from.Y, (float)from.Width, (float)from.Height), clipUV: true);
        }
    }
}
