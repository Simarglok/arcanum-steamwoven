using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// The living liquid of a column, over the empty glass its gauge draws: the fill art below a moving surface, with slow currents and a few small bubbles, and with more and larger ones, a restless surface and thrown drops the
/// harder it boils (<see cref="StripMotionRules.Boil"/>). All of it is one shader over the art, in units of the strip, so it looks the same at every size of the window; nothing leaves the glass. (ARC-UI-6780)
/// </summary>
internal sealed partial class AreaLiquidView : Control
{
    private const string Code = """
        shader_type canvas_item;
        const float LOOP = 60.0;                  // StripMotionRules.Loop: every movement below repeats a whole number of times in it
        const vec2 GLASS = vec2(28.0, 88.0);      // units, as VERTEX
        uniform float now = 0.0;
        uniform float px = 1.0;                   // device pixels a unit
        uniform float fill_top = 0.0;             // the still surface
        uniform float liquid = 1.0;               // the strengths, 1 for 100 %
        uniform float boil = 0.0;
        uniform float light = 1.0;                // what the column's light is multiplied by
        uniform vec3 tint = vec3(1.0);
        uniform int seed = 0;
        varying vec2 at;
        void vertex() { at = VERTEX; }
        float hash(int x, int y, int z) {
            uint n = uint(x + 4096) * 1619u + uint(y + 4096) * 31337u + uint(z * 7 + seed + 64) * 6971u;
            n = (n << 13u) ^ n;
            n = n * (n * n * 15731u + 789221u) + 1376312589u;
            return float(n & 0x7fffffffu) / 2147483647.0;
        }
        int wrapped(int row, int rows) { return ((row % rows) + rows) % rows; }
        float turn(float times) { return TAU * fract(now / LOOP * times); }
        // A soft pattern that rises by rows cells in the loop and is the same again after them; about as wide as a normal one.
        float flow(vec2 cell, int rows, int kind, float sway) {
            vec2 q = vec2(at.x + 0.6 * sin(at.y * 0.33 + turn(12.0) + sway), at.y) / cell;
            q.y += now / LOOP * float(rows);
            vec2 whole = floor(q);
            vec2 f = q - whole;
            f = f * f * (3.0 - 2.0 * f);
            int x = int(whole.x);
            int y = int(whole.y);
            float up = mix(hash(x, wrapped(y, rows), kind), hash(x + 1, wrapped(y, rows), kind), f.x);
            float down = mix(hash(x, wrapped(y + 1, rows), kind), hash(x + 1, wrapped(y + 1, rows), kind), f.x);
            return (mix(up, down, f.y) * 2.0 - 1.0) * 2.4;
        }
        // The surface at a place across the glass. Close under the cap it calms down, so a full column shows no gap.
        float surface(float x) {
            float across = x / GLASS.x * TAU;
            float s = liquid * (0.19 * sin(across * 0.8 + turn(12.0)) + 0.08 * sin(-across * 1.4 + turn(24.0) + 1.0));
            if (boil > 0.0) {
                s += boil * (0.25 * sin(across * 0.8 + turn(12.0)) + 0.17 * sin(-across * 1.4 + turn(24.0) + 1.0));
                for (int q = 0; q < 6; q++) {
                    float k = float(q);
                    s += boil * 0.31 * (0.9 - 0.09 * k) * sin(across * (2.0 + 0.9 * k) * (q % 2 == 1 ? 1.0 : -1.0) + turn(108.0 + 48.0 * k) + 1.7 * k);
                }
            }
            return fill_top + s * smoothstep(0.0, 2.5, fill_top);
        }
        float square(float v) { return v * v; }
        // One layer of bubbles: the glass is cut into columns of cells that rise at their own speeds, and a cell holds at most one bubble, whole inside it. A bubble comes in at the bottom and goes at the surface.
        vec3 bubbles(float cell, float from, int columns, vec2 speed, vec2 radii, float share, int kind) {
            int column = int(floor((at.x - from) / cell));
            if (share <= 0.0 || column < 0 || column >= columns) return vec3(0.0);
            int rows = int(mix(speed.x, speed.y, hash(column, kind, 90)) * LOOP / cell);
            float risen = now / LOOP * float(rows) + hash(column, kind, 91) * 64.0;
            float row = floor(at.y / cell + risen);
            int id = wrapped(int(row), rows);
            float room = share - hash(column, id, kind);
            if (room <= 0.0) return vec3(0.0);
            float radius = mix(radii.x, radii.y, hash(column, id, kind + 1)) * smoothstep(0.0, 0.12, room);
            float thin = max(0.17, 0.5 / px);       // as wide as the screen can show, and as much fainter
            float wide = max(0.5 * radius, 0.5 / px);
            float sway = 0.12 * cell;
            float keep = min(radius + sway + 2.0 * thin, 0.5 * cell);
            vec2 centre = vec2(from + float(column) * cell + mix(keep, cell - keep, hash(column, id, kind + 2)) + sway * sin(turn(24.0 + floor(hash(column, id, kind + 3) * 24.0)) + 6.0 * hash(column, id, kind + 4)),
                (row - risen) * cell + mix(min(radius + 2.0 * thin, 0.5 * cell), cell - min(radius + 2.0 * thin, 0.5 * cell), hash(column, id, kind + 5)));
            float shown = clamp((centre.y - surface(centre.x)) / radius, 0.0, 1.0) * clamp((GLASS.y - centre.y) / radius - 0.5, 0.0, 1.0);
            vec2 d = at - centre;
            float off = length(d);
            float ring = exp(-square((off - radius) / thin)) * 0.17 / thin;
            vec2 spot = d + 0.4 * radius;
            float shine = exp(-dot(spot, spot) / (wide * wide)) * square(0.5 * radius / wide);
            return vec3(ring, shine, clamp(1.0 - off / radius, 0.0, 1.0)) * shown;
        }
        void fragment() {
            float top = surface(at.x);
            float round_glass = sqrt(max(1.0 - square(at.x / GLASS.x * 2.0 - 1.0), 0.0));
            float inside = clamp((at.y - top) * px + 0.5, 0.0, 1.0);
            vec3 body = COLOR.rgb;
            if (inside > 0.0) {
                float strength = 0.10 * liquid + 0.22 * boil;
                float current = flow(vec2(3.6, 12.0), 88, 1, 0.0) + 0.4 * flow(vec2(2.0, 7.0), 300, 2, 1.0);
                if (boil > 0.0) current += min(boil, 1.0) * 0.8 * flow(vec2(2.0, 4.5), 900, 3, 2.0);
                float c = clamp(current * 0.5, -1.0, 1.6) * round_glass;
                body = body * (1.0 + 0.09 * (light - 1.0)) * (1.0 + c * strength * 0.55) + max(c, 0.0) * strength * 0.42 * tint;
                vec3 b = bubbles(14.0, 0.0, 2, vec2(13.0, 19.0), vec2(0.34, 0.66), 0.5 * min(liquid, 1.5), 10) * min(liquid, 1.0);
                float share = min(boil * boil, 1.0);
                b += bubbles(4.0, 0.0, 7, vec2(18.0, 32.0), vec2(0.33, 0.85), share, 20) + bubbles(5.6, 0.0, 5, vec2(26.0, 42.0), vec2(0.6, 1.35), share, 30);
                body += (b.x * 0.30 + b.y * 0.48) * (0.8 + 0.3 * boil) * (0.5 + 0.5 * tint) - b.z * 0.10;
                float under = (at.y - top - 0.3) / (0.42 + 0.37 * boil);
                body += exp(-under * under) * round_glass * (0.24 * liquid + 0.30 * boil) * (0.4 + 0.6 * tint);
            }
            // The drops a boiling surface throws up; each lies again before its place across the glass changes nothing.
            float drops = 0.0;
            if (boil > 0.0 && inside < 1.0 && top - at.y < 9.0) {
                float size = max(0.28, 0.5 / px);
                for (int q = 0; q < 6; q++) {
                    float there = clamp(6.0 * boil - float(q), 0.0, 1.0);
                    if (there <= 0.0) break;
                    float way = fract(now / LOOP * (48.0 + floor(hash(q, 1, 50) * 49.0)) + hash(q, 2, 50)) / 0.45;
                    if (way >= 1.0) continue;
                    vec2 place = vec2(mix(0.15, 0.85, hash(q, 3, 50)) * GLASS.x + (hash(q, 4, 50) * 2.0 - 1.0) * 1.9 * way, fill_top - 4.0 * way * (1.0 - way) * mix(1.7, 4.0, hash(q, 5, 50)) * min(boil, 1.0));
                    vec2 d = at - place;
                    drops += there * exp(-dot(d, d) / (size * size)) * 0.0784 / (size * size);
                }
                drops = min(drops, 1.0) * (1.0 - inside);
            }
            float all = inside + drops;
            COLOR = vec4((clamp(body, 0.0, 1.0) * inside + (0.75 * tint + 0.12) * drops) / max(all, 0.001), COLOR.a * all);
        }
        """;

