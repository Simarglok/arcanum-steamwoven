using System.Diagnostics;
using Arcanum.Presentation.Pad;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// Draws the writings (<see cref="PadSheet"/>). Each page is made once as a picture at the pixels of the screen, the open ones and their neighbours, so that a page which turns is only laid anew: of a book as bent strips over the spine, of loose sheets
/// drawn off to the side with a bent corner. What moves and how far is the sheet's own; here it is only drawn.
/// </summary>
internal sealed class PadSheets(PadCanvas canvas)
{
    // How high the eye is above the book, how far a page that stands throws its shade, and how dark that is.
    private const double Away = 5200, Cast = .55, Shade = .42;
    // What is kept round a loose sheet for its shadow, and how much of its corner bends.
    private const double Margin = 26, Corner = 150;
    private const int Kept = 10;
    /// <summary>The sheet that shows a little under a loose one and has no words.</summary>
    private const int Bare = -1;
    private static readonly Color Soot = Color.Color8(14, 8, 2);

    private sealed record Leaf(SubViewport View, Rect2 Place);
    private readonly Dictionary<int, Leaf> _leaves = [];
    private readonly List<int> _used = [];
    private (PadWriting? Writing, int Kit, double Scale) _of;

    /// <summary>The milliseconds the last frame took here: pages made ready, and all of it drawn.</summary>
    internal double Milliseconds { get; private set; }
    /// <summary>How many pictures of pages were made since the start, and how many are kept.</summary>
    internal (int Made, int Now) Pages { get; private set; }

    /// <summary>Once a frame, before anything is drawn: makes the pages that will be seen, and while nothing moves one of their neighbours, so that a turn begins at once.</summary>
    public void Ready(PadMark? mark, (double Scale, double X, double Y) place, bool resized)
    {
        var started = Stopwatch.GetTimestamp();
        if (mark?.Sheet is not { } sheet) { if (_leaves.Count > 0) Forget(null); return; }
        var writing = sheet.Writing;
        if (resized || _of != (writing, canvas.Parts!.Count, place.Scale)) { Forget(writing); _of = (writing, canvas.Parts!.Count, place.Scale); }
        foreach (var page in Seen(sheet)) Make(writing, page, mark.Colour);
        if (!sheet.Moves && Beside(sheet).FirstOrDefault(page => !_leaves.ContainsKey(page), int.MinValue) is > int.MinValue and var next) Make(writing, next, mark.Colour);
        foreach (var old in _used.Take(Math.Max(0, _used.Count - Kept)).ToArray()) { _leaves[old].View.QueueFree(); _leaves.Remove(old); _used.Remove(old); }
        Pages = (Pages.Made, _leaves.Count);
        Milliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
    }

    private void Forget(PadWriting? writing)
    {
        foreach (var leaf in _leaves.Values) leaf.View.QueueFree();
        _leaves.Clear(); _used.Clear();
        _of = (writing, 0, 0);
    }

    private static IEnumerable<int> Seen(PadSheet sheet)
    {
        int[] open = [sheet.Under, sheet.Upper, sheet.Going.Page];
        return sheet.Writing.Kind == PadWritingKind.Book
            ? open.SelectMany(pair => new[] { 2 * pair, 2 * pair + 1 }).Concat(sheet.Air.SelectMany(turn => new[] { 2 * turn.Page + 1, 2 * turn.Page + 2 })).Distinct()
            : open.Concat(sheet.Air.Select(turn => turn.Page)).Append(Bare).Where(page => page >= 0 || sheet.Writing is { Count: > 1, Kind: not PadWritingKind.Plaque }).Distinct();
    }

    private static IEnumerable<int> Beside(PadSheet sheet)
    {
        var page = sheet.Page;
        int[] near = sheet.Writing.Kind == PadWritingKind.Book ? [2 * page + 2, 2 * page + 3, 2 * page - 1, 2 * page - 2] : [page + 1, page - 1];
        return near.Where(number => number >= 0 && number < sheet.Writing.Pages.Count);
    }

