using System.Globalization;
using Arcanum.Presentation.Pad;
using Arcanum.Session.Launcher;
using Arcanum.Simulation.Movement;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// Draws the marks of a fight that lie on the ground, from the picture of a turn and the chosen styles. It knows no game: it is told where the middle of a cell is, and its own place and scale bring that to the screen, so the fight draws by it
/// (as a child of the world's canvas, <see cref="TerrainCanvas.GroundMarks"/>) and a preview can too.
/// </summary>
/// <remarks>
/// The reach changes the ground below it without reading the screen: laying a colour over the ground, screen, multiply and add all turn a pixel d into d * m + a, and so does any chain of them. Two draws of one box do the whole of it, the first
/// multiplies by m, the second adds a (docs/ui/console-interface/fight-marks.md).
/// </remarks>
internal sealed partial class PadFightDrawer : Node2D
{
    private readonly ReachLayer _reach;
    private readonly WayLayer _way;
    private readonly PadFightTable _table = PadFightTable.Standard;
    private readonly PadFightTracks _tracks = new(PadFightTable.Standard.Motion);
    private FightMarksChoice _choice = FightMarksChoice.Workshop;
    private string _theme = PadThemes.Usual;
    private bool _moved;

    public PadFightDrawer()
    {
        (Name, Visible) = ("PadFightMarks", false);
        AddChild(_reach = new(_table));
        AddChild(_way = new(_table) { Name = "Way", TextureFilter = TextureFilterEnum.Linear });
    }

    /// <summary>Shows a picture, each frame with the time; null closes what is open.</summary>
    /// <param name="middle">Where the middle of a cell is, in the space of this node.</param>
    /// <param name="time">Milliseconds of a clock that only goes forward.</param>
    public void Show(PadFightPicture? picture, FightMarksChoice choice, string theme, Func<CellCoord, Vector2> middle, double time)
    {
        var changed = _tracks.Feed(picture, time) | !_choice.Equals(choice) | _theme != theme;
        (_choice, _theme) = (choice, theme);
        // The pixels of the screen for one unit.
        var sharper = _way.Sharpen(theme, choice[FightMark.Way], (GetViewport().GetFinalTransform() * GetGlobalTransformWithCanvas()).X.Length());
        // At rest nothing is set and nothing is drawn anew. The frame after the last one that moved shows the end.
        if (!changed && !_moved && !sharper) return;
        // Every style of the reach is drawn as 21 until the others are there (#7073); for the ways see PadWayStyle.Drawn.
        var reach = _tracks.Reach.At(time, _table.Lantern.Motion, _table.Motion, choice.Motion);
        var way = _tracks.Way.At(time, _way.Style.Motion, _table.Motion, choice.Motion);
        _moved = reach?.Phase.Moves == true || way?.Phase.Moves == true;
        Visible = reach is not null || way is not null;
        IReadOnlyList<CellCoord> under = _tracks.Way.Now is { } goes && _table.StepsBack("21", FightMark.Way, PadWayStyle.Drawn(choice[FightMark.Way])) ? goes.Cells : [];
        IReadOnlyList<CellCoord> area = _tracks.Area is { } taken && _table.StepsBack("21", FightMark.Area, choice[FightMark.Area]) ? taken.Cells : [];
        _reach.Show(reach, _tracks.Reach.Before, under, area, theme, middle);
        _way.Show(way, middle);
    }

    /// <summary>Nothing is shown from now on, and nothing fades.</summary>
    public void Clear()
    {
        if (!Visible && _tracks.Reach.Now is null && _tracks.Way.Now is null) return;
        _tracks.Clear();
        (Visible, _moved) = (false, false);
    }

    /// <summary>What is drawn now; null: nothing.</summary>
    internal (PadFightReach? Reach, PadFightWay? Way)? DrawnForSelfTest => Visible ? (_tracks.Reach.Now, _tracks.Way.Now) : null;

    private static Vector3 Of(PadColour colour) => new(colour.R / 255f, colour.G / 255f, colour.B / 255f);

