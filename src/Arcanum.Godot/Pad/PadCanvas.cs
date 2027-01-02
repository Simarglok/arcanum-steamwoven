using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// A canvas of the pad's interface: one for its layers, and one under the texts of the world for the HUD. It draws the marks of <see cref="PadPicture"/> and decides nothing. Every size goes with the height of the view (its width where that is
/// the narrower side), so a text is made at the pixels it is shown at. The font is Alegreya, which every package carries, with Latin and Cyrillic.
/// </summary>
internal sealed partial class PadCanvas : CanvasLayer
{
    private const double ThinLine = 3;
    // Over the bars, the windows and what goes with the pointer (9), under the panels that own the input (19 and up).
    private const int LayersNumber = 10;
    // A question of the game lies over those too, as its own boxes do (22).
    private const int OverAll = 23;
    private const int MostMeasured = 4096;

    // What lies on the ground and under everything this canvas and those above it draw.
    private readonly Control _ground = new() { Name = "PadGround", MouseFilter = Control.MouseFilterEnum.Ignore };
    private PadMark[] _lies = [];
    private readonly Control _view = new() { Name = "PadView", MouseFilter = Control.MouseFilterEnum.Ignore, TextureFilter = CanvasItem.TextureFilterEnum.Linear };
    // What is drawn on now: the view, or the picture of a page (Paint).
    private CanvasItem _on;
    private readonly Dictionary<(string Text, int Size, PadLetter Letter), float> _widths = [];
    private Font _plain = null!, _firm = null!, _heavy = null!;
    private PadLetterFonts _writings = null!;
    // The top of a tall letter over the base line and the height down to the bottom of a hanging one, as parts of the em.
    private double _tall, _letters;
    private (double Scale, double X, double Y) _place;
    private (double, double, double) _laidAt;
    private PadCanvas? _below;
    private int _kitMade;
    private Vector2 _size;
    private float _fading = 1;

    // The canvas of the HUD lies under the windows and covers no hint.
    private readonly bool _overWindows;

    public PadCanvas(string name = "PadCanvas", int number = LayersNumber)
    {
        (Name, Layer, Visible, _overWindows) = (name, number, false, number == LayersNumber);
        AddChild(_ground); AddChild(_view);
        _ground.Draw += DrawGround;
        _view.Draw += Draw;
        _on = _view;
        ReadFont();
        Sheets = new(this);
    }

    /// <summary>The writings with their pages.</summary>
    internal PadSheets Sheets { get; }

    /// <summary>What things are drawn with, on every page.</summary>
    internal PadThingPictures Things { get; } = new();

    /// <summary>The parts of the kit at the size of the window; null: everything is drawn plainly.</summary>
    public PadKitPictures? Parts { get; set; }

    /// <summary>The game that is played; the pictures of the one before go.</summary>
    internal void InGame(Arcanum.World.ObjectMark? game) => Things.InGame(game, _view);

    /// <summary>The picture of a thing by the name a page gives it, as the game's window has it; null while it has none. The canvas draws a texture of its own (<see cref="PadThingPictures"/>).</summary>
    public Func<string, Texture2D?> Picture { get; set; } = _ => null;

    /// <summary>Draws a part of the original's map into a box of this canvas, at so many pixels for one of the map.</summary>
    public Action<CanvasItem, Rect2, PadBox, double> Land { get; set; } = (_, _, _, _) => { };

    // The pictures of what is drawn: they change without the marks when the interface goes from HD to the original look, or when one is read later.
    private Texture2D?[] _pictures = [];

    /// <summary>The canvas below that takes what lies on the ground (<see cref="PadPicture.OnGround"/>), so that it is under what stands there too; null: this one.</summary>
    public PadCanvas? Below { get => _below; set { if (_below != value) _below?.Lay([]); _below = value; } }

    /// <summary>What is drawn now, with what lies on the ground, wherever that is drawn.</summary>
    internal IReadOnlyList<PadMark> Marks { get; private set; } = [];

    /// <summary>What this canvas draws on the ground, under all else of it: its own, or that of the canvas above.</summary>
    internal IReadOnlyList<PadMark> OnGround => _lies;

