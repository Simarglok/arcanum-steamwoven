using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>The player's settings of the bottom strip's glow and smooth levels (<see cref="HdEffects"/>): they count only while the glow is on and the HD option is too. (ARC-UI-5807, ARC-UI-6538)</summary>
public static class StripGlow
{
    /// <summary>The glow and the HD option are both on.</summary>
    public static bool On { get; private set; }

    /// <summary>A new level is reached on a way, not at once.</summary>
    public static bool Smooth => On && Effects.SmoothLevels;

    /// <summary>The lit parts move. (ARC-UI-6780)</summary>
    public static bool Alive => On && Effects.Animation;

    /// <summary>The seconds the moving strip is drawn at; null: the time of the frames. A check sets it to draw the same picture again.</summary>
    internal static Func<double>? Clock { get; set; }

    public static HdEffects Effects { get; private set; } = HdEffects.Defaults;

    /// <summary>Raised on the main thread after a setting changed.</summary>
    public static event Action? Changed;

    /// <summary>Follows the settings; called once a frame, so it does nothing while nothing changed.</summary>
    public static void Configure(HdEffects effects, bool hd)
    {
        var on = hd && effects.Glow;
        if (On == on && (ReferenceEquals(Effects, effects) || Effects == effects)) return;
        (On, Effects) = (on, effects);
        Changed?.Invoke();
    }
}

/// <summary>
/// The light of the columns and the burning tubes on the kit's strip (<see cref="StripGlowRules"/>): a shader on the view that draws the strip raises each pixel by the light that falls on it times the pixel's own colour (the blue of the fatigue column raises blue alone, up to a limit), so
/// brass, glass and grain show in the light and black stays black. Nothing lies over the strip: what stands on it (numbers, icons, buttons, rings, the message window's text) is drawn by other views and is not lit.
/// The vials' own views have it too, for the empty glass over the liquid; the liquid itself keeps its pixels (a living one is a view of its own over the glass, <see cref="AreaLiquidView"/>). The shader's numbers are written only when one of them changed; without light the view has no shader. (ARC-UI-5807)
/// </summary>
internal sealed class AreaStripGlow
{
    private const string Code = """
        shader_type canvas_item;
        const int TUBES = 10;
        uniform float unit = 1.0;                 // device pixels a unit
        uniform vec4 column[2];                   // the liquids, health and fatigue: left, top, right, bottom, device pixels
        uniform vec3 health_light;                // colour times strength; black: no light
        uniform float fatigue_light;              // the strength of the blue; 0: no light
        uniform vec4 tube[TUBES];
        uniform float tube_light[TUBES];
        uniform vec3 tube_colour = vec3(0.0);
        uniform vec4 column_shape;                // soft, reach (columns), soft, reach (tubes), units
        uniform vec2 origin = vec2(0.0);          // where the view's corner lies, and its device pixels a unit of its own
        uniform float view_scale = 1.0;
        uniform bool liquid_kept = false;         // the view draws the liquid too: its pixels stay
        varying vec2 at;
        void vertex() { at = origin + VERTEX * view_scale; }
        // StripGlowRules.Light: x is the distance beside the line, y the place along it.
        float line(vec2 p, float from, float to, float soft, float reach) {
            float beside = max(p.x, 0.0);
            float near = max(0.0, 1.0 - length(vec2(beside, max(max(from - p.y, p.y - to), 0.0))) / reach);
            if (near <= 0.0) return 0.0;
            float r = beside + soft;
            vec2 ends = vec2(to, from) - p.y;
            vec2 side = ends / sqrt(r * r + ends * ends);
            return (side.x - side.y) * 0.5 * soft / r * near * near;
        }
        void fragment() {
            vec3 light = vec3(0.0);
            bool in_liquid = false;
            float blue = 0.0;
            for (int i = 0; i < 2; i++) {
                if (i == 0 ? health_light == vec3(0.0) : fatigue_light <= 0.0) continue;
                vec4 c = column[i];
                if (liquid_kept && at.y >= c.y && at.x >= c.x && at.x <= c.z) in_liquid = true;
                float falls = line(vec2(max(c.x - at.x, at.x - c.z), at.y) / unit, c.y / unit, c.w / unit, column_shape.x, column_shape.y);
                if (i == 0) light = health_light * falls; else blue = fatigue_light * falls;
            }
            float tubes = 0.0;
            for (int i = 0; i < TUBES; i++) {
                if (tube_light[i] <= 0.0) continue;
                vec4 t = tube[i];
                tubes += tube_light[i] * line(vec2(max(t.y - at.y, at.y - t.w), at.x) / unit, t.x / unit, t.z / unit, column_shape.z, column_shape.w);
            }
            light += tube_colour * tubes;
            if (light != vec3(0.0) && !in_liquid) {
                // About linear light: squared, raised, back. A third of what comes back has the light's own colour (varnish and polish), the rest the material's; close to the light a part of the material's
                // colour gives way. What is bright already is raised less and never cut, so the grain and the relief stay.
                float peak = max(light.r, max(light.g, light.b));
                vec3 own = COLOR.rgb * COLOR.rgb;
                vec3 back = light * mix(own, vec3(dot(own, vec3(0.30, 0.59, 0.11))), 0.35);
                own *= mix(vec3(1.0), light / peak, 0.25 * (1.0 - exp(-0.6 * peak)));
                vec3 room = max(1.0 - own, vec3(0.001));
                COLOR.rgb = sqrt(own + room * (1.0 - exp(-back / room)));
            }
            if (blue > 0.0 && !in_liquid) {
                // Red and green stay. Warm material (brass, wood) takes blue only up to a limit about the brass's own green, so it stays warm and a bright edge is not raised at all; a neutral one (steel, glass) takes more
                // the brighter it is, black none.
                vec3 own = COLOR.rgb * COLOR.rgb;
                float neutral = smoothstep(0.3, 0.95, min(own.r, min(own.g, own.b)) / max(max(own.r, max(own.g, own.b)), 1e-6));
                float limit = min(0.42 * (1.0 - exp(-COLOR.g / 0.06)) + neutral * COLOR.g, 1.0);
                COLOR.b = sqrt(own.b + max(limit * limit - own.b, 0.0) * (1.0 - exp(-blue)));
            }
        }
        """;

