using Arcanum.Data.Hd;
using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

// The copies of a pack frame made for the place it is drawn at: each texel is one device pixel and the frame does not move, where the ordinary copy starts between two pixels and is filtered a second time. (ARC-RENDER-3085)
public partial class HdInterfaceTexture
{
    // A texture drawn at more places than this (the slots of a bar) draws the least recently used of them the ordinary way.
    private const int PlacesKept = 16;

    private sealed class PlacedCopy(HdPack pack, double scale, int stepX, int stepY)
    {
        public readonly HdPack Pack = pack;
        public readonly double Scale = scale;
        public readonly int StepX = stepX, StepY = stepY;
        public long Used;
        public int WindowSize;
        public volatile bool Failed;
        // The controls at rest that want it: slots of a bar share one texture and often a place inside the pixel.
        public readonly List<Rid> Waiting = [];
        public (byte[] Rgba, int Width, int Height)? Made;
        public CanvasTexture? Canvas;
        public int Width, Height;
    }

    private List<PlacedCopy>? _placed;
    private CanvasTexture? _standIn;
    private PlacedCopy? _standsFor;
    // The last draw has such a copy, waits for one or moves; else the ordinary picture draws.
    private bool _atPlace;
    // The last draw was for a control that keeps what it shows; another one would lose a stand-in and turn white.
    private bool _mayStandIn;
    private readonly HashSet<Rid> _drawnBy = [];

    /// <summary>The bytes of the copies made for a place.</summary>
    internal long PlacedBytes => _placed?.Sum(copy => 4L * copy.Width * copy.Height) ?? 0;

    /// <summary>How many copies made for a place this texture draws from, and those not yet made. A self-test reads it.</summary>
    internal (int Ready, int Waiting) PlacedCount => (_placed?.Count(copy => copy.Canvas is not null) ?? 0, _placed?.Count(copy => copy.Canvas is null && !copy.Failed) ?? 0);

    private void DropPlaced() { _placed = null; _standIn = null; _standsFor = null; _atPlace = false; }

    /// <summary>Lets go the copies not drawn since the window got its present size.</summary>
    internal void DropPlacedOfEarlierSizes()
    {
        if (_placed is null) return;
        _placed.RemoveAll(copy => copy.WindowSize != HdFramePlaces.WindowSizes);
        if (_standsFor is { } stands && !_placed.Contains(stands)) (_standIn, _standsFor) = (null, null);
    }

