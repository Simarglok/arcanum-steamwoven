using Arcanum.Data.Area;
using Arcanum.Presentation.Pad;
using Arcanum.Session.Launcher;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// The marks of a fight in the running game: it knows the bodies of the world by the names of the picture, puts the nodes of the marks among them, and makes the two pictures a plate may hold. What is drawn is <see cref="PadFightDrawer"/>'s.
/// </summary>
internal sealed class ViewerFightMarks(IViewerPadWorldPort game, Func<FightMarksChoice> choice, ViewerPadWorld world) : IPadFightScene
{
    private const string Portrait = "fight portrait";
    // Pixels of the small picture for a unit of the table; the plate is drawn at one and a half to three.
    private const int Finer = 3;

    private readonly Dictionary<string, AreaObjectKey> _named = [];
    private readonly Dictionary<(AreaFrameKey Frame, Vector2 Size, bool FlipX, bool FlipY), PadFightFigure?> _figures = [];
    private readonly Dictionary<string, ImageTexture> _blades = [];
    private TerrainCanvas? _canvas;
    private AreaObjectKey? _shown;
    private (AreaObjectKey Of, string Theme, double Open, double Change)? _painted;
    private (AreaObjectKey Of, byte[] Pixels, int Width, int Height, bool FlipX, bool FlipY, Rect2 Box)? _sitter;
    private ImageTexture? _portrait;

    internal PadFightDrawer? Drawer { get; private set; }
    /// <summary>A test draws by hand, and the frames between its pictures change nothing.</summary>
    internal bool HeldForSelfTest { get; set; }
    /// <summary>What lies among the bodies; the marks of the ground are the canvas's own (<see cref="TerrainCanvas.GroundMarks"/>).</summary>
    internal IEnumerable<Node2D> Nodes => Drawer?.Bodies.All ?? [];

    /// <summary>What the picture of a turn calls an object.</summary>
    internal string NameOf(AreaObjectKey key)
    {
        foreach (var (name, other) in _named) if (other == key) return name;
        if (_named.Count >= 64) _named.Clear();
        var made = $"{key.Kind} {key.Sector} {key.SourceIndex} {key.ObjectIdSha256}";
        _named[made] = key;
        return made;
    }

    /// <summary>Draws them, each frame that the pad's own picture stands there; else they are gone at once.</summary>
    /// <param name="picture">Null while there is nothing to show, and what was shown fades.</param>
    internal void Show(PadFightPicture? picture, bool shows, PadBladeSide blade, double now)
    {
        if (HeldForSelfTest) return;
        if (!shows || game.WorldCanvas is not { } canvas) { Drawer?.Clear(); return; }
        if (Drawer is null || !ReferenceEquals(canvas, _canvas))
        {
            if (picture is null) return;
            (_canvas, canvas.GroundMarks) = (canvas, Drawer = new());
            // The canvas frees them with itself, as it does the marks of the ground.
            foreach (var node in Drawer.Bodies.All) canvas.AddChild(node);
            canvas.BodiesDrawn = () => Drawer?.Follow(ViewerPadWorld.Middle);
        }
        Drawer.Show(picture, choice(), PadKitFiles.Theme, ViewerPadWorld.Middle, now * 1000, this, blade);
    }

    /// <summary>The target fell: its mark is gone in this frame.</summary>
    internal void DropTarget() => Drawer?.DropTarget();

    /// <summary>Nothing is shown from now on, and no body is held.</summary>
    internal void Clear()
    {
        Drawer?.Clear();
        _named.Clear(); _figures.Clear();
        (_shown, _painted, _sitter) = (null, null, null);
    }