    private void Make(PadWriting writing, int page, PadColour ink)
    {
        _used.Remove(page); _used.Add(page);
        if (_leaves.ContainsKey(page)) return;
        var (book, box) = (writing.Kind == PadWritingKind.Book, writing.Box);
        var place = canvas.Box(!book ? new(box.X - Margin, box.Y - Margin, box.Width + 2 * Margin, box.Height + 2 * Margin) : page % 2 == 0 ? writing.Left : writing.Right);
        var view = new SubViewport { Size = new((int)place.Size.X, (int)place.Size.Y), TransparentBg = !book, Disable3D = true, GuiDisableInput = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Once };
        var kit = canvas.Parts!.Kit!;
        List<PadMark> words = [.. (writing.Pages.ElementAtOrDefault(page) ?? []).Select(mark => mark with { Colour = ink })];
        var ground = new List<PadMark>();
        if (book) PadPaper.Leaf(ground, kit, page % 2 == 0 ? writing.Left : writing.Right, page % 2 == 1);
        else if (writing.Kind == PadWritingKind.Plaque) PadPaper.Plaque(ground, kit, box);
        else Loose(view, place.Position, writing, kit, ink);
        Layer(view, place.Position, [.. ground, .. words]);
        canvas.AddChild(view);
        _leaves[page] = new(view, place);
        Pages = (Pages.Made + 1, _leaves.Count);
    }

    private Control Layer(Node parent, Vector2 corner, IReadOnlyList<PadMark> marks, Action<Control>? after = null)
    {
        var layer = new Control { TextureFilter = CanvasItem.TextureFilterEnum.Linear, MouseFilter = Control.MouseFilterEnum.Ignore };
        layer.Draw += () => { canvas.Paint(layer, corner, marks); after?.Invoke(layer); };
        parent.AddChild(layer);
        return layer;
    }

    // Its shadow, the sheets inside it, and the paper with its folds, cut by its outline. The light and the dark of the edge go along the outline.
    private void Loose(Node view, Vector2 corner, PadWriting writing, PadKit kit, PadColour ink)
    {
        var (kind, box, scale) = (writing.Kind, writing.Box, (float)canvas.Place.Scale);
        Vector2[] outline = [.. PadPaper.Outline(kind, box).Select(point => Pixel(point.X, point.Y) - corner)];
        Vector2[] round = [.. outline, outline[0]];
        // The torn edge of the old paper lies deeper than a straight shadow would.
        var top = kind == PadWritingKind.OldNewspaper ? 26 : 2;
        Layer(view, corner, [], under =>
        {
            var shadow = new StyleBoxFlat { BgColor = new(0, 0, 0, .6f), ShadowColor = new(0, 0, 0, .34f), ShadowSize = (int)Math.Round(18 * scale), ShadowOffset = new Vector2(3, 6) * scale };
            under.DrawStyleBox(shadow, new Rect2(canvas.Box(new(box.X + 6, box.Y + top + 2, box.Width - 12, box.Height - top - 8)) is var place ? place.Position - corner : default, place.Size));
            canvas.Paint(under, corner, [.. PadPaper.Under(kind, box)]);
        });
        var paper = Color.Color8(PadPaper.Back.R, PadPaper.Back.G, PadPaper.Back.B);
        var cut = Layer(view, corner, [], sheet => { sheet.DrawColoredPolygon(outline, paper); sheet.DrawPolyline(round, paper, 1, true); });
        cut.ClipChildren = CanvasItem.ClipChildrenMode.AndDraw;
        cut.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        var marks = new List<PadMark>();
        PadPaper.Sheet(marks, kit, kind, box);
        Layer(cut, corner, marks, sheet =>
        {
            foreach (var (wide, dark) in new[] { (44f, .035f), (26, .05f), (12, .08f), (4, .18f) }) sheet.DrawPolyline(round, new(.235f, .149f, .047f, dark), wide * scale, true);
            sheet.DrawPolyline([.. round.Select(point => point + new Vector2(1.2f, 1.4f) * scale)], new(1, .98f, .933f, .5f), 1.6f * scale, true);
        });
        if (kind == PadWritingKind.Telegram) Layer(view, corner, [], sheet => Form(sheet, corner, writing, Color.Color8(ink.R, ink.G, ink.B, 219), scale));
    }