    // The device rectangle in the control's units, the copy's pixels for it and the copy, when the part of the frame drawn to the rectangle lies at rest at a fractional scale and its copy is made; asks for the copy else.
    private (Rect2 Rect, Rect2 Source, CanvasTexture Copy)? Placed(Rid item, Rect2 rect, Rect2 part, bool transposed)
    {
        _mayStandIn = false;
        if (transposed || _premultipliedAlpha || ItemPicture || AreaFirst || _greyscale || _released || !InterfaceHd.Enabled || InterfaceHd.Pack is not { } pack || _frame?.Hd is not { } query
            || part.Size.X <= 0 || part.Size.Y <= 0) return null;
        ForPack(pack);
        var resting = HdFramePlaces.Resting(item);
        _mayStandIn = resting is not null || _standIn is not null && HdFramePlaces.Watches(item);
        if (resting is not { } device) return null; // moving: whatever draws now stays
        if (device.X.Y != 0 || device.Y.X != 0) { _atPlace = false; return null; }
        // The half-size picture has its exact level where its window's scale has one.
        if (HalfSize && ScaleSource is { } window && InterfaceHd.DirectScale(window(), pack.Scale) is { } claim && InterfaceHd.MipLevel(claim, pack.Scale) > 0) { _atPlace = false; return null; }
        double across = rect.Size.X * device.X.X / part.Size.X, down = rect.Size.Y * device.Y.Y / part.Size.Y, scale = Math.Round(across, 5);
        var whole = Math.Abs(scale - Math.Round(scale)) < 0.01;
        // A whole scale has its exact level already, unless the frame is drawn at another size than the one its window claims.
        if (Math.Abs(across - down) > 0.0005 || scale < 0.1 || scale >= pack.Scale - 0.001 || whole && (ScaleSource is not { } claimed || Math.Abs(claimed() - scale) < 0.01)) { _atPlace = false; return null; }
        var origin = device * rect.Position;
        double left = origin.X - part.Position.X * across, top = origin.Y - part.Position.Y * down;
        var (x, stepX) = Step(left);
        var (y, stepY) = Step(top);
        _atPlace = true;
        var now = (long)Engine.GetProcessFrames();
        // A plain loop: an area redraws at each move of a held item, and this must cost no memory.
        PlacedCopy? copy = null;
        if (_placed is not null) foreach (var known in _placed) if (ReferenceEquals(known.Pack, pack) && known.Scale == scale && known.StepX == stepX && known.StepY == stepY) { copy = known; break; }
        if (copy is null)
        {
            _atPlace = Ask(item, pack, query, scale, stepX, stepY, now);
            return null;
        }
        (copy.Used, copy.WindowSize) = (now, HdFramePlaces.WindowSizes);
        if (copy.Failed) _atPlace = false;
        if (copy.Failed) return null;
        if (copy.Canvas is not { } canvas)
        {
            if (!copy.Waiting.Contains(item)) copy.Waiting.Add(item);
            return null;
        }
        // The pixels are those of the exact place; only what they show is rounded to a step.
        var (fromX, toX) = InterfaceResample.PlacedPixels(left - x, part.Position.X, part.End.X, scale);
        var (fromY, toY) = InterfaceResample.PlacedPixels(top - y, part.Position.Y, part.End.Y, scale);
        (fromX, toX, fromY, toY) = (Math.Max(fromX, 0), Math.Min(toX, copy.Width), Math.Max(fromY, 0), Math.Min(toY, copy.Height));
        var size = new Vector2(Math.Max(0, toX - fromX), Math.Max(0, toY - fromY));
        return (new(new Vector2((x + fromX - device.Origin.X) / device.X.X, (y + fromY - device.Origin.Y) / device.Y.Y), size / device.Scale), new(new Vector2(fromX, fromY), size), canvas);
    }

    // The picture of an ordinary draw, kept for the control that shows it.
    private Texture2D Shown(Rid item, Texture2D drawn)
    {
        if (_drawnBy.Count > 64) _drawnBy.RemoveWhere(HdFramePlaces.Keeps);
        _drawnBy.Add(item);
        HdFramePlaces.Show(item, drawn);
        return drawn;
    }

    private static (int Pixel, int Step) Step(double at)
    {
        var steps = (long)Math.Round(at * InterfaceResample.PlaceSteps);
        var step = (int)((steps % InterfaceResample.PlaceSteps + InterfaceResample.PlaceSteps) % InterfaceResample.PlaceSteps);
        return ((int)((steps - step) / InterfaceResample.PlaceSteps), step);
    }

    private void AddPlaced(Rid item, (Rect2 Rect, Rect2 Source, CanvasTexture Copy) placed, Color modulate)
    {
        HdFramePlaces.Show(item, placed.Copy);
        if (placed.Source.Size.X > 0 && placed.Source.Size.Y > 0)
            RenderingServer.CanvasItemAddTextureRectRegion(item, placed.Rect, placed.Copy.GetRid(), placed.Source, modulate);
    }