    /// <summary>The font of the project was read; otherwise the engine's own stands in.</summary>
    internal bool OwnFont { get; private set; }

    /// <summary>Where the units of 1920 × 1080 lie on the screen now, and a box of them on whole pixels.</summary>
    internal (double Scale, double X, double Y) Place => _place;
    internal Rect2 Box(PadBox box) => On(box);

    /// <summary>The font has a glyph of its own for every letter of the text.</summary>
    internal bool Writes(string text) => text.EnumerateRunes().All(rune => _plain.HasChar((uint)rune.Value) && _heavy.HasChar((uint)rune.Value));

    /// <summary>The height a text of this many units has on the screen, in pixels of the view.</summary>
    internal double Pixels(double size) => FontSize(size) * _letters;

    /// <summary>Shows the layers as they are now.</summary>
    /// <param name="opacity">Less than 1 while a rest darkens the screen.</param>
    public void Show(PadStack layers, GlyphFamily family, PadHoldMode holds, float opacity)
    {
        var resized = Fit();
        var marks = PadPicture.Draw(layers, family, holds, Measure, Parts?.Kit);
        var pictures = PicturesOf(marks);
        Sheets.Ready(marks.FirstOrDefault(mark => mark.Kind == PadMarkKind.Sheet), _place, resized);
        if (resized || !marks.SequenceEqual(Marks) || !pictures.SequenceEqual(_pictures)) { (Marks, _pictures) = (marks, pictures); _view.QueueRedraw(); }
        PadMark[] lies = [.. marks.Where(PadPicture.OnGround)];
        Below?.Lay(lies);
        Lay(Below is null ? lies : []);
        // A page that covers the world goes to black itself: through a clear one the original's window under it would be seen.
        _view.Modulate = _ground.Modulate = marks.Any(mark => mark.Kind == PadMarkKind.Cover && mark.Colour.A == 255) ? new(opacity, opacity, opacity) : new(1, 1, 1, opacity);
        Layer = layers.Question is null && !layers.Top.Layer.Topmost ? LayersNumber : OverAll;
        Visible = true;
        CoverHint(marks.Any(mark => mark.Kind == PadMarkKind.Cover));
    }

    private Texture2D?[] PicturesOf(IReadOnlyList<PadMark> marks) => [.. marks.Where(mark => mark.Kind == PadMarkKind.Picture).Select(mark => Picture(mark.Text))];

    private void Lay(PadMark[] marks)
    {
        if (marks.SequenceEqual(_lies) && _laidAt == _place) return;
        (_lies, _laidAt) = (marks, _place);
        _ground.QueueRedraw();
    }

    // True when the view has another size than before.
    private bool Fit()
    {
        var size = GetViewport().GetVisibleRect().Size;
        // Another theme, or its parts for the new size of the window, which come some frames later.
        var (made, before) = (Parts?.Fit(PadPicture.Place(size.X, size.Y).Scale) ?? 0, _kitMade);
        _kitMade = made;
        if (size == _size) return made != before;
        (_size, _place) = (size, PadPicture.Place(size.X, size.Y));
        _widths.Clear();
        return true;
    }

    /// <summary>Draws the HUD, laid out by the widths of this canvas's font.</summary>
    public void ShowHud(Func<PadMeasure, IReadOnlyList<PadElement>> layOut, GlyphFamily family, PadLook look)
    {
        var resized = Fit();
        var marks = PadPicture.DrawHud(layOut(look.Widths(Measure)), Measure, family, look, Parts?.Kit);
        if (resized || !marks.SequenceEqual(Marks)) { Marks = marks; _view.QueueRedraw(); }
    }

    /// <summary>The light of the strip of the experience (<see cref="PadStripLight"/>); null until there is one.</summary>
    internal PadStripLight? Strip { get; private set; }

    /// <summary>The kit has the parts for that light: lamps and line are drawn by it, and not by the marks.</summary>
    internal bool LightsStrip => Parts?.Kit is { } kit && kit.Dresses(PadLayer.World) && kit.For("strip.lamp") is not null && kit.For("strip.line") is not null;