    private Vector2 Pixel(double x, double y) => new((float)(canvas.Place.X + x * canvas.Place.Scale), (float)(canvas.Place.Y + y * canvas.Place.Scale));

    // The two frames with their corners cut out, and between them our own mark of the telegraph: a wheel of twelve teeth with a star of wires.
    private void Form(Control on, Vector2 corner, PadWriting writing, Color ink, float scale)
    {
        var (left, right) = PadWriting.TelegramFrames(writing.Box);
        foreach (var frame in new[] { left, right })
        {
            const int steps = 6;
            var line = new List<Vector2>();
            foreach (var (x, y, from) in new[] { (frame.Right, frame.Y, 180), (frame.Right, frame.Bottom, 270), (frame.X, frame.Bottom, 0), (frame.X, frame.Y, 90) })
                for (var i = 0; i <= steps; i++) { var angle = Mathf.DegToRad(from - 90f * i / steps); line.Add(Pixel(x, y) - corner + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 9 * scale); }
            on.DrawPolyline([.. line, line[0]], ink, 2 * scale, true);
        }
        var (middle, radius, thin) = (Pixel(writing.Box.CentreX, writing.Box.Y + 50) - corner, 33 * scale, 1.5f * scale);
        foreach (var ring in new[] { 1, .93f, .62f, .56f, .16f }) on.DrawArc(middle, radius * ring, 0, Mathf.Tau, 64, ink, thin, true);
        for (var i = 0; i < 12; i++)
        {
            var turned = new Transform2D(i * Mathf.Pi / 6, middle);
            Vector2 At(float x, float y) => turned * (new Vector2(x, y) * radius);
            on.DrawColoredPolygon([At(-.055f, -.93f), At(.055f, -.93f), At(.055f, -.79f), At(-.055f, -.79f)], ink);
            foreach (var side in new[] { .22f, -.22f }) on.DrawPolyline([.. Enumerable.Range(0, 9).Select(step => Curve(At(0, -.56f), At(side, -.34f), At(0, -.16f), step / 8f))], ink, thin, true);
            on.DrawCircle(At(0, -.705f), radius * .045f, ink, antialiased: true);
        }
    }

    private static Vector2 Curve(Vector2 from, Vector2 over, Vector2 to, float part) => from.Lerp(over, part).Lerp(over.Lerp(to, part), part);

    /// <summary>Draws a writing as it is at its moment.</summary>
    public void Draw(CanvasItem on, PadSheet sheet)
    {
        var started = Stopwatch.GetTimestamp();
        if (_of.Writing == sheet.Writing && canvas.Parts?.Kit is { } kit)
        {
            if (sheet.Writing.Kind == PadWritingKind.Book) Book(on, sheet, kit); else Piled(on, sheet);
        }
        Milliseconds += Stopwatch.GetElapsedTime(started).TotalMilliseconds;
    }

    private void Put(CanvasItem on, int page, float strength = 1)
    {
        if (_leaves.TryGetValue(page, out var leaf)) on.DrawTextureRect(leaf.View.GetTexture(), leaf.Place, false, new(1, 1, 1, strength));
    }

    private void Book(CanvasItem on, PadSheet sheet, PadKit kit)
    {
        var cover = new List<PadMark>();
        PadPaper.Cover(cover, kit, sheet.Writing, sheet.Part);
        canvas.Paint(on, default, cover);
        Put(on, 2 * sheet.Under); Put(on, 2 * sheet.Upper + 1);
        if (sheet.Going is { Part: < 1 } going) { Put(on, 2 * going.Page, 1 - (float)going.Part); Put(on, 2 * going.Page + 1, 1 - (float)going.Part); }
        if (sheet.Air.Count == 0) return;
        var place = canvas.Box(sheet.Writing.Right);
        var bends = sheet.Air.Select(turn => (turn.Page, Bend: PadLeaves.Bent(turn.Over(sheet.Now), turn.Ahead(sheet.Now), sheet.Writing.Right.Width))).ToArray();
        foreach (var (_, bend) in bends) Shaded(on, place, bend);
        // At the right the page that was lifted first lies above, at the left the one that came last.
        foreach (var (page, bend) in bends.Reverse()) Bent(on, place, bend, page, right: true);
        foreach (var (page, bend) in bends) Bent(on, place, bend, page, right: false);
    }