    /// <summary>How far above the still surface the view reaches, for waves and drops.</summary>
    private const float Above = 8;

    private static readonly StringName NowName = "now", LightName = "light", BoilName = "boil", TopName = "fill_top", PxName = "px", LiquidName = "liquid", TintName = "tint", SeedName = "seed";
    private static Shader? _shader;
    private readonly ShaderMaterial _material = new() { Shader = _shader ??= new Shader { Code = Code } };
    private Texture2D? _art;
    private Color _plain;
    // The still surface, and the row of the art at it, in units.
    private float _top, _row;

    public AreaLiquidView() => (Name, MouseFilter, Material, Visible) = ("Liquid", MouseFilterEnum.Ignore, _material, false);

    /// <summary>The liquid <paramref name="level"/> units high in its art, or in a plain colour without one; <paramref name="froth"/>: the art's rows over the fill line are a pale layer of the liquid (the poison's), not glass.</summary>
    internal void Fill(double level, Texture2D? art, Color plain, Vector3 tint, bool froth)
    {
        Visible = level > 0;
        if (!Visible) return;
        var scale = Math.Max(GetGlobalTransformWithCanvas().Scale.Y, 0.01f);
        var line = Math.Clamp(LifeBarRules.GaugeHeight - MathF.Round((float)level * scale) / scale, 0, LifeBarRules.GaugeHeight);
        (_art, _plain, _top) = (art, plain, froth && art is not null ? Math.Max(0, line - LifeBarRules.GaugeLip) : line);
        _row = _top - line + LifeBarRules.GaugeLip;
        _material.SetShaderParameter(TopName, _top);
        _material.SetShaderParameter(PxName, scale);
        _material.SetShaderParameter(TintName, tint);
        _material.SetShaderParameter(SeedName, tint.Z == 1 ? 211 : 0); // the two columns do not bubble alike
        QueueRedraw();
    }

