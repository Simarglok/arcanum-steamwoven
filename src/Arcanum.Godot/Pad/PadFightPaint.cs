using Arcanum.Presentation.Pad;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>A body of the world as the marks of a fight need it.</summary>
/// <param name="Figure">Null: its picture shows nothing that could be marked.</param>
/// <param name="Foot">Where it stands, on the world's canvas.</param>
/// <param name="Texture">The texture it is drawn from, and <paramref name="Source"/> its part, in texels.</param>
/// <param name="Place">Where it is drawn.</param>
/// <param name="Light">The light it is drawn in.</param>
/// <param name="Opacity">How strong it is drawn itself.</param>
/// <param name="Item">The item that draws it; null outside of the world's canvas.</param>
internal sealed record PadFightBody(PadFightFigure? Figure, Vector2 Foot, Texture2D Texture, Rect2 Source, Rect2 Place, bool FlipX, bool FlipY, Color Light, float Opacity, AreaDrawItem? Item)
{
    /// <summary>How much of it is drawn at its left and its right edge: a wall before the hero is faded, whole or to one side.</summary>
    public Vector2 Fade { get; init; } = Vector2.One;
}

/// <summary>The darkness of target 28 around a foot.</summary>
internal sealed record PadFightDarkness(Vector2 Foot, PadDarkOval Oval, Vector3 Dark, Vector3 InnerColour, double Outer, double Inner)
{
    public Vector2 Middle => Foot - new Vector2(0, (float)Oval.Up);
    public Rect2 Box => new(Middle - new Vector2((float)Oval.Rx, (float)Oval.Ry), 2 * new Vector2((float)Oval.Rx, (float)Oval.Ry));
}

/// <summary>A node that paints over the picture of a body by a shader of its own. <c>UV</c> is the place in the picture in units, before it is turned over.</summary>
internal abstract partial class PadFightPaint : Node2D
{
    /// <summary>What every shader here begins with. <c>texel</c> is the body's own, clear outside of it.</summary>
    protected const string Body = """
        uniform sampler2D body : filter_nearest, repeat_disable;
        uniform vec4 source;
        uniform vec2 size;
        uniform float opacity;
        vec4 texel(vec2 q) {
            if (any(lessThan(q, vec2(0.0))) || any(greaterThanEqual(q, size))) return vec4(0.0);
            return texelFetch(body, ivec2(source.xy + q / size * source.zw), 0);
        }

        """;

    protected ShaderMaterial Ink { get; }
    private Vector2[] _points = [], _places = [];

    private protected PadFightPaint(Shader shader)
    {
        Material = Ink = new() { Shader = shader };
        Visible = false;
    }

    protected static Lazy<Shader> Made(string blend, string code) => new(() => new Shader { Code = $"shader_type canvas_item;\nrender_mode unshaded, {blend};\n{code}" });

    /// <summary>Lays the picture where the body is drawn, with so many units around it.</summary>
    protected void Lay(PadFightBody body, double opacity, float around = 0)
    {
        (Visible, Holds) = (true, true);
        Position = body.Foot;
        Ink.SetShaderParameter("body", body.Texture);
        Ink.SetShaderParameter("source", new Vector4(body.Source.Position.X, body.Source.Position.Y, body.Source.Size.X, body.Source.Size.Y));
        Ink.SetShaderParameter("size", body.Place.Size);
        Ink.SetShaderParameter("opacity", opacity * body.Opacity);
        var (from, size) = (body.Place.Position - body.Foot, body.Place.Size);
        Vector2[] corners = [new(-around, -around), new(size.X + around, -around), new(size.X + around, size.Y + around), new(-around, size.Y + around)];
        Vector2[] points = [.. corners.Select(corner => from + corner)], places = [.. corners.Select(corner => new Vector2(body.FlipX ? size.X - corner.X : corner.X, body.FlipY ? size.Y - corner.Y : corner.Y))];
        if (points.AsSpan().SequenceEqual(_points) && places.AsSpan().SequenceEqual(_places)) return;
        (_points, _places) = (points, places);
        QueueRedraw();
    }