    /// <summary>Lays the light over the lamps and the line among these elements, after <see cref="ShowHud"/>.</summary>
    public void LightStrip(IReadOnlyList<PadElement> elements, SessionExperienceView? hero, bool atOnce)
    {
        if (hero?.Progress is null || !LightsStrip || elements.FirstOrDefault(element => element.Role == "strip.line") is not { } line) { if (Strip is not null) Strip.Visible = false; return; }
        if (Strip is null) _view.AddChild(Strip = new());
        var kit = Parts!.Kit!;
        Strip.Lay([.. elements.Where(element => element.Role == "strip.lamp").Select(element => On(element.Box))], On(line.Box), _place.Scale, Parts, kit.For("strip.lamp")![0].Part, kit.For("strip.line")![0].Part, hero, atOnce);
    }

    /// <summary>What <see cref="ShowHud"/> laid out last stands there, each frame with the pictures as they are now.</summary>
    /// <param name="fading">How strongly the marks that fade are drawn (<see cref="PadMark.Fades"/>).</param>
    public void Stand(float opacity, float fading = 1)
    {
        if (fading != _fading) { _fading = fading; if (Marks.Any(mark => mark.Fades)) _view.QueueRedraw(); }
        if (Fit()) _view.QueueRedraw();
        var pictures = PicturesOf(Marks);
        if (!pictures.SequenceEqual(_pictures)) { _pictures = pictures; _view.QueueRedraw(); }
        _view.Modulate = _ground.Modulate = new(1, 1, 1, opacity);
        Visible = true;
    }

    /// <summary>Takes the picture away; the original interface stands there again.</summary>
    public void Clear()
    {
        Visible = false; Below?.Lay([]); if (_overWindows) CoverHint(false);
        // The pages of a writing are not kept while nobody sees them; shown again, they are made and drawn anew.
        if (!Marks.Any(mark => mark.Kind == PadMarkKind.Sheet)) return;
        Sheets.Ready(null, _place, false);
        Marks = [];
    }

    // The hint at the resting pointer is the one part of the original's windows that lies over this canvas.
    private void CoverHint(bool covered)
    {
        if (GetTree().Root.GetNodeOrNull<AreaArtTipPopup>(AreaArtTipPopup.NodeName) is { } hint && hint.Visible == covered) hint.Visible = !covered;
    }

    private void ReadFont()
    {
        var font = PadFont.Read();
        (_plain, _firm, _heavy, _tall, _letters, OwnFont, _writings) = (font.Plain, font.Firm, font.Heavy, font.Tall, font.Letters, font.Own, new(font.Plain));
    }

    // Rounded up, so a text is never smaller than its page asks for.
    private int FontSize(double size) => Math.Max(1, (int)Math.Ceiling(size * _place.Scale / _letters - .01));

    /// <summary>How wide a text is, in units.</summary>
    public double Measure(string text, double size, bool heavy) => MeasureLetters(text, size, heavy ? PadLetter.Name : PadLetter.Interface);

    /// <summary>The same in the letters of a writing.</summary>
    public double MeasureLetters(string text, double size, PadLetter letter)
    {
        if (_place.Scale == 0) Fit(); // a page may ask before anything was shown
        var (font, pixels) = Letters(letter, size);
        var key = (text, pixels, letter);
        if (!_widths.TryGetValue(key, out var width))
        {
            if (_widths.Count >= MostMeasured) _widths.Clear();
            _widths[key] = width = font.GetStringSize(text, HorizontalAlignment.Left, -1, key.Item2).X;
        }
        return width / _place.Scale;
    }

    private (Font Font, int Pixels) Letters(PadLetter letter, double size)
    {
        if (letter == PadLetter.Interface) return (_plain, FontSize(size));
        if (letter == PadLetter.Name) return (_heavy, FontSize(size));
        var (font, grow) = _writings.Of(letter);
        return (font, Math.Max(1, (int)Math.Round(FontSize(size) * grow)));
    }

    private static Color Of(PadColour colour) => Color.Color8(colour.R, colour.G, colour.B, colour.A);