    // The shade of a page in the air: at the right as far as the light from the left carries it, at the left only close under it.
    private void Shaded(CanvasItem on, Rect2 right, IReadOnlyList<PadBend> bend)
    {
        var (scale, width, top) = ((float)canvas.Place.Scale, right.Size.X, bend.Max(edge => edge.Z));
        var dark = Color.Color8(12, 7, 2) with { A = (float)(Shade * Math.Clamp(top / 140, 0, 1)) };
        if (dark.A <= 0) return;
        void Fall(float from, float to, float strong, float weak) => PadCanvas.Grade(on, new(Math.Min(from, to), right.Position.Y, Math.Abs(to - from), right.Size.Y), dark with { A = to > from ? strong : weak }, dark with { A = to > from ? weak : strong }, false);
        var (spine, far) = (right.Position.X, Math.Clamp((float)bend.Max(edge => edge.X + edge.Z * Cast) * scale, 0, width));
        if (far > 1) { Fall(spine, spine + far * .55f, dark.A, dark.A * .8f); Fall(spine + far * .55f, spine + far, dark.A * .8f, 0); }
        var low = (float)-bend.Min(edge => edge.X) * scale;
        if (low <= 1) return;
        var end = Math.Min(width, low + (30 + (float)top * .12f) * scale);
        var edge = Math.Min(low, end);
        Fall(spine, spine - edge, dark.A, dark.A); Fall(spine - edge, spine - end, dark.A, 0);
    }

    // Strip by strip from the spine outwards, which is also from below to above. The slope of a strip chooses its side and its light.
    private void Bent(CanvasItem on, Rect2 place, IReadOnlyList<PadBend> bend, int page, bool right)
    {
        if (!_leaves.TryGetValue(2 * page + 1, out var front) || !_leaves.TryGetValue(2 * page + 2, out var back)) return;
        var (spine, scale, count, middle) = (place.Position.X, canvas.Place.Scale, bend.Count - 1, place.GetCenter().Y);
        float At(PadBend edge) => (float)Math.Round(spine + edge.X * Away / (Away - edge.Z) * scale);
        for (var i = 0; i < count; i++)
        {
            var (a, b) = (At(bend[i]), At(bend[i + 1]));
            var (from, to) = (Math.Min(a, b), Math.Max(a, b));
            if (right) from = Math.Max(from, spine); else to = Math.Min(to, spine);
            if (to <= from) continue;
            var slope = bend[i + 1].Slope;
            var (larger, up) = ((float)(Away / (Away - (bend[i].Z + bend[i + 1].Z) / 2)), Math.Cos(slope) >= 0);
            var picture = (up ? front : back).View.GetTexture();
            var (high, strip) = (place.Size.Y * larger, (float)picture.GetWidth() / count);
            var box = new Rect2(from, middle - high / 2, to - from, high);
            on.DrawTextureRectRegion(picture, box, new(up ? i * strip : picture.GetWidth() - (i + 1) * strip, 0, strip, picture.GetHeight()));
            var light = (up ? 1 : -1) * (.46 * Math.Sin(slope) + .89 * Math.Cos(slope)) / .89 - 1;
            var strength = (float)(light > 0 ? Math.Min(.3, light * .55) : Math.Min(.68, -light * .62));
            if (strength > .012) on.DrawRect(box, (light > 0 ? Colors.White : Soot) with { A = strength });
        }
    }