    /// <summary>Nothing of it is shown, and it holds no picture of a map that may be left.</summary>
    public void Rest()
    {
        Visible = false;
        if (!Holds) return;
        Holds = false;
        Ink.SetShaderParameter("body", default);
    }

    /// <summary>The shader has the picture of a body.</summary>
    internal bool Holds { get; private set; }

    public override void _Draw() { if (_points.Length == 4) DrawPolygon(_points, [Colors.White], _places); }
}

/// <summary>Target 25: tint, sheen and fine lines inside the outline, and the gleam that crosses it.</summary>
internal sealed partial class PadFightFoil() : PadFightPaint(Code.Value)
{
    private const int MostStops = 8;
    private static readonly Lazy<Shader> Code = Made("blend_mix", Body + """
        uniform vec4 box;
        uniform vec3 wash;
        uniform float wash_strength;
        uniform vec3 sheen;
        uniform vec2 stops[8];
        uniform int stop_count;
        uniform vec3 hatch;
        uniform float hatch_strength;
        uniform float hatch_step;
        uniform float hatch_width;
        uniform vec3 gleam;
        uniform float gleam_strength;
        uniform float gleam_half;
        uniform float gleam_at;
        void over(inout vec3 c, inout float a, vec3 ink, float part) {
            float whole = part + a * (1.0 - part);
            if (whole > 0.0) c = (ink * part + c * a * (1.0 - part)) / whole;
            a = whole;
        }
        void fragment() {
            vec2 p = UV - box.xy;
            vec3 c = wash;
            float a = wash_strength;
            // Both run from the upper left corner to the lower right one.
            float along = clamp((p.x - box.z * 0.5 + box.w * 0.5 + p.y - box.w * 0.15 * 2.0) / (box.w * 1.4), 0.0, 1.0);
            float shine = stops[0].y;
            for (int i = 1; i < stop_count; i++) if (along >= stops[i - 1].x) shine = mix(stops[i - 1].y, stops[i].y, clamp((along - stops[i - 1].x) / (stops[i].x - stops[i - 1].x), 0.0, 1.0));
            over(c, a, sheen, shine);
            float line = p.x + p.y;
            float aside = abs(line - round(line / hatch_step) * hatch_step) * 0.70710678;
            over(c, a, hatch, hatch_strength * clamp((hatch_width * 0.5 - aside) / max(length(dFdx(UV)), 0.0001) + 0.5, 0.0, 1.0));
            if (gleam_strength > 0.0) over(c, a, gleam, gleam_strength * max(0.0, 1.0 - abs((p.x - box.z * 0.5 + box.w * 0.5 + p.y) / (2.0 * box.w) - gleam_at) / gleam_half));
            COLOR = vec4(c, a * texel(UV).a * opacity);
        }
        """);

    public void Show(PadFightBody body, PadFoilLook look, Func<string, Vector3> colour, PadFightPhase phase, double opacity)
    {
        var figure = body.Figure!;
        Lay(body, opacity);
        // The box of the figure in the picture, before it is turned over.
        var at = body.Foot - body.Place.Position + new Vector2((float)figure.Left, (float)figure.Top);
        var size = new Vector2((float)figure.Width, (float)figure.Height);
        if (body.FlipX) at.X = body.Place.Size.X - at.X - size.X;
        if (body.FlipY) at.Y = body.Place.Size.Y - at.Y - size.Y;
        Ink.SetShaderParameter("box", new Vector4(at.X, at.Y, size.X, size.Y));
        Ink.SetShaderParameter("wash", colour(look.Wash)); Ink.SetShaderParameter("wash_strength", look.WashOpacity);
        Ink.SetShaderParameter("sheen", colour(look.Sheen.Colour));
        var stops = look.Sheen.Stops.Take(MostStops).Select(stop => new Vector2((float)stop[0], (float)(stop[1] * (figure.Low ? look.Sheen.Beast : 1)))).ToArray();
        Ink.SetShaderParameter("stops", stops); Ink.SetShaderParameter("stop_count", stops.Length);
        Ink.SetShaderParameter("hatch", colour(look.Hatch.Colour)); Ink.SetShaderParameter("hatch_strength", look.Hatch.Opacity);
        Ink.SetShaderParameter("hatch_step", look.Hatch.Step); Ink.SetShaderParameter("hatch_width", look.Hatch.Width);
        // It crosses once when the target opens and once at each change, from outside of the figure to outside of it.
        double? run = phase.Run < 1 ? phase.Run : phase.Change < 1 ? phase.Change : null;
        Ink.SetShaderParameter("gleam", colour(look.Gleam.Colour)); Ink.SetShaderParameter("gleam_strength", run is null ? 0 : look.Gleam.Opacity);
        Ink.SetShaderParameter("gleam_half", look.Gleam.Width / 2); Ink.SetShaderParameter("gleam_at", -look.Gleam.Width + (1 + 2 * look.Gleam.Width) * (run ?? 0));
    }
}