    // Reach 21. One box over all cells, drawn twice; the numbers of the style are uniforms, the cells a small texture.
    private sealed partial class ReachLayer : Node2D
    {
        private const string Code = """
            shader_type canvas_item;
            render_mode unshaded, BLEND;
            uniform sampler2D cells : filter_nearest, repeat_disable;
            uniform ivec4 area;
            uniform vec2 cell_half;
            uniform float opacity = 1.0;
            uniform vec3 light;
            uniform float light_strength;
            uniform vec3 warmth;
            uniform float warmth_strength;
            uniform vec2 warmth_reach;
            uniform vec3 dark;
            uniform float dark_strength;
            uniform vec3 line;
            uniform float line_strength;
            uniform float line_width;
            uniform float line_step;
            uniform vec3 fresh;
            uniform float fresh_strength;
            uniform vec3 edge;
            uniform float edge_strength;
            uniform float edge_width;
            uniform float far_open;
            uniform float near_from;
            uniform float open_radius;
            varying vec2 place;
            vec4 cell(ivec2 at) { return any(lessThan(at, ivec2(0))) || any(greaterThanEqual(at, area.zw)) ? vec4(0.0) : texelFetch(cells, at, 0); }
            void vertex() { place = VERTEX; }
            // What the point does to the ground: times `m` and plus `a`. `over` lays a colour on it, `screen` lights it.
            void over(inout vec3 m, inout vec3 a, vec3 colour, float strength) { m *= 1.0 - strength; a = a * (1.0 - strength) + colour * strength; }
            void screen(inout vec3 m, inout vec3 a, vec3 colour, float strength) { m *= 1.0 - colour * strength; a = a * (1.0 - colour * strength) + colour * strength; }
            void at_point(vec2 p, float high, inout vec3 mul, inout vec3 add) {
                vec2 q = p / cell_half;
                vec2 chart = vec2(q.y - q.x, q.y + q.x) * 0.5;
                vec2 middle = round(chart);
                ivec2 texel = ivec2(middle) - area.xy;
                vec4 here = cell(texel);
                vec3 m = vec3(1.0);
                vec3 a = vec3(0.0);
                if (here.r > 0.0) {
                    float strength = here.g * opacity;
                    if (here.r > 0.75) {
                        float open = length(p * vec2(1.0, 2.0)) <= open_radius ? 1.0 : near_from;
                        screen(m, a, light, light_strength * strength * open);
                        vec2 away = p - vec2(middle.y - middle.x, middle.x + middle.y) * cell_half;
                        over(m, a, warmth, warmth_strength * strength * open * max(0.0, 1.0 - length(away / warmth_reach)));
                    } else {
                        over(m, a, dark, dark_strength * strength * far_open);
                        float aside = abs(p.y - round(p.y / line_step) * line_step);
                        over(m, a, line, line_strength * strength * far_open * clamp((line_width * 0.5 - aside) / high + 0.5, 0.0, 1.0));
                    }
                    over(m, a, fresh, fresh_strength * here.b * opacity);
                    if (here.a > 0.0) {
                        // The outer edge stays where the rest steps back. Two sides of a cell are as far apart as its height over the corner allows.
                        float apart = 2.0 * cell_half.x * cell_half.y / length(cell_half);
                        vec2 in_cell = chart - middle;
                        ivec2 side = ivec2(sign(in_cell));
                        vec2 to_side = (0.5 - abs(in_cell)) * apart;
                        bool lined = to_side.x < edge_width && cell(texel + ivec2(side.x, 0)).r == 0.0 || to_side.y < edge_width && cell(texel + ivec2(0, side.y)).r == 0.0;
                        if (lined) over(m, a, edge, edge_strength * opacity);
                    }
                }
                mul += m;
                add += a;
            }
            void fragment() {
                // Four points of the pixel, so that edges and fine lines are smooth.
                vec2 x = dFdx(place);
                vec2 y = dFdy(place);
                // Each of them stands for a quarter of the pixel's height, of which a fine line may cover a part.
                float high = length(y) * 0.25;
                vec3 mul = vec3(0.0);
                vec3 add = vec3(0.0);
                at_point(place + 0.125 * x + 0.375 * y, high, mul, add);
                at_point(place - 0.375 * x + 0.125 * y, high, mul, add);
                at_point(place - 0.125 * x - 0.375 * y, high, mul, add);
                at_point(place + 0.375 * x - 0.125 * y, high, mul, add);
                COLOR = vec4(RESULT * 0.25, 1.0);
            }
            """;
        private readonly PadFightTable _table;
        private readonly Node2D[] _passes;
        private readonly ShaderMaterial[] _materials;
        private (PadFightReach Reach, PadFightReach? Before, IReadOnlyList<CellCoord> Way, IReadOnlyList<CellCoord> Area)? _mapOf;
        private ImageTexture? _cells;
        private Rect2 _box;