    // Loose sheets lie on each other. The upper one is taken at its lower corner, drawn off to the right and put under the others; back the same way.
    private void Piled(CanvasItem on, PadSheet sheet)
    {
        var (writing, box) = (sheet.Writing, sheet.Writing.Box);
        var centre = Pixel(box.CentreX, box.CentreY);
        var scale = (float)canvas.Place.Scale;
        if (writing.Kind != PadWritingKind.Plaque && Math.Max(sheet.Page, sheet.Upper) < writing.Count - 1)
        {
            on.DrawSetTransformMatrix(new Transform2D(.006f, centre + new Vector2(3, 3) * scale) * new Transform2D(0, -centre));
            Put(on, Bare);
            on.DrawSetTransformMatrix(Transform2D.Identity);
        }
        var air = sheet.Air.Select(turn => (turn.Page, Over: turn.Over(sheet.Now))).ToArray();
        foreach (var (page, over) in air.Where(turn => turn.Over >= .5)) Fly(page, over);
        Put(on, sheet.Upper);
        if (sheet.Going is { Part: < 1 } going) Put(on, going.Page, 1 - (float)going.Part);
        foreach (var (page, over) in air.Where(turn => turn.Over < .5).Reverse()) Fly(page, over);

        void Fly(int page, double over)
        {
            if (!_leaves.TryGetValue(page, out var leaf)) return;
            var aside = Math.Sin(Math.PI * over);
            var away = new Vector2((float)(aside * (box.Width + 2 * Margin) * 1.02) * scale, 0);
            on.DrawSetTransformMatrix(new Transform2D((float)aside * .05f, centre + away) * new Transform2D(0, -centre));
            Curled(on, leaf, box, Corner * Math.Clamp(aside * 3, 0, 1) * Math.Clamp(1.6 - aside * 1.4, 0, 1));
            on.DrawSetTransformMatrix(Transform2D.Identity);
        }
    }

    // A sheet whose lower right corner is bent over: the sheet without it, and the corner folded back, seen from behind.
    private void Curled(CanvasItem on, Leaf leaf, PadBox box, double bend)
    {
        var (picture, place) = (leaf.View.GetTexture(), leaf.Place);
        if (bend < 2) { on.DrawTextureRect(picture, place, false); return; }
        Vector2 p = Pixel(box.Right - bend, box.Bottom), q = Pixel(box.Right, box.Bottom - bend * 1.3);
        var across = new Vector2(1.3f, 1).Normalized();
        var tip = Pixel(box.Right, box.Bottom) - across * (float)(2 * bend * 1.3 / Math.Sqrt(2.69) * canvas.Place.Scale);
        Vector2[] rest = [place.Position, new(place.End.X, place.Position.Y), new(place.End.X, q.Y), q, p, new(p.X, place.End.Y), new(place.Position.X, place.End.Y)];
        on.DrawColoredPolygon(rest, Colors.White, rest.Select(point => (point - place.Position) / place.Size).ToArray(), picture);
        var b = (float)(bend * canvas.Place.Scale);
        Vector2[] back = [.. Enumerable.Range(0, 9).Select(i => Curve(p, (p + tip) / 2 + new Vector2(-.05f, .06f) * b, tip, i / 8f)), .. Enumerable.Range(1, 8).Select(i => Curve(tip, (q + tip) / 2 - new Vector2(.05f, .02f) * b, q, i / 8f))];
        on.DrawColoredPolygon([.. back.Select(point => point + new Vector2(-3, 2) * (float)canvas.Place.Scale)], new(0, 0, 0, .3f));
        // From the fold to the tip: dark, a light ridge, and darker again.
        var fold = (p + q) / 2;
        Color Light(Vector2 point)
        {
            var part = Math.Clamp((point - fold).Dot(tip - fold) / (tip - fold).LengthSquared(), 0, 1);
            var light = part < .35f ? Mathf.Lerp(.5f, 1.05f, part / .35f) : Mathf.Lerp(1.05f, .74f, (part - .35f) / .65f);
            return new(light, light, light);
        }
        if (canvas.Parts?.Of("paper") is { } paper) on.DrawPolygon(back, back.Select(Light).ToArray(), back.Select(point => (point - tip) / paper.GetSize() + new Vector2(.05f, .5f)).ToArray(), paper);
    }
}