    /// <summary>The target of a plate as the marks show it: without a ring, and with the picture or the blade its style puts at the plate.</summary>
    /// <param name="at">Its cell in the chart.</param>
    /// <param name="foe">It has the style of the target; else it is helped.</param>
    /// <param name="aside">A spell is aimed at it, and the style of the target steps back.</param>
    internal PadWorldTarget Dress(PadWorldTarget target, AreaObjectKey key, CellCoord at, CellCoord hero, bool foe = true, bool aside = false)
    {
        var body = BodyOf(key);
        // Nothing draws it now: a foe has the blade at its place, another one the ring.
        if (body is null && (!foe || aside)) return target;
        var (foot, figure) = (body?.Foot ?? ViewerPadWorld.Middle(at), body?.Figure);
        var (style, _) = PadFightTargets.Drawn(choice()[FightMark.Target], figure);
        target = target with { Marked = true };
        if (style == PadFightTargets.Burnt && foe && body is { Figure: { } shape })
        {
            var lies = PadFightTargets.ShadowBox(PadFightTable.Standard, shape, shape.Low && Crowded(body));
            return target with { Shadow = world.SeenBox(new(foot + new Vector2((float)lies.X, (float)lies.Y), new((float)lies.Width, (float)lies.Height))) };
        }
        if (style == PadFightTargets.Tintype && key != TerrainCanvas.ActorSentinel) { _shown = key; return target with { Portrait = Portrait }; }
        if (style != PadFightTargets.Blade || aside || !foe) return target;
        PadHilt Hilt(bool right)
        {
            var end = PadFightTargets.BladeAt(PadFightTable.Standard, figure, right);
            var (x, y) = world.Seen(foot + new Vector2((float)(end.HiltX + (right ? 1 : -1) * PadFightTable.Standard.Blade.PlateGap), (float)end.HiltY));
            return new(x, y, right);
        }
        // First the side away from the hero.
        var away = foot.X >= ViewerPadWorld.Middle(hero).X;
        return target with { Hilts = [Hilt(away), Hilt(!away)] };
    }

    /// <summary>The picture a plate names; null for a name of somebody else.</summary>
    internal Texture2D? Picture(string name) => name switch { Portrait => Painted(), PadTargetPlate.BladePicture => BladePicture(), _ => null };

    private ImageTexture? BladePicture()
    {
        var theme = PadKitFiles.Theme;
        if (_blades.TryGetValue(theme, out var made)) return made;
        using HeldImage image = new Image();
        if (image.Value.LoadSvgFromString(PadFightTargets.BladeGlyph(PadFightTable.Standard, theme, inPlate: true).Svg, 2 * Finer) != Error.Ok) return null;
        return _blades[theme] = ImageTexture.CreateFromImage(image);
    }

    // The picture is that of the moment the target was chosen; it does not go with each movement.
    private ImageTexture? Painted()
    {
        if (_shown is not { } key) return null;
        if (_sitter?.Of != key)
        {
            if (BodyOf(key) is not { Figure: { } figure } body || body.Texture.GetImage() is not { } seen) return _portrait;
            var box = new Rect2(body.Foot - body.Place.Position + new Vector2((float)figure.Left, (float)figure.Top), new((float)figure.Width, (float)figure.Height));
            using var part = seen.GetRegion(new Rect2I((Vector2I)body.Source.Position, (Vector2I)body.Source.Size));
            part.Convert(Image.Format.Rgba8);
            _sitter = (key, part.GetData(), part.GetWidth(), part.GetHeight(), body.FlipX, body.FlipY, new(box.Position / body.Place.Size, box.Size / body.Place.Size));
            (_figure, _painted) = (figure, null);
        }
        var phase = Drawer?.PhaseOfPlate ?? PadFightPhase.Rest;
        var wanted = (key, PadKitFiles.Theme, phase.Open, phase.Change);
        if (_painted == wanted && _portrait is not null) return _portrait;
        _painted = wanted;
        var pixels = PadFightPortrait.Paint(PadFightTable.Standard, PadKitFiles.Theme, _figure, Sample, phase, Finer);
        using HeldImage image = Image.CreateFromData((int)PadFightPortrait.Width * Finer, (int)PadFightPortrait.Height * Finer, false, Image.Format.Rgba8, pixels);
        if (_portrait is null) _portrait = ImageTexture.CreateFromImage(image); else _portrait.Update(image);
        return _portrait;
    }

    private PadFightFigure _figure = PadFightFigure.Man;