    private float Length(double units) => (float)(units * _place.Scale);

    // Edges lie on whole pixels, so a line of a frame is as sharp on every screen.
    private Rect2 On(PadBox box)
    {
        var from = new Vector2((float)Math.Round(_place.X + box.X * _place.Scale), (float)Math.Round(_place.Y + box.Y * _place.Scale));
        var to = new Vector2((float)Math.Round(_place.X + box.Right * _place.Scale), (float)Math.Round(_place.Y + box.Bottom * _place.Scale));
        return new(from, to - from);
    }

    // A thin line has the same whole thickness wherever it stands: with both of its edges rounded alone it would be gone on a small screen.
    private Rect2 Ruled(PadBox box)
    {
        var on = On(box);
        if (box.Height is > 0 and < ThinLine) on.Size = on.Size with { Y = Line(box.Height) };
        if (box.Width is > 0 and < ThinLine) on.Size = on.Size with { X = Line(box.Width) };
        return on;
    }

    private int Line(double units) => Math.Max(1, (int)Math.Round(units * _place.Scale));

    private void Draw()
    {
        Things.Begin();
        Paint(Marks);
        Things.End();
    }

    /// <summary>Draws marks on another item than the view, whose corner is at this pixel of the screen.</summary>
    internal void Paint(CanvasItem on, Vector2 corner, IReadOnlyList<PadMark> marks)
    {
        var (view, place) = (_on, _place);
        (_on, _place) = (on, (place.Scale, place.X - corner.X, place.Y - corner.Y));
        try { Paint(marks); }
        finally { (_on, _place) = (view, place); }
    }

    private void Paint(IReadOnlyList<PadMark> marks)
    {
        var picture = 0;
        foreach (var mark in marks)
        {
            var (colour, strength) = (Of(mark.Colour), (mark.Fades ? _fading : 1) * (float)mark.Strength);
            colour.A *= strength;
            switch (mark.Kind)
            {
                case PadMarkKind.Cover: _on.DrawRect(new(Vector2.Zero, _size), colour); break;
                case PadMarkKind.Fill: Box(Ruled(mark.Box), colour, null, 0, mark.Radius); break;
                case PadMarkKind.Frame: Box(On(mark.Box), null, colour, Line(mark.Size), mark.Radius); break;
                case PadMarkKind.Part: Parts?.Draw(_on, mark, mark.Box == default ? new(Vector2.Zero, _size) : On(mark.Box), mark.Seen is { } seen ? On(seen) : null, _place.Scale, strength); break;
                case PadMarkKind.Text when mark.Letter != PadLetter.Interface:
                    // On the line on which the letters of the interface would stand.
                    var (font, high) = Letters(mark.Letter, mark.Size);
                    _on.DrawString(font, new(On(mark.Box).Position.X, (float)Math.Round(On(mark.Box).Position.Y + _tall * FontSize(mark.Size))), mark.Text, HorizontalAlignment.Left, -1, high, colour);
                    break;
                case PadMarkKind.Text:
                    if (mark.Edge is { } edge) Text(mark.Text, On(mark.Box).Position + new Vector2(0, Line(1)), mark.Size, Face(mark), Of(edge) with { A = edge.A / 255f * strength });
                    Text(mark.Text, On(mark.Box).Position, mark.Size, Face(mark), colour);
                    break;
                case PadMarkKind.Sign: Sign(mark, colour); break;
                case PadMarkKind.Picture:
                    if (_pictures[picture++] is not { } thing) break;
                    var place = Within(mark.Row is { } row ? PadSoftEdge.Seat(On(row), row.Height, _place.Scale) : On(mark.Box), thing.GetSize());
                    Things.Draw(_on, thing, place, colour);
                    if (mark.Row is not null) PadSoftEdge.Draw(_on, place, _place.Scale, colour.A, mark.Lit);
                    break;
                case PadMarkKind.Tail:
                    var tail = On(mark.Box);
                    Vector2[] corners = mark.Turned ? [tail.Position, new(tail.End.X, tail.GetCenter().Y), new(tail.Position.X, tail.End.Y)] : [tail.Position, new(tail.End.X, tail.Position.Y), new(tail.GetCenter().X, tail.End.Y)];
                    _on.DrawColoredPolygon(corners, colour);
                    // A filled shape has steps at its slanting sides; a soft line over them takes them away.
                    if (colour.A >= 1) _on.DrawPolyline([.. corners, corners[0]], colour, 1, true);
                    break;
                case PadMarkKind.Land: Land(_on, On(mark.Box), mark.Source, _place.Scale * mark.Box.Width / mark.Source.Width); break;
                case PadMarkKind.Line:
                    var from = new Vector2((float)(_place.X + mark.Box.X * _place.Scale), (float)(_place.Y + mark.Box.Y * _place.Scale));
                    _on.DrawLine(from, from + new Vector2(Length(mark.Box.Width), Length(mark.Box.Height)), colour, Line(mark.Size), true);
                    break;
                case PadMarkKind.Grade: Grade(_on, On(mark.Box), colour, Of(mark.Edge!.Value) with { A = mark.Edge.Value.A / 255f * strength }, mark.Turned); break;
                case PadMarkKind.Sheet: Sheets.Draw(_on, mark.Sheet!); break;
            }
        }
    }