/// <summary>One colour over a body, or its own picture added to itself, by which it gets lighter and keeps its colours.</summary>
internal sealed partial class PadFightGlaze(bool adds) : PadFightPaint((adds ? Adds : Lays).Value)
{
    private static readonly Lazy<Shader> Lays = Made("blend_mix", Body + "uniform vec3 colour;\nvoid fragment() { COLOR = vec4(colour, texel(UV).a * opacity); }");
    private static readonly Lazy<Shader> Adds = Made("blend_add", Body + "uniform vec3 colour;\nvoid fragment() { vec4 own = texel(UV); COLOR = vec4(own.rgb * colour, own.a * opacity); }");

    public void Show(PadFightBody body, Vector3 colour, double opacity)
    {
        Lay(body, opacity);
        Ink.SetShaderParameter("colour", colour);
    }
}

/// <summary>Target 26: the picture of the body once more, burnt into the ground from its foot, with an edge.</summary>
internal sealed partial class PadFightBurnt() : PadFightPaint(Code.Value)
{
    private static readonly Lazy<Shader> Code = Made("blend_mix", Body + """
        uniform vec3 burn;
        uniform vec3 edge;
        uniform float edge_width;
        uniform float hatch_step;
        uniform float hatch_width;
        uniform float hatch_strength;
        uniform vec2 foot;
        uniform vec2 clear;
        uniform float clear_from;
        uniform vec3 glow;
        uniform float glow_strength;
        vec4 at_point(vec2 q) {
            float here = texel(q).a;
            float beside = 0.0;
            for (int i = 0; i < 8; i++) { float turn = float(i) * 0.78539816; beside = max(beside, texel(q + edge_width * vec2(cos(turn), sin(turn))).a); }
            float rim = beside * (1.0 - here);
            vec3 c = mix(burn, edge, hatch_strength * step(mod(q.x, hatch_step), hatch_width));
            c = mix(c, edge, rim);
            float a = max(here, rim);
            a *= clamp((length((q - foot) / clear) - clear_from) / (1.0 - clear_from), 0.0, 1.0);
            float shines = rim * glow_strength;
            return vec4(mix(c, glow, shines), max(a, shines));
        }
        void fragment() {
            // Lying flat it is seen smaller than it is, so four points of the pixel are asked.
            vec2 x = dFdx(UV);
            vec2 y = dFdy(UV);
            vec4 sum = vec4(0.0);
            for (int i = 0; i < 4; i++) { vec4 one = at_point(UV + x * (float(i % 2) * 0.5 - 0.25) + y * (float(i / 2) * 0.5 - 0.25)); sum += vec4(one.rgb * one.a, one.a); }
            COLOR = vec4(sum.rgb / max(sum.a, 0.0001), sum.a * 0.25 * opacity);
        }
        """);