        public ReachLayer(PadFightTable table)
        {
            (Name, _table) = ("Reach", table);
            _materials = [.. new[] { ("blend_mul", "mul"), ("blend_add", "add") }.Select(pass => new ShaderMaterial { Shader = new() { Code = Code.Replace("BLEND", pass.Item1, StringComparison.Ordinal).Replace("RESULT", pass.Item2, StringComparison.Ordinal) } })];
            _passes = [.. _materials.Select(material => new Node2D { Material = material })];
            foreach (var pass in _passes) { AddChild(pass); pass.Draw += () => pass.DrawRect(_box, Colors.White); }
            var look = table.Lantern;
            Set("cell_half", new Vector2((float)table.HalfWidth, (float)table.HalfHeight));
            Set("warmth_strength", look.Near.WarmthOpacity); Set("warmth_reach", new Vector2((float)look.Near.WarmthX, (float)look.Near.WarmthY));
            Set("dark_strength", look.Far.DarkOpacity); Set("line_strength", look.Far.LineOpacity); Set("line_width", look.Far.LineWidth); Set("line_step", look.Far.LineStep);
            Set("edge_strength", look.QuietEdge.Opacity); Set("edge_width", look.QuietEdge.Width);
        }

        private void Set(string name, Variant value) { foreach (var material in _materials) material.SetShaderParameter(name, value); }

        public void Show((PadFightReach What, PadFightPhase Phase)? shown, PadFightReach? before, IReadOnlyList<CellCoord> way, IReadOnlyList<CellCoord> area, string theme, Func<CellCoord, Vector2> middle)
        {
            Visible = shown is not null;
            if (shown is not { } now) return;
            var ((reach, phase), look) = (now, _table.Lantern);
            Position = middle(reach.Hero);
            if (_mapOf is not { } made || !ReferenceEquals(made.Reach, reach) || !ReferenceEquals(made.Before, before) || !made.Way.SequenceEqual(way) || !made.Area.SequenceEqual(area))
            {
                _mapOf = (reach, before, way, area);
                var map = PadReachMap.Of(reach, before, way, area, _table.QuietRest);
                using HeldImage image = Image.CreateFromData(map.Width, map.Height, false, Image.Format.Rgba8, map.Pixels);
                if (_cells is { } old && old.GetWidth() == map.Width && old.GetHeight() == map.Height) old.Update(image);
                else { _cells = ImageTexture.CreateFromImage(image); Set("cells", _cells); }
                Set("area", new Vector4I(map.X, map.Y, map.Width, map.Height));
                var box = map.Box(_table);
                _box = new((float)box.X, (float)box.Y, (float)box.Width, (float)box.Height);
                foreach (var pass in _passes) pass.QueueRedraw();
            }
            Vector3 Ink(string name) => Of(_table.Colour(theme, name));
            Set("light", Ink(look.Near.Light)); Set("light_strength", _table.LightOfGround(theme)); Set("warmth", Ink(look.Near.Warmth));
            Set("dark", Ink(look.Far.Dark)); Set("line", Ink(look.Far.Line)); Set("fresh", Ink("lit")); Set("edge", Ink(look.QuietEdge.Colour));
            Set("opacity", phase.Opacity);
            // The light opens from the hero; what it has not reached yet is lit in part already.
            Set("near_from", phase.Run < 1 ? look.OpenFrom : 1); Set("open_radius", look.OpenRadius * phase.Open);
            Set("far_open", look.FarFrom + (1 - look.FarFrom) * phase.Open);
            Set("fresh_strength", look.ChangeLight * (1 - phase.Change));
        }
    }