    // False when no copy will come: the ordinary picture draws then, the mip chain included.
    private bool Ask(Rid item, HdPack pack, HdSpriteQuery query, double scale, int stepX, int stepY, long now)
    {
        var (width, height) = InterfaceResample.PixelSize(_frame.Width, _frame.Height, scale);
        if (_failed || !DirectFrameWarm.MakeRoom(4L * width * height)) return false;
        _placed ??= [];
        if (_placed.Count >= PlacesKept)
        {
            var oldest = _placed.MinBy(copy => copy.Used)!;
            if (oldest.Used == now) return false; // all of them are of this very draw
            _placed.Remove(oldest);
        }
        var copy = new PlacedCopy(pack, scale, stepX, stepY) { Used = now, WindowSize = HdFramePlaces.WindowSizes, Width = width, Height = height };
        copy.Waiting.Add(item);
        _placed.Add(copy);
        var frame = _frame;
        InterfaceHd.OnDirectWorker(() =>
        {
            try
            {
                if (pack.ResolveSprite(query, frame.Rgba) is not { Status: HdFrameStatus.Hd, Rgba: { } rgba } hd || hd.Width != frame.Width * pack.Scale || hd.Height != frame.Height * pack.Scale) { copy.Failed = true; return; }
                // Where the scale is a level of the mip chain the copy is that level, as everywhere else.
                var ratio = pack.Scale / scale;
                var level = ratio == Math.Floor(ratio) && System.Numerics.BitOperations.IsPow2((int)ratio) ? System.Numerics.BitOperations.Log2((uint)ratio) : 0;
                copy.Made = level > 0 && stepX == 0 && stepY == 0 && hd.Width % (int)ratio == 0 && hd.Height % (int)ratio == 0
                    ? (InterfaceHd.ChainLevel(rgba, hd.Width, hd.Height, level, false), hd.Width >> level, hd.Height >> level)
                    : InterfaceResample.ResamplePlaced(rgba, hd.Width, hd.Height, frame.Width, frame.Height, scale, stepX, stepY);
            }
            catch (Exception error)
            {
                copy.Failed = true;
                GD.PrintErr($"ARC-RENDER-3085 copy of {UiSourceArtNames.Of(frame)} for its place failed: {error.GetType().Name}");
            }
        }, () => Take(copy));
        return true;
    }

    private void Take(PlacedCopy copy)
    {
        if (_placed?.Contains(copy) != true || !ReferenceEquals(copy.Pack, InterfaceHd.Pack)) return;
        if (copy.Made is not { } made)
        {
            (copy.Failed, copy.Width, copy.Height) = (true, 0, 0);
            RedrawWaiting(copy);
            return;
        }
        copy.Made = null;
        (copy.Width, copy.Height) = (made.Width, made.Height);
        using HeldImage image = Image.CreateFromData(made.Width, made.Height, false, Image.Format.Rgba8, made.Rgba);
        var texture = ImageTexture.CreateFromImage(image);
        copy.Canvas = new CanvasTexture { DiffuseTexture = texture, TextureFilter = CanvasItem.TextureFilterEnum.Nearest };
        _standIn = new CanvasTexture { DiffuseTexture = texture, TextureFilter = CanvasItem.TextureFilterEnum.Linear };
        _standsFor = copy;
        // Copies of an earlier size of the window go once the new one draws; a frame drawn at two sizes used both lately.
        _placed.RemoveAll(old => old.Scale != copy.Scale && copy.Used - old.Used > 60);
        // The ordinary picture is needed only while the frame moves: the mip chain goes (not under a control that would lose it).
        if (_drawnBy.All(HdFramePlaces.Keeps)) { _hd = null; _hdCanvas = null; }
        RedrawWaiting(copy);
    }

    private static void RedrawWaiting(PlacedCopy copy)
    {
        foreach (var item in copy.Waiting) HdFramePlaces.Redraw(item);
        copy.Waiting.Clear();
    }

    // What draws when the chain is gone and the copy for the place is not there.
    private CanvasTexture? StandIn(HdPack pack)
    {
        if (!_atPlace || !_mayStandIn || _standIn is not { } copy || !ReferenceEquals(_hdFor, pack)) return null;
        _activeRatio = (float)_standsFor!.Scale;
        _activeScale = Math.Max(1, (int)MathF.Round(_activeRatio));
        return copy;
    }

    // The pixels of the copy that stands in for a part of the frame; null when something else draws.
    private Rect2? StandInPart(Texture2D? drawn, Rect2 part) => _standsFor is { } copy && drawn is not null && ReferenceEquals(drawn, _standIn)
        ? new(part.Position * (float)copy.Scale + new Vector2(copy.StepX, copy.StepY) / InterfaceResample.PlaceSteps, part.Size * (float)copy.Scale) : null;
}