    private readonly CanvasItem _strip;
    private readonly double[] _levels = new double[2];
    private readonly float[] _tubes = new float[StripGlowRules.Tubes.Count];
    private (float R, float G, float B) _health = StripGlowRules.Health;
    private (Vector2 Origin, float Unit)? _place;
    private ShaderMaterial? _material;
    private Shader? _shader;
    private readonly List<(AreaVialGauge View, ShaderMaterial Material)> _vials = [];
    // The lights as the shader has them at rest, and what the movement makes of each; the tubes' own are in _tubes.
    private Vector3 _healthLight;
    private float _fatigueLight;
    private static readonly StringName HealthLightName = "health_light", FatigueLightName = "fatigue_light", TubeLightName = "tube_light";

    public AreaStripGlow(CanvasItem strip)
    {
        _strip = strip;
        strip.AddChild(Life);
        Life.Beat += Move;
    }

    /// <summary>The beat of the moving parts. (ARC-UI-6780)</summary>
    internal AreaStripLife Life { get; } = new();

    /// <summary>The parts move: the kit's strip is drawn and the settings ask for it.</summary>
    internal bool Alive => StripGlow.Alive && _place is { Unit: > 0 };

    /// <summary>Whether the parts move has changed, or where the strip lies.</summary>
    internal event Action? Turned;

    /// <summary>Where the strip lies, for the parts that move on it.</summary>
    internal (Vector2 Origin, float Unit) At => _place ?? (Vector2.Zero, 1);
    private Transform2D[] _vialsAt = [];

    /// <summary>How often the shader's numbers were written, for the self-test: it stands still at rest.</summary>
    internal long Writes { get; private set; }

    /// <summary>The levels and the tubes as lit now, for the self-test.</summary>
    internal (double Health, double Fatigue, IReadOnlyList<float> Tubes, bool Shown) State => (_levels[0], _levels[1], _tubes, _strip.Material is not null);

    /// <summary>Where the kit's bottom strip lies (its corner and the device pixels a unit), or null while the kit does not draw it.</summary>
    internal void Place((Vector2 Origin, float Unit)? place)
    {
        if (_place == place) return;
        _place = place;
        Write();
        Turned?.Invoke();
    }

    /// <summary>The heights of the two liquids as drawn, in units.</summary>
    internal void Columns(double health, bool poisoned, double fatigue)
    {
        var colour = poisoned ? StripGlowRules.Poisoned : StripGlowRules.Health;
        if (_levels[0] == health && _levels[1] == fatigue && _health == colour) return;
        (_levels[0], _levels[1], _health) = (health, fatigue, colour);
        Write();
    }

    /// <summary>How far each tube burns, 0 to 1.</summary>
    internal void Tubes(IReadOnlyList<float> tubes)
    {
        var changed = false;
        for (var i = 0; i < _tubes.Length; i++)
        {
            var burns = tubes[i];
            changed |= _tubes[i] != burns;
            _tubes[i] = burns;
        }
        if (!changed) return;
        // The flicker of a moving strip writes the lamps' numbers alone, and nothing while the lamps give no light.
        if (!Alive || _burning != (StripGlow.Effects.Lamps && _tubes.Any(burns => burns > 0)) || _burning && _strip.Material is null) Write();
        else if (_burning) _material!.SetShaderParameter(TubeLightName, _tubes);
    }

    private bool _burning;