    public void Show(PadFightBody body, PadBurntLook look, (double X, double Y) lean, Func<string, Vector3> colour, string glow, double glows, double opacity)
    {
        var figure = body.Figure!;
        Lay(body, opacity, 4);
        // What stands over the foot lies to the side of it and below.
        Transform = new(Vector2.Right, new((float)lean.X, (float)lean.Y), body.Foot);
        var clear = figure.Low ? look.ClearFootBeast : look.ClearFoot;
        var foot = body.Foot - body.Place.Position;
        if (body.FlipX) foot.X = body.Place.Size.X - foot.X;
        if (body.FlipY) foot.Y = body.Place.Size.Y - foot.Y;
        Ink.SetShaderParameter("burn", colour(look.Burn)); Ink.SetShaderParameter("edge", colour(look.Edge)); Ink.SetShaderParameter("edge_width", look.EdgeWidth);
        Ink.SetShaderParameter("hatch_step", look.Hatch.Step); Ink.SetShaderParameter("hatch_width", look.Hatch.Width); Ink.SetShaderParameter("hatch_strength", look.Hatch.Opacity);
        Ink.SetShaderParameter("foot", foot); Ink.SetShaderParameter("clear", new Vector2((float)clear.Rx, (float)clear.Ry) * (float)figure.Grown); Ink.SetShaderParameter("clear_from", clear.From);
        Ink.SetShaderParameter("glow", colour(glow)); Ink.SetShaderParameter("glow_strength", glows);
    }
}

/// <summary>Target 28: the darkness, over the ground or only over the picture of one body.</summary>
internal sealed partial class PadFightDark(bool masked) : PadFightPaint((masked ? Masked : Plain).Value)
{
    private const string Dark = """
        uniform vec2 middle;
        uniform vec2 outer_radius;
        uniform vec2 inner_radius;
        uniform vec3 outer_colour;
        uniform vec3 inner_colour;
        uniform float outer_strength;
        uniform float inner_strength;
        varying vec2 place;
        void vertex() { place = VERTEX - middle; }
        vec4 dark() {
            float outer = outer_strength * max(0.0, 1.0 - length(place / outer_radius));
            float inner = inner_strength * max(0.0, 1.0 - length(place / inner_radius));
            float a = inner + outer * (1.0 - inner);
            return vec4((inner_colour * inner + outer_colour * outer * (1.0 - inner)) / max(a, 0.0001), a);
        }

        """;
    private static readonly Lazy<Shader> Plain = Made("blend_mix", Dark + "void fragment() { COLOR = dark(); }");
    private static readonly Lazy<Shader> Masked = Made("blend_mix", Body + Dark + """
        uniform vec2 fade;
        void fragment() {
            // What is seen through a faded body is dark already: see PadFightTargets.MaskPart.
            float seen = opacity * mix(fade.x, fade.y, clamp(UV.x / size.x, 0.0, 1.0));
            COLOR = dark() * vec4(1.0, 1.0, 1.0, texel(UV).a * seen * seen);
        }
        """);
    private Vector2 _size;

    /// <param name="part">How much of it is there.</param>
    public void Show(PadFightDarkness dark, double part, PadFightBody? body = null)
    {
        if (body is not null) { Lay(body, 1); Ink.SetShaderParameter("fade", body.FlipX ? new(body.Fade.Y, body.Fade.X) : body.Fade); }
        else
        {
            (Visible, Position) = (true, dark.Foot);
            if (_size != dark.Box.Size) { _size = dark.Box.Size; QueueRedraw(); }
        }
        Ink.SetShaderParameter("middle", dark.Middle - Position);
        Ink.SetShaderParameter("outer_radius", new Vector2((float)dark.Oval.Rx, (float)dark.Oval.Ry)); Ink.SetShaderParameter("inner_radius", new Vector2((float)dark.Oval.InnerX, (float)dark.Oval.InnerY));
        Ink.SetShaderParameter("outer_colour", dark.Dark); Ink.SetShaderParameter("inner_colour", dark.InnerColour);
        Ink.SetShaderParameter("outer_strength", dark.Outer * part); Ink.SetShaderParameter("inner_strength", dark.Inner * part);
        _up = (float)dark.Oval.Up;
    }

    private float _up;

    public override void _Draw() { if (masked) base._Draw(); else DrawRect(new(-_size / 2 - new Vector2(0, _up), _size), Colors.White); }
}
