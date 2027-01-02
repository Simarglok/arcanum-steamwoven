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
    private readonly PadFightDark _dark = new(masked: false) { Name = "Dark" };
    private readonly ReachLayer _reach;
    private readonly PadFightBurnt _shadow = new() { Name = "SecondShadow" };
    private readonly PadFightStamps _way = new() { Name = "Way" };
    private PadWayStyle _wayStyle;
    private PadFightSpells _spells;
    private readonly PadFightTable _table = PadFightTable.Standard;
    private readonly PadFightTracks _tracks = new(PadFightTable.Standard.Motion);
    private FightMarksChoice _choice = FightMarksChoice.Workshop;
    private string _theme = PadThemes.Usual;
    private bool _moved;

    public PadFightDrawer()
    {
        (Name, Visible) = ("PadFightMarks", false);
        (_wayStyle, _spells) = (PadWayStyle.Of(_table, _theme, _choice[FightMark.Way]), new(_table, _theme));
        foreach (var layer in new Node2D[] { _dark, _reach = new(_table), _shadow, _way }) AddChild(layer);
    }

    /// <summary>What the marks put at the bodies; they go among them where <see cref="IPadFightScene"/> places them.</summary>
    internal PadFightBodies Bodies { get; } = new();

    /// <summary>Shows a picture, each frame with the time; null closes what is open.</summary>
    /// <param name="middle">Where the middle of a cell is, in the space of this node.</param>
    /// <param name="time">Milliseconds of a clock that only goes forward.</param>
    /// <param name="scene">Knows the bodies; without it nothing is drawn at them.</param>
    /// <param name="blade">Where the plate stands to the blade of target 29.</param>
    public void Show(PadFightPicture? picture, FightMarksChoice choice, string theme, Func<CellCoord, Vector2> middle, double time, IPadFightScene? scene = null, PadBladeSide blade = default)
    {
        var another = !_choice.Equals(choice) || _theme != theme;
        var changed = _tracks.Feed(picture, time) | another | _blade != blade;
        (_choice, _theme, _scene, _blade) = (choice, theme, scene, blade);
        if (another) (_wayStyle, _spells) = (PadWayStyle.Of(_table, theme, choice[FightMark.Way]), new(_table, theme));
        // The pixels of the screen for one unit.
        var detail = (GetViewport().GetFinalTransform() * GetGlobalTransformWithCanvas()).X.Length();
        var sharper = _way.Sharpen(theme + choice[FightMark.Way], detail) | Bodies.Over.Sharpen(theme + choice[FightMark.Spell], detail);
        var was = (_target, _spell);
        _target = _tracks.Target.At(time, PadFightTargets.MotionOf(_table, choice[FightMark.Target]), _table.Motion, choice.Motion);
        _spell = choice[FightMark.Spell] == "32" ? _tracks.Spell.At(time, _table.Sigils.Motion, _table.Motion, choice.Motion) : _tracks.Spell.At(time, _table.Transfer.Motion, _table.Motion, choice.Motion, _table.Transfer.Idle);
        // At rest nothing is set and nothing is drawn anew. The frame after the last one that moved shows the end.
        if (!changed && !_moved && !sharper && was == (_target, _spell)) return;
        // Every style of the reach is drawn as 21 until the others are there (#7073); for the ways see PadWayStyle.Drawn.
        var reach = _tracks.Reach.At(time, _table.Lantern.Motion, _table.Motion, choice.Motion);
        var way = _tracks.Way.At(time, _wayStyle.Motion, _table.Motion, choice.Motion);
        _moved = reach?.Phase.Moves == true || way?.Phase.Moves == true || _target?.Phase.Moves == true || _spell?.Phase.Moves == true;
        Visible = reach is not null || way is not null || _target is not null || _spell is not null;
        IReadOnlyList<CellCoord> under = _tracks.Way.Now is { } goes && _table.StepsBack("21", FightMark.Way, PadWayStyle.Drawn(choice[FightMark.Way])) ? goes.Cells : [];
        IReadOnlyList<CellCoord> area = _tracks.Area is { } taken && _table.StepsBack("21", FightMark.Area, choice[FightMark.Area]) ? taken.Cells : [];
        var light = _tracks.Target.Now is { Aside: PadFightAside.None } && choice[FightMark.Target] == PadFightTargets.Darkroom ? _table.LightUnderDarkroom : 1;
        _reach.Show(reach, _tracks.Reach.Before, under, area, theme, middle, light);
        _way.Visible = way is not null;
        if (way is { } open) { _way.Position = middle(open.What.Cells[0]); _way.Show(_wayStyle.Stamps(open.What, open.Phase), _wayStyle.Shade(open.What, open.Phase)); }
        Follow(middle);
    }

    private IPadFightScene? _scene;
    private PadBladeSide _blade;
    private (PadFightTarget What, PadFightPhase Phase)? _target;
    private (PadFightSpell What, PadFightPhase Phase)? _spell;

    /// <summary>How far the picture in the plate is: it opens and changes with the target, or with a spell where there is only that.</summary>
    internal PadFightPhase PhaseOfPlate => _target?.Phase ?? _spell?.Phase ?? PadFightPhase.Rest;

    /// <summary>What the last target is drawn in, and what a preview says of it; empty without one.</summary>
    internal (string Style, string Says) DrawnTarget { get; private set; } = (string.Empty, string.Empty);

    /// <summary>The bodies were drawn anew: what is drawn at them goes with their pictures.</summary>
    internal void Follow(Func<CellCoord, Vector2> middle)
    {
        Bodies.Begin();
        (_dark.Visible, _shadow.Visible, DrawnTarget) = (false, false, (string.Empty, string.Empty));
        if (_scene is not { } scene) { End(); return; }
        List<PadFightStamp> stamps = [];
        IReadOnlyList<PadFightStroke> lines = [];
        // One that is meant and that nothing draws now has a place still, and the blade; one that fades is only where it is drawn.
        if (_target is { } aimed && scene.Body(aimed.What.Name) is var body && (body is not null || _tracks.Target.Now is not null))
        {
            DrawnTarget = PadFightTargets.Drawn(_choice[FightMark.Target], body?.Figure);
            var (style, phase) = (DrawnTarget.Style, aimed.Phase);
            var strength = phase.Opacity * _table.Strength(style, aimed.What.Aside);
            if (strength > 0) { if (style == PadFightTargets.Blade || body is null) Blade(body?.Foot ?? middle(aimed.What.Cell), body?.Figure, phase, strength); else At(scene, style, body, phase, strength); }
        }
        if (_spell is { } cast)
        {
            var (what, phase) = cast;
            var receiver = scene.Body(what.Name);
            var (foot, figure) = (receiver?.Foot ?? middle(what.Cell), receiver?.Figure ?? PadFightFigure.Man);
            var hand = middle(what.From) - foot;
            var over = _spells.Over(_choice[FightMark.Spell], what.Friend, figure, what.Cell == what.From ? null : (hand.X + (hand.X <= 0 ? _table.Hand.Right : _table.Hand.Left), hand.Y - _table.Hand.Up), phase);
            Bodies.Over.Position = foot;
            stamps.AddRange(over.Stamps);
            lines = over.Lines;
            if (receiver is { Figure: not null } seen && _choice[FightMark.Spell] == "33")
                Bodies.Tint(seen, Of(_table.Colour(_theme, (what.Friend ? _table.SpellFriend : _table.SpellFoe).Colour)), phase.Opacity * (what.Friend ? _table.Transfer.TintFriend : _table.Transfer.TintFoe));
            // The picture in the plate of one who is helped goes with a lighter body, as that of a foe does.
            if (receiver is { Figure: not null } helped && what.Friend && what.Cell != what.From && _choice[FightMark.Target] == PadFightTargets.Tintype) Bodies.Brighten(helped, _table.Tintype.Brighter * phase.Opacity);
        }
        Bodies.Over.Visible = stamps.Count > 0;
        if (Bodies.Over.Visible) Bodies.Over.Show(stamps, null, lines);
        End();
        scene.Place(Bodies);

        void End() { Bodies.End(); if (!_shadow.Visible) _shadow.Rest(); }

        void Blade(Vector2 foot, PadFightFigure? figure, PadFightPhase phase, double strength)
        {
            if (_blade == PadBladeSide.InPlate) return;
            Bodies.Over.Position = foot;
            stamps.Add(PadFightTargets.BladeStamp(_table, _theme, figure, _blade == PadBladeSide.Right, phase, strength));
        }

        void At(IPadFightScene scene, string style, PadFightBody body, PadFightPhase phase, double strength)
        {
            switch (style)
            {
                case PadFightTargets.Foil: Bodies.Foil(body, _table.Foil, name => Of(_table.Colour(_theme, name)), phase, strength); break;
                case PadFightTargets.Tintype: Bodies.Brighten(body, _table.Tintype.Brighter * strength); break;
                case PadFightTargets.Burnt:
                    _shadow.Visible = true;
                    _shadow.Show(body, _table.Burnt, PadFightTargets.Lean(_table, body.Figure!, phase.Open, body.Figure!.Low && scene.Crowded(body)), name => Of(_table.Colour(_theme, name)), _table.Motion.Glow, 1 - phase.Change, strength);
                    break;
                case PadFightTargets.Darkroom:
                    var look = _table.Darkroom;
                    var comes = look.DarkFrom + (1 - look.DarkFrom) * Math.Min(phase.Open, phase.Change);
                    var dark = new PadFightDarkness(body.Foot, PadFightTargets.Oval(_table, body.Figure!), Of(_table.Colour(_theme, look.Dark)), Of(_table.Colour(_theme, look.InnerColour)), look.Outer, look.Inner);
                    _dark.Visible = true;
                    _dark.Show(dark, strength * comes);
                    Bodies.Darken(body, dark, strength * comes * look.OverMarks, scene.Before(body, dark.Box));
                    Bodies.Brighten(body, look.Brighter * strength * comes);
                    break;
            }
        }
    }

    /// <summary>The target fell or is gone: nothing of it is drawn from this moment on.</summary>
    internal void DropTarget()
    {
        _tracks.DropTarget();
        // The ground under the darkness of 28 is lit again by the next picture, also where that has nothing else new.
        (_target, _moved) = (null, true);
        Follow(ViewerPadWorld.Middle);
    }

    /// <summary>The part of its light the reach is drawn with.</summary>
    internal double LitForSelfTest => _reach.Lit;

    /// <summary>The second shadow, which lies on the ground and not among the bodies.</summary>
    internal PadFightPaint Shadow => _shadow;

    /// <summary>Nothing is shown from now on, and nothing fades.</summary>
    public void Clear()
    {
        if (!Visible && _tracks is { Reach.Now: null, Way.Now: null, Target.Now: null, Spell.Now: null }) return;
        _tracks.Clear();
        (Visible, _moved, _target, _spell, _scene, DrawnTarget) = (false, false, null, null, null, (string.Empty, string.Empty));
        Bodies.Begin(); Bodies.End(); _shadow.Rest();
        Bodies.Over.Visible = false;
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

        /// <summary>The part of its light it was drawn with last.</summary>
        public double Lit { get; private set; } = 1;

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

        public void Show((PadFightReach What, PadFightPhase Phase)? shown, PadFightReach? before, IReadOnlyList<CellCoord> way, IReadOnlyList<CellCoord> area, string theme, Func<CellCoord, Vector2> middle, double lit)
        {
            (Visible, Lit) = (shown is not null, lit);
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
            Set("light", Ink(look.Near.Light)); Set("light_strength", _table.LightOfGround(theme) * lit); Set("warmth", Ink(look.Near.Warmth));
            Set("dark", Ink(look.Far.Dark)); Set("line", Ink(look.Far.Line)); Set("fresh", Ink("lit")); Set("edge", Ink(look.QuietEdge.Colour));
            Set("opacity", phase.Opacity);
            // The light opens from the hero; what it has not reached yet is lit in part already.
            Set("near_from", phase.Run < 1 ? look.OpenFrom : 1); Set("open_radius", look.OpenRadius * phase.Open);
            Set("far_open", look.FarFrom + (1 - look.FarFrom) * phase.Open);
            Set("fresh_strength", look.ChangeLight * (1 - phase.Change));
        }
    }
}