    // The columns' light at this moment.
    private void Move(double now, double _)
    {
        var (parts, factors) = (StripGlow.Effects, new double[2]);
        for (var i = 0; i < _vials.Count && i < 2; i++)
        {
            if (!GodotObject.IsInstanceValid(_vials[i].View)) return;
            var boil = StripMotionRules.Boil(_vials[i].View.Level / LifeBarRules.GaugeHeight);
            factors[i] = StripMotionRules.ColumnLight(now, i, boil, parts.Liquid, parts.Boiling);
            _vials[i].View.Beat(now, factors[i], boil * parts.Boiling / 100, parts.Liquid / 100.0);
        }
        if (_strip.Material is null) return;
        foreach (var material in _vials.Select(vial => vial.Material).Append(_material!))
        {
            material.SetShaderParameter(HealthLightName, _healthLight * (float)factors[0]);
            material.SetShaderParameter(FatigueLightName, _fatigueLight * (float)factors[1]);
        }
    }

    /// <summary>The views that draw the vials' glass and liquid; told again when they have moved.</summary>
    internal void Vials(params IReadOnlyList<AreaVialGauge> views)
    {
        var at = views.Select(view => view.GetGlobalTransformWithCanvas()).ToArray();
        if (_vials.Select(vial => vial.View).SequenceEqual(views) && _vialsAt.SequenceEqual(at)) return;
        _vialsAt = at;
        _vials.Clear();
        foreach (var view in views)
        {
            var material = new ShaderMaterial { Shader = _shader ??= new Shader { Code = Code } };
            _vials.Add((view, material));
        }
        Write();
    }

    /// <summary>Gives the shader the present numbers, or takes it off the strip when nothing shines.</summary>
    internal void Write()
    {
        Writes++;
        Life.Runs = Alive;
        foreach (var (view, _) in _vials) if (GodotObject.IsInstanceValid(view)) view.Live(Alive);
        var parts = StripGlow.Effects;
        double[] levels = [parts.HealthColumn ? _levels[0] : 0, parts.FatigueColumn ? _levels[1] : 0];
        var burning = _burning = parts.Lamps && _tubes.Any(burns => burns > 0);
        if (!StripGlow.On || _place is not { Unit: > 0 } place || levels.All(level => level <= 0) && !burning)
        {
            _strip.Material = null;
            foreach (var (view, _) in _vials) if (GodotObject.IsInstanceValid(view)) view.Material = null;
            return;
        }
        _material ??= new ShaderMaterial { Shader = _shader ??= new Shader { Code = Code } };
        var gain = StripGlowRules.Gain(parts.Strength);
        Vector4 Device((float Left, float Top, float Right, float Bottom) units) =>
            new(place.Origin.X + units.Left * place.Unit, place.Origin.Y + units.Top * place.Unit, place.Origin.X + units.Right * place.Unit, place.Origin.Y + units.Bottom * place.Unit);
        // The poison's art has a pale surface over its fill line, which belongs to the liquid; the others show the glass there.
        var liquids = new[] { StripGlowRules.Liquid(AreaGameBarLayout.HealthGauge, levels[0] > 0 && _health == StripGlowRules.Poisoned ? levels[0] + LifeBarRules.GaugeLip : levels[0]), StripGlowRules.Liquid(AreaGameBarLayout.FatigueGauge, levels[1]) };
        var health = liquids[0] is null ? Vector3.Zero : new Vector3(_health.R, _health.G, _health.B) * gain;
        var fatigue = liquids[1] is null ? 0 : gain * StripGlowRules.FatigueGain;
        (_healthLight, _fatigueLight) = (health, fatigue);
        var columns = Vectors(liquids.Select(liquid => liquid is { } lit ? Device(lit) : Vector4.Zero));
        var shape = new Vector4(StripGlowRules.ColumnSoft, StripGlowRules.ColumnReach, StripGlowRules.TubeSoft, StripGlowRules.TubeReach);
        foreach (var material in _vials.Select(vial => vial.Material).Append(_material))
        {
            material.SetShaderParameter("unit", place.Unit);
            material.SetShaderParameter("column", columns);
            material.SetShaderParameter("health_light", health);
            material.SetShaderParameter("fatigue_light", fatigue);
            material.SetShaderParameter("column_shape", shape);
        }
        _material.SetShaderParameter("tube", Vectors(StripGlowRules.Tubes.Select(tube => Device((tube.Left, StripGlowRules.TubeTop, tube.Right, StripGlowRules.TubeBottom)))));
        _material.SetShaderParameter("tube_light", _tubes);
        _material.SetShaderParameter("tube_colour", new Vector3(StripGlowRules.Tube.R, StripGlowRules.Tube.G, StripGlowRules.Tube.B) * gain * (burning ? StripGlowRules.TubeGain : 0));
        _strip.Material = _material;
        foreach (var (view, material) in _vials)
        {
            if (!GodotObject.IsInstanceValid(view)) continue;
            var device = view.GetGlobalTransformWithCanvas();
            material.SetShaderParameter("liquid_kept", !Alive);
            material.SetShaderParameter("origin", device.Origin);
            material.SetShaderParameter("view_scale", device.Scale.X);
            view.Material = material;
        }
        // The light of this moment, not a frame of the still one.
        if (Alive) Move(StripMotionRules.Place(Life.Now), 0);
    }

    private static Godot.Collections.Array<Vector4> Vectors(IEnumerable<Vector4> values) => [.. values];
}