    /// <summary>A box whose colour goes over into another, to the right or down.</summary>
    internal static void Grade(CanvasItem on, Rect2 box, Color from, Color to, bool down)
    {
        if (box.Size.X <= 0 || box.Size.Y <= 0) return;
        on.DrawPolygon([box.Position, new(box.End.X, box.Position.Y), box.End, new(box.Position.X, box.End.Y)], down ? [from, from, to, to] : [from, to, to, from]);
    }

    private void DrawGround()
    {
        foreach (var mark in _lies)
        {
            var (colour, width) = (Of(mark.Colour), Math.Max(1.5f, Length(mark.Size)));
            switch (mark.Kind)
            {
                case PadMarkKind.Ring: Ring(mark, colour); break;
                case PadMarkKind.Ground: _ground.DrawColoredPolygon(Rhomb(mark.Box), colour); break;
                case PadMarkKind.GroundLine: var rhomb = Rhomb(mark.Box); _ground.DrawPolyline([.. rhomb, rhomb[0]], colour, width, true); break;
            }
        }
    }

    // As large as the box allows, in the middle of it, with its own proportions.
    private static Rect2 Within(Rect2 box, Vector2 size)
    {
        var fitted = size * Math.Min(box.Size.X / size.X, box.Size.Y / size.Y);
        return new((box.Position + (box.Size - fitted) / 2).Round(), fitted);
    }

    private void Box(Rect2 box, Color? fill, Color? line, int width, double radius)
    {
        if (radius == 0 && fill is { } plain) { _on.DrawRect(box, plain); return; }
        var style = new StyleBoxFlat { DrawCenter = fill is not null, BgColor = fill ?? default, BorderColor = line ?? default };
        style.SetBorderWidthAll(width);
        style.SetCornerRadiusAll((int)Math.Round(Length(radius)));
        _on.DrawStyleBox(style, box);
    }

    private Vector2[] Rhomb(PadBox box)
    {
        Vector2 At(double x, double y) => new((float)(_place.X + x * _place.Scale), (float)(_place.Y + y * _place.Scale));
        return [At(box.CentreX, box.Y), At(box.Right, box.CentreY), At(box.CentreX, box.Bottom), At(box.X, box.CentreY)];
    }

    // An ellipse without its back part, which would be drawn over the legs of the one who stands in it.
    private void Ring(PadMark mark, Color colour)
    {
        const int parts = 48;
        const double open = 1.0;
        var (x, y, a, b) = (_place.X + mark.Box.CentreX * _place.Scale, _place.Y + mark.Box.CentreY * _place.Scale, Length(mark.Box.Width / 2), Length(mark.Box.Height / 2));
        var points = new Vector2[parts + 1];
        for (var i = 0; i <= parts; i++)
        {
            var angle = -Math.PI / 2 + open + (2 * Math.PI - 2 * open) * i / parts;
            points[i] = new((float)(x + a * Math.Cos(angle)), (float)(y + b * Math.Sin(angle)));
        }
        _ground.DrawPolyline(points, colour, Math.Max(1.5f, Length(mark.Size)), true);
    }