    // Each tick, dash or sign of a way is a small picture, made once for the size it is seen at; a soft shadow lies under them as one strip.
    private sealed partial class WayLayer(PadFightTable table) : Node2D
    {
        // A picture is made larger than it is seen, as a tick may lie at any angle.
        private const double Finer = 2, Coarsest = .5, Finest = 8;
        private readonly Dictionary<PadFightGlyph, ImageTexture> _made = [];
        private (string Theme, string Style) _look;
        private double _detail;
        private IReadOnlyList<PadFightStamp> _stamps = [];
        private PadFightShade? _shade;

        public PadWayStyle Style { get; private set; } = PadWayStyle.Of(table, PadThemes.Usual, FightMarksChoice.Workshop[FightMark.Way]);

        /// <summary>True when the pictures are to be made anew.</summary>
        public bool Sharpen(string theme, string style, double detail)
        {
            // Steps of a quarter, so that a zoom that glides does not make them in every frame.
            var step = Math.Clamp(Math.Ceiling(detail * 4) / 4, Coarsest, Finest);
            if (_look == (theme, style) && _detail == step) return false;
            if (_look != (theme, style)) Style = PadWayStyle.Of(table, theme, style);
            (_look, _detail) = ((theme, style), step);
            foreach (var texture in _made.Values) texture.Dispose();
            _made.Clear();
            QueueRedraw();
            return true;
        }

        public void Show((PadFightWay What, PadFightPhase Phase)? shown, Func<CellCoord, Vector2> middle)
        {
            Visible = shown is not null;
            if (shown is not { } now) return;
            Position = middle(now.What.Cells[0]);
            (_stamps, _shade) = (Style.Stamps(now.What, now.Phase), Style.Shade(now.What, now.Phase));
            QueueRedraw();
        }

        public override void _Draw()
        {
            if (_shade is { } shade) Strip(shade);
            foreach (var stamp in _stamps)
            {
                if (Picture(stamp.Glyph) is not { } picture) continue;
                DrawSetTransform(new((float)stamp.X, (float)stamp.Y), (float)stamp.Turn, Vector2.One * (float)stamp.Scale);
                var size = new Vector2((float)stamp.Glyph.Width, (float)stamp.Glyph.Height);
                DrawTextureRect(picture, new(-size / 2, size), false, new(1, 1, 1, (float)stamp.Opacity));
            }
        }

        // Four rows of points along the line: outside, where the shadow is whole, and the same on the other side. One strip, so that no part of it lies over another.
        private void Strip(PadFightShade shade)
        {
            var line = shade.Line.Select(point => new Vector2((float)point.X, (float)point.Y)).ToArray();
            if (line.Length < 2) return;
            float[] rows = [(float)(shade.Width + shade.Soft) / 2, (float)(shade.Width - shade.Soft) / 2, (float)(shade.Soft - shade.Width) / 2, (float)-(shade.Width + shade.Soft) / 2];
            var (points, inks, indices) = (new Vector2[4 * line.Length], new Color[4 * line.Length], new List<int>());
            var ink = Color.Color8(shade.Colour.R, shade.Colour.G, shade.Colour.B);
            for (var i = 0; i < line.Length; i++)
            {
                var (before, after) = (i > 0 ? (line[i] - line[i - 1]).Normalized() : default, i < line.Length - 1 ? (line[i + 1] - line[i]).Normalized() : default);
                var aside = (before + after).Normalized().Orthogonal();
                for (var row = 0; row < 4; row++)
                {
                    points[4 * i + row] = line[i] + aside * rows[row];
                    inks[4 * i + row] = ink with { A = row is 1 or 2 && i > 0 && i < line.Length - 1 ? (float)shade.Opacity : 0 };
                    if (i > 0 && row > 0) { var at = 4 * i + row; indices.AddRange([at - 5, at - 4, at, at - 5, at, at - 1]); }
                }
            }
            RenderingServer.CanvasItemAddTriangleArray(GetCanvasItem(), [.. indices], points, inks);
        }

        private ImageTexture? Picture(PadFightGlyph glyph)
        {
            if (_made.TryGetValue(glyph, out var made)) return made;
            using HeldImage image = new Image();
            if (image.Value.LoadSvgFromString(glyph.Svg, (float)(_detail * Finer)) is var error && error != Error.Ok)
            {
                GD.PushError(string.Create(CultureInfo.InvariantCulture, $"A mark of the fight is not drawn ({error})."));
                return null;
            }
            return _made[glyph] = ImageTexture.CreateFromImage(image);
        }
    }
}