    // The mean of four texels around the place, by how much of them is seen.
    private (double, double, double, double) Sample(double u, double v)
    {
        var (_, pixels, width, height, flipX, flipY, box) = _sitter!.Value;
        var (x, y) = (box.Position.X + u * box.Size.X, box.Position.Y + v * box.Size.Y);
        (x, y) = ((flipX ? 1 - x : x) * width - .5, (flipY ? 1 - y : y) * height - .5);
        var (left, top) = ((int)Math.Floor(x), (int)Math.Floor(y));
        var (r, g, b, a) = (0d, 0d, 0d, 0d);
        for (var j = top; j <= top + 1; j++)
            for (var i = left; i <= left + 1; i++)
            {
                if (i < 0 || j < 0 || i >= width || j >= height) continue;
                var at = 4 * (j * width + i);
                var part = (1 - Math.Abs(x - i)) * (1 - Math.Abs(y - j)) * pixels[at + 3] / 255;
                (r, g, b, a) = (r + pixels[at] * part / 255, g + pixels[at + 1] * part / 255, b + pixels[at + 2] * part / 255, a + part);
            }
        return a > 0 ? (r / a, g / a, b / a, a) : default;
    }

    public PadFightBody? Body(string name) => _named.TryGetValue(name, out var key) ? BodyOf(key) : null;

    private PadFightBody? BodyOf(AreaObjectKey key)
    {
        if (game.WorldCanvas?.DrawnBody(key) is not { } item || Drawn(item) is not { } body) return null;
        var command = item.Command!;
        // What darkens the ground or is nearly unseen has no picture to speak of.
        if (command.Multiply || command.Alpha < 64) return body;
        if (_figures.Count > 256) _figures.Clear();
        PadFightFigure? figure;
        if (game.PictureOf(command) is { } frame)
        {
            var drawn = (command.Frame, body.Place.Size, command.FlipX, command.FlipY);
            if (!_figures.TryGetValue(drawn, out figure))
            {
                var (source, foot) = (command.Source, body.Foot - body.Place.Position);
                _figures[drawn] = figure = PadFightFigure.Of(frame.Rgba, frame.Width, (source.X, source.Y, source.Width, source.Height), (command.FlipX, command.FlipY), (foot.X, foot.Y), (body.Place.Size.X / source.Width, body.Place.Size.Y / source.Height));
            }
        }
        // The hero's own pictures are not the map's.
        else figure = key == TerrainCanvas.ActorSentinel ? PadFightFigure.Man : null;
        return body with { Figure = figure };
    }

    // How an item draws its body now.
    private static PadFightBody? Drawn(AreaDrawItem item)
    {
        if (item is not { FrameTexture: { } texture, Command: { } command }) return null;
        var (source, place, scale) = (command.Source, command.Destination, item.HdScale);
        var at = new Rect2(place.X, place.Y, place.Width, place.Height);
        var foot = command.Hot is { } hot ? at.Position + new Vector2(hot.X, hot.Y) : new(at.GetCenter().X, at.End.Y);
        var (left, right) = AreaDrawItem.FadeAlphas(item.WallFade);
        return new(null, foot, texture, new(source.X * scale, source.Y * scale, source.Width * scale, source.Height * scale), at, command.FlipX, command.FlipY, item.Ambient, command.Alpha / 255f, item) { Fade = new(left / 255f, right / 255f) };
    }

    public IReadOnlyList<PadFightBody> Before(PadFightBody body, Rect2 box) => game.WorldCanvas is not { } canvas || body.Item is null ? []
        : [.. canvas.StandingBodies(body.Item).Where(item => item.Command is { Additive: false, Multiply: false, Shadow: false } command && box.Intersects(new(command.Destination.X, command.Destination.Y, command.Destination.Width, command.Destination.Height)))
            .Select(Drawn).OfType<PadFightBody>()];

    public bool Crowded(PadFightBody body) => game.WorldCanvas is { } canvas && canvas.StandingBodies().Any(item =>
        // Critters go away, so they are not asked.
        item != body.Item && item.Command is { ArtClass: not (2 or 12 or 13 or 14), Hot: not null } && Drawn(item) is { } other
        && body.Foot.X - other.Foot.X is var aside && aside > 0 && aside < 50 + (float)(body.Figure?.Wider ?? 0) && Math.Abs(body.Foot.Y - other.Foot.Y) < 45);

    public void Place(PadFightBodies marks)
    {
        if (game.WorldCanvas is not { } canvas) return;
        if (marks.Lit?.Item is { } lit) canvas.PutUnder(marks.Behind, lit);
        // The last one that is put to an item is the lowest there.
        canvas.PutOver(marks.Over, null);
        foreach (var (node, over) in marks.AtBodies.Reverse()) if (over.Item is { } item) canvas.PutOver(node, item);
    }
}