    private Font Face(PadMark mark) => mark.Firm ? _firm : mark.Heavy ? _heavy : _plain;

    private void Text(string text, Vector2 at, double size, Font face, Color colour)
    {
        var pixels = FontSize(size);
        _on.DrawString(face, new(at.X, (float)Math.Round(at.Y + _tall * pixels)), text, HorizontalAlignment.Left, -1, pixels, colour);
    }

    private void Sign(PadMark mark, Color colour)
    {
        var box = On(mark.Box);
        var (centre, unit, line) = (box.GetCenter(), box.Size.Y / 40, Math.Max(1.5f, Length(3)));
        Vector2 P(double x, double y) => centre + new Vector2((float)x, (float)y) * unit;
        void Lines(bool closed, params Vector2[] points) => _on.DrawPolyline(closed ? [.. points, points[0]] : points, colour, line, true);
        var sign = PadSigns.Of(mark.Text);
        if (PadSigns.Cross(sign) is not null)
        {
            // The part shows the arm that is meant by itself. Drawn plainly, the cross stands without a circle and the arm that is meant is filled.
            if (mark.Bare) return;
            var turn = sign switch { PadSign.DpadRight => 1, PadSign.DpadDown => 2, PadSign.DpadLeft => 3, _ => 0 };
            Vector2 Turned(double x, double y) => turn switch { 0 => P(x, y), 1 => P(-y, x), 2 => P(-x, -y), _ => P(y, -x) };
            Vector2[] cross = [P(-6, -18), P(6, -18), P(6, -6), P(18, -6), P(18, 6), P(6, 6), P(6, 18), P(-6, 18), P(-6, 6), P(-18, 6), P(-18, -6), P(-6, -6)];
            _on.DrawColoredPolygon(sign == PadSign.Dpad ? cross : [Turned(-6, -18), Turned(6, -18), Turned(6, -6), Turned(-6, -6)], colour);
            Lines(true, cross);
            return;
        }
        if (!mark.Bare) Box(box, null, colour, Line(3), mark.Radius);
        switch (sign)
        {
            case PadSign.View: Lines(true, P(-10, -8), P(4, -8), P(4, 3), P(-10, 3)); Lines(false, P(-4, 3), P(-4, 8), P(10, 8), P(10, -3), P(4, -3)); break;
            case PadSign.Menu: foreach (var y in new[] { -7, 0, 7 }) Lines(false, P(-9, y), P(9, y)); break;
            case PadSign.Cross: Lines(false, P(-8, -8), P(8, 8)); Lines(false, P(-8, 8), P(8, -8)); break;
            case PadSign.Circle: _on.DrawArc(centre, 9 * unit, 0, Mathf.Tau, 32, colour, line, true); break;
            case PadSign.Square: Lines(true, P(-8, -8), P(8, -8), P(8, 8), P(-8, 8)); break;
            case PadSign.Triangle: Lines(true, P(0, -10), P(9, 6), P(-9, 6)); break;
            case PadSign.Create: Lines(false, P(0, -9), P(0, -1)); Lines(false, P(-9, -5), P(-5, 2)); Lines(false, P(9, -5), P(5, 2)); Lines(false, P(-6, 8), P(6, 8)); break;
            case PadSign.Minus: Lines(false, P(-8, 0), P(8, 0)); break;
            case PadSign.Plus: Lines(false, P(-8, 0), P(8, 0)); Lines(false, P(0, -8), P(0, 8)); break;
            default:
                // A lone capital stands in the middle of its circle by its own height, which is the part above the base line.
                var pixels = FontSize(mark.Size);
                var width = _heavy.GetStringSize(mark.Text, HorizontalAlignment.Left, -1, pixels).X;
                _on.DrawString(_heavy, new((float)Math.Round(centre.X - width / 2), (float)Math.Round(centre.Y + .32 * pixels)), mark.Text, HorizontalAlignment.Left, -1, pixels, colour);
                break;
        }
    }
}