    internal void Beat(double now, double light, double boil, double liquid)
    {
        if (!Visible) return;
        _material.SetShaderParameter(NowName, (float)now);
        _material.SetShaderParameter(LightName, (float)light);
        _material.SetShaderParameter(BoilName, (float)boil);
        _material.SetShaderParameter(LiquidName, (float)liquid);
    }

    public override void _Draw()
    {
        float width = AreaGameBarLayout.HealthGauge.Width, from = MathF.Max(0, _top - Above), height = LifeBarRules.GaugeHeight - _top;
        if (_art is null) { DrawRect(new Rect2(0, from, width, LifeBarRules.GaugeHeight - from), _plain); return; }
        // The picture may have any number of pixels a unit.
        var unit = _art.GetHeight() / (float)(LifeBarRules.GaugeHeight + LifeBarRules.GaugeLip);
        var across = Math.Min(width * unit, _art.GetWidth());
        // Below the still surface the art as the gauge draws it; what a wave lifts over it has the colour of the art's first rows there.
        if (_top > from) DrawTextureRectRegion(_art, new Rect2(0, from, width, _top - from), new Rect2(0, (_row + 1) * unit, across, unit));
        DrawTextureRectRegion(_art, new Rect2(0, _top, width, height), new Rect2(0, _row * unit, across, height * unit));
        if (AreaSourceProbe.On && SteamwovenKitStore.PartOf(_art) is not null) AreaSourceProbe.Texture(this, new Rect2(0, _top, width, height), _art);
    }
}
