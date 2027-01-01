using Arcanum.Presentation.Hud;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// The current in the experience line, added as light over it: two soft clots that run along it, a faint shine around it and at its end, and while the line grows by a gain the sparks at its end and at the right screw. It lies
/// between the lamps and the message window and reaches neither. (ARC-UI-6780)
/// </summary>
internal sealed partial class AreaLineCurrentView : Control
{
    private const string Code = """
        shader_type canvas_item;
        render_mode blend_add;
        uniform float px = 1.0;
        uniform vec2 line = vec2(0.0);            // the left end and the present right end, units of the strip
        uniform float line_end = 588.0;
        uniform vec2 clots = vec2(0.0);
        uniform float power = 1.0;
        uniform float now = 0.0;
        uniform float grows = 0.0;                // 1 while the line grows
        uniform float since_end = 100.0;          // seconds since it reached the right end
        const float MIDDLE = 48.5;
        const float HALF = 1.5;
        varying vec2 at;
        void vertex() { at = VERTEX; }
        float hash(float x, float y) { return fract(sin(x * 12.9898 + y * 78.233) * 43758.5453); }
        float dot_of(vec2 d, float size) { float s = max(size, 0.5 / px); return exp(-dot(d, d) / (s * s)) * size * size / (s * s); }
        void fragment() {
            vec3 light = vec3(0.0);
            float beside = abs(at.y - MIDDLE);
            float along = clamp((line.y - at.x) * px + 0.5, 0.0, 1.0) * clamp((at.x - line.x) * px + 0.5, 0.0, 1.0);
            if (line.y > line.x) {
                vec2 d = (at.x - clots) / 6.6;
                float clot = exp(-d.x * d.x) + exp(-d.y * d.y);
                light += clot * 0.34 * exp(-beside * beside / 0.64) * along * vec3(0.6, 0.9, 1.0);
                light += (0.05 + 0.18 * clot + 0.14 * grows) * exp(-max(beside - HALF, 0.0)) * along * vec3(1.0, 0.55, 0.15);
                vec2 tip = at - vec2(line.y, MIDDLE);
                light += exp(-dot(tip, tip) / mix(1.5, 5.2, grows)) * (0.22 + 0.06 * sin(TAU * fract(now * 1.4)) + 0.55 * grows) * vec3(1.0, 0.8, 0.5);
                if (grows > 0.0 && abs(tip.x) < 9.0)
                    for (int i = 0; i < 6; i++) {
                        // Sparks that fall behind the end, each a new one when the last is out.
                        float life = now * 3.0 + float(i) / 6.0;
                        float age = fract(life);
                        float way = floor(life);
                        vec2 place = vec2(-1.0 - 6.0 * age * hash(way, float(i)), (hash(way, float(i) + 9.0) - 0.7) * 7.0 * age + 4.0 * age * age);
                        light += grows * (1.0 - age) * dot_of(tip - place, 0.36) * vec3(1.0, 0.9, 0.7);
                    }
            }
            if (since_end < 0.7) {
                vec2 d = at - vec2(line_end, MIDDLE);
                light += exp(-dot(d, d) / 5.8) * exp(-since_end / 0.12) * 0.9 * vec3(1.0, 0.88, 0.7);
                for (int i = 0; i < 9; i++) {
                    float angle = mix(-3.0, 0.1, hash(float(i), 3.0));
                    float far = mix(2.0, 8.0, hash(float(i), 5.0)) * (1.0 - exp(-since_end * 5.0));
                    vec2 place = far * vec2(cos(angle), sin(angle) * 0.8) + vec2(0.0, 9.0 * since_end * since_end);
                    light += clamp(1.0 - since_end / 0.7, 0.0, 1.0) * dot_of(d - place, 0.38) * vec3(1.0, 0.85, 0.55);
                }
            }
            // Nothing is cut at the view's own edge.
            light *= smoothstep(37.0, 40.0, at.y) * (1.0 - smoothstep(54.0, 57.0, at.y));
            COLOR = vec4(light * power, 1.0);
        }
        """;

    private static readonly StringName NowName = "now", PxName = "px", LineName = "line", EndName = "line_end", ClotsName = "clots", PowerName = "power", GrowsName = "grows", SinceName = "since_end";
    private static Shader? _shader;
    private readonly ShaderMaterial _material = new() { Shader = _shader ??= new Shader { Code = Code } };
    // How strongly the line shines as growing: it comes and goes softly.
    private double _grows;

    public AreaLineCurrentView() => (Name, MouseFilter, Material, Visible) = ("Current", MouseFilterEnum.Ignore, _material, false);

    /// <param name="end">The line's right end now, and where it is full, units of the strip.</param>
    internal void Beat(double now, double delta, StripLineRun run, float from, float end, float full, float scale, int power)
    {
        Visible = power > 0 && (run.Line > 0 || run.Moving);
        _grows = run.Growing ? Math.Min(_grows + delta / 0.08, 1) : Math.Max(_grows - delta / 0.25, 0);
        if (!Visible) return;
        var clots = StripMotionRules.Clots(now, from, end);
        _material.SetShaderParameter(NowName, (float)now);
        _material.SetShaderParameter(PxName, scale);
        _material.SetShaderParameter(LineName, new Vector2(from, end));
        _material.SetShaderParameter(EndName, full);
        _material.SetShaderParameter(ClotsName, new Vector2((float)clots.First, (float)clots.Second));
        _material.SetShaderParameter(PowerName, power / 100f);
        _material.SetShaderParameter(GrowsName, (float)_grows);
        _material.SetShaderParameter(SinceName, (float)Math.Min(run.SinceEnd, 100));
    }

    private Rect2 _field = new(204, 37, 398, 20);

    /// <summary>The place the light is drawn in, around the line, in units of the strip.</summary>
    internal Rect2 Field { get => _field; set { _field = value; QueueRedraw(); } }

    public override void _Draw() => DrawRect(_field, Colors.White);
}
