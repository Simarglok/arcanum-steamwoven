using Arcanum.Data.Lighting;
using Arcanum.Data.Terrain;
using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-RES-1978 (experiment, FR-LIGHT-013 / FR-PRODUCT-007): a switchable "relit" look of the area draw. Off by default; while off nothing here
/// touches the draw (the Legacy shader programs and their uniforms are the ones the viewer always had). While on, the area item shaders are
/// replaced by variants that, per pixel, derive a normal from the sprite's own luminance (Sobel, alpha aware: the CPU twin is
/// <c>experiments/relight-lab</c> <c>NormalMapGenerator</c>, similar, not bit-exact) and add a normal-mapped diffuse term for the map's stationary lights and the carried
/// lights (the same sources the Legacy lattice uses), on top of the Legacy colour. It is a presentation-only variant: no geometry, clock,
/// RNG or gameplay luminance is read from or changed by it. The lights reach every item through global shader uniforms, so no per-item
/// uniform changes with the light list.
/// </summary>
internal static class AreaRelight
{
    /// <summary>The rows of the light texture: place and radius, colour, the surface numbers.</summary>
    private const int LightRows = 3;
    /// <summary>Lights the shader reads (a 32 x 3 float texture). ARC-RES-2007 culling rule: of the carried, map and synthetic lights, the ones whose disk reaches the shown view are kept
    /// and the 32 whose centre is nearest the view's centre are uploaded (every light when no view is known); the rest are dropped.</summary>
    internal const int MaxLights = 32;

    /// <summary>How the relit term is combined with the Legacy colour (the three baked-light mitigations of the handoff).</summary>
    internal enum Mode
    {
        Off = 0,
        /// <summary>(a) the relit term added at the strength set, at any hour.</summary>
        Add = 1,
        /// <summary>(b) the same term weighted by how dark the item's ambient is: daylight stays Legacy, a dark scene gets the light.</summary>
        NightAdd = 2,
        /// <summary>(c) the baked shading is partly flattened (towards the local mean luminance), then the night-weighted term is added.</summary>
        DelightAdd = 3,
    }

    internal readonly record struct Light(float X, float Y, float Radius, Color Colour, LightSourceKind Source = LightSourceKind.Room, bool Glow = false);

    private static bool _registered;
    private static ImageTexture? _lightTexture;
    private static readonly List<Light> MapLights = [];
    private static readonly List<Light> CarriedLights = [];
    private static Rect2? _view;
    // ARC-RENDER-3127: the per-frame upload reuses these (no allocation once they are sized): the candidates and their geometry, the choice, the last upload to compare with.
    private static Light[] _pool = new Light[64];
    private static RelightCandidate[] _geometry = new RelightCandidate[64];
    private static readonly RelightSelector Selector = new(MaxLights);
    private static readonly Light[] LastUploaded = new Light[MaxLights];
    private static int _lastCount;
    private static float _lastHeight = float.NaN;
    private static RelitTuning? _lastTuning;
    private static readonly List<Light> UploadedList = new(MaxLights);
    private static readonly StringName ParamsName = new("relight_params");

    private static Mode _developerMode = FromEnvironment();
    private static bool _look;

    /// <summary>The mode now. ARC-RENDER-2060: the developer override (the environment's <c>ARC_RELIGHT</c> = off, add, night, delight, or <see cref="SetMode"/> of the smokes
    /// and the palette) wins when it is not Off; else the player's look (<see cref="SetLook"/>, on exactly while HD is on) is the night-weighted mode.</summary>
    internal static Mode Current => _developerMode != Mode.Off ? _developerMode : _look ? Mode.NightAdd : Mode.Off;
    internal static bool Active => Current != Mode.Off;
    /// <summary>The developer override alone (what a smoke saves and restores; <see cref="Current"/> also folds in the look).</summary>
    internal static Mode DeveloperMode => _developerMode;
    /// <summary>ARC-RENDER-2060: the player's relit look is on (a part of HD, ARC-RENDER-2076; the caller decides).</summary>
    internal static bool Look => _look;
    /// <summary>The numbers by surface and by light source that every mode uses; set only by a smoke or a self-test, which puts them back.</summary>
    internal static RelitTuning Tuning { get; set; } = RelitTuning.FromEnvironment(RelitTuning.Shipped, OS.GetEnvironment);
    private static (RelitLook Ground, RelitLook Objects, RelitLook People) _chosen;

    /// <summary>Takes the player's looks of the three groups into <see cref="Tuning"/> when they are others than before, and says whether they were. (ARC-UI-6538)</summary>
    internal static bool Choose(Arcanum.Presentation.Hud.HdEffects effects)
    {
        var looks = (effects.GroundLight, effects.ObjectLight, effects.PeopleLight);
        if (looks == _chosen) return false;
        _chosen = looks;
        Tuning = RelitTuning.FromEnvironment(RelitTuning.For(looks.GroundLight, looks.ObjectLight, looks.PeopleLight), OS.GetEnvironment);
        return true;
    }

    /// <summary>The factor of the player's look on <see cref="Tuning"/> (<c>ARC_RELIGHT_LOOK_STRENGTH</c> changes it for tuning by eye).</summary>
    internal static float LookStrength { get; } = FloatFromEnvironment("ARC_RELIGHT_LOOK_STRENGTH", 1f);
    /// <summary>The factor of a developer mode on <see cref="Tuning"/>; the player's look uses <see cref="LookStrength"/>.</summary>
    internal static float Strength { get; set; } = FloatFromEnvironment("ARC_RELIGHT_STRENGTH", 1f);
    /// <summary>The energy the shader gets now.</summary>
    private static float EffectiveStrength => _developerMode != Mode.Off ? Strength : LookStrength;
    /// <summary>How much of the baked shading mode <see cref="Mode.DelightAdd"/> flattens (0..1).</summary>
    internal static float Delight { get; set; } = FloatFromEnvironment("ARC_RELIGHT_DELIGHT", 0.35f);
    /// <summary>Light height above the ground in screen pixels (Godot's <c>PointLight2D.height</c>).</summary>
    internal static float Height { get; set; } = FloatFromEnvironment("ARC_RELIGHT_HEIGHT", 48f);
    /// <summary>Extra synthetic lights (the performance run's 5 or 20): placed by the caller, appended after the real ones.</summary>
    internal static List<Light> Extra { get; } = [];
    /// <summary>ARC-RES-2000: the smoke's frame-time run lights exactly the <see cref="Extra"/> lights (1, 5, 20), with no carried or map light; never set outside a smoke.</summary>
    internal static bool OnlyExtra { get; set; }
    /// <summary>The lights of the last upload (for the smoke's report).</summary>
    internal static int UploadedCount { get; private set; }
    /// <summary>ARC-RES-2000: the lights of the last upload themselves (world pixels), for the Godot-native comparison of the smoke stage (the same lights drawn as <c>PointLight2D</c>).</summary>
    /// <summary>ARC-RENDER-3127: the list is reused by the next upload (a caller that keeps the lights copies them).</summary>
    internal static IReadOnlyList<Light> UploadedLights => UploadedList;
    /// <summary>ARC-RES-2007: how many lights reached the view at the last upload before the 32 cap (the cap's overflow is this minus <see cref="UploadedCount"/>), and how many of those were carried.</summary>
    internal static int InViewCount { get; private set; }
    internal static int CarriedInViewCount { get; private set; }
    /// <summary>The shown view in world pixels (the area canvas sets it with each submission).</summary>
    internal static void SetView(Rect2 world) => _view = world;

    /// <summary>ARC-RENDER-2064: the light's disk (centre, radius) meets the shown view rectangle (true when no view is known): the cheap test before a wisp's life is asked.</summary>
    internal static bool ReachesView(Light l)
    {
        if (_view is not { } view) return true;
        var nx = Math.Clamp(l.X, view.Position.X, view.End.X); var ny = Math.Clamp(l.Y, view.Position.Y, view.End.Y);
        return (l.X - nx) * (l.X - nx) + (l.Y - ny) * (l.Y - ny) < l.Radius * l.Radius;
    }

    private static float FloatFromEnvironment(string name, float fallback) =>
        float.TryParse(OS.GetEnvironment(name), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value) ? value : fallback;

    internal static Mode FromEnvironment() => (OS.GetEnvironment("ARC_RELIGHT") ?? "").ToLowerInvariant() switch
    {
        "add" or "1" => Mode.Add,
        "night" or "2" => Mode.NightAdd,
        "delight" or "3" => Mode.DelightAdd,
        _ => Mode.Off,
    };

    internal static void SetMode(Mode mode) => _developerMode = mode;

    /// <summary>ARC-RENDER-2060: turns the player's relit look on or off (the viewer calls it whenever the visual profile changes).</summary>
    internal static void SetLook(bool on) => _look = on;

    /// <summary>Steps off, add, night, delight, off ... (the diagnostic palette action).</summary>
    internal static Mode Cycle() { _developerMode = (Mode)(((int)_developerMode + 1) % 4); return _developerMode; }

    /// <summary>ARC-RENDER-2207: the map lights of the last push (world pixels), for the smoke.</summary>
    internal static IReadOnlyList<Light> MapLightList => MapLights;
    internal static void SetMapLights(IEnumerable<Light> lights) { MapLights.Clear(); MapLights.AddRange(lights); }
    internal static void SetCarriedLights(IEnumerable<Light> lights) { CarriedLights.Clear(); CarriedLights.AddRange(lights); }
    /// <summary>ARC-RENDER-3127: the same lists filled one light at a time (the per-frame callers do not build a sequence for it).</summary>
    internal static void ClearMapLights() => MapLights.Clear();
    internal static void AddMapLight(Light light) => MapLights.Add(light);
    internal static void ClearCarriedLights() => CarriedLights.Clear();
    internal static void AddCarriedLight(Light light) => CarriedLights.Add(light);

    /// <summary>A placed light of a lighting field as a relit light: the rectangle's centre, half its width as the radius, the emitter's tint.</summary>
    internal static Light? FromPlacement(StationaryLight light, TerrainRect rect, AmbientPair pair)
    {
        // OFF emits nothing and DARK takes light away (the Legacy lattice handles it); neither adds a relit term.
        if ((light.Flags & (StationaryLightFlags.Off | StationaryLightFlags.Dark)) != 0) return null;
        var colour = StationaryLightField.Tint(light, pair);
        return new Light(rect.X + rect.Width / 2f, rect.Y + rect.Height / 2f, Math.Max(rect.Width, rect.Height) / 2f,
            new Color(colour.R / 255f, colour.G / 255f, colour.B / 255f), light.SourceKind);
    }

    // The light as its source kind gives it (a glow has a factor of its own, in the shader); the shader sees only the colour, so the kinds cost it nothing.
    private static Light Weighed(Light light)
    {
        if (light.Glow) return light;
        var factor = Tuning.Of(light.Source);
        return factor == 1f ? light : light with { Colour = new Color(light.Colour.R * factor, light.Colour.G * factor, light.Colour.B * factor) };
    }

    /// <summary>Registers the global uniforms the relit shaders declare; a shader that uses them must not compile earlier.</summary>
    internal static void EnsureRegistered()
    {
        if (_registered) return;
        using HeldImage image = NewLightImage();
        _lightTexture = ImageTexture.CreateFromImage(image);
        RenderingServer.GlobalShaderParameterAdd("relight_lights", RenderingServer.GlobalShaderParameterType.Sampler2D, _lightTexture);
        RenderingServer.GlobalShaderParameterAdd("relight_params", RenderingServer.GlobalShaderParameterType.Vec4, new Vector4(0, 0, 0, 0));
        _registered = true;
    }

    /// <summary>Writes the lights and the parameters the shaders read this frame (cheap: a small image and a vector). ARC-RENDER-3127: allocation-free in the steady state.</summary>
    internal static void Upload()
    {
        if (!Active) return;
        EnsureRegistered();
        var total = (OnlyExtra ? 0 : CarriedLights.Count + MapLights.Count) + Extra.Count;
        if (_pool.Length < total) { var size = Math.Max(total, _pool.Length * 2); _pool = new Light[size]; _geometry = new RelightCandidate[size]; }
        var n = 0;
        if (!OnlyExtra)
        {
            for (var i = 0; i < CarriedLights.Count; i++, n++) { var l = Weighed(CarriedLights[i]); _pool[n] = l; _geometry[n] = new RelightCandidate(l.X, l.Y, l.Radius, true); }
            for (var i = 0; i < MapLights.Count; i++, n++) { var l = Weighed(MapLights[i]); _pool[n] = l; _geometry[n] = new RelightCandidate(l.X, l.Y, l.Radius, false); }
        }
        for (var i = 0; i < Extra.Count; i++, n++) { var l = Weighed(Extra[i]); _pool[n] = l; _geometry[n] = new RelightCandidate(l.X, l.Y, l.Radius, false); }
        if (_view is { } view) Selector.Select(_geometry.AsSpan(0, n), true, view.Position.X, view.Position.Y, view.Size.X, view.Size.Y);
        else Selector.Select(_geometry.AsSpan(0, n), false, 0, 0, 0, 0);
        InViewCount = Selector.InView;
        CarriedInViewCount = Selector.CarriedInView;
        var chosen = Selector.Chosen;
        var changed = chosen.Length != _lastCount || Height != _lastHeight || !ReferenceEquals(Tuning, _lastTuning);
        for (var i = 0; !changed && i < chosen.Length; i++) changed = !Same(_pool[chosen[i]], LastUploaded[i]);
        UploadedList.Clear();
        for (var i = 0; i < chosen.Length; i++) { LastUploaded[i] = _pool[chosen[i]]; UploadedList.Add(LastUploaded[i]); }
        if (changed)
        {
            _lastCount = chosen.Length; _lastHeight = Height; _lastTuning = Tuning;
            // A new image each time, because the rendering thread may still read the one of the last update (ARC-DEV-5745).
            using HeldImage held = NewLightImage();
            var image = held.Value;
            for (var i = 0; i < chosen.Length; i++)
            {
                var l = LastUploaded[i];
                image.SetPixel(i, 0, new Color(l.X, l.Y, Height, l.Radius));
                image.SetPixel(i, 1, new Color(l.Colour.R, l.Colour.G, l.Colour.B, l.Glow ? 1f + Tuning.Glow : 0f));
            }
            // The third row holds the numbers of the surface kinds, two texels a kind.
            for (var kind = RelitSurfaceKind.None; kind <= RelitSurfaceKind.Roof; kind++)
            {
                var surface = Tuning.Of(kind);
                image.SetPixel((int)kind * 2, 2, new Color(surface.Light, surface.Relief, surface.Bend, surface.Bevel));
                image.SetPixel((int)kind * 2 + 1, 2, new Color(surface.Reach, Tuning.Cap, Tuning.Floor, 0f));
            }
            _lightTexture!.Update(image);
        }
        UploadedCount = chosen.Length;
        RenderingServer.GlobalShaderParameterSet(ParamsName, new Vector4((float)Current, EffectiveStrength, Delight, chosen.Length));
    }

    private static Image NewLightImage() => Image.CreateEmpty(MaxLights, LightRows, false, Image.Format.Rgbaf);

    private static bool Same(Light a, Light b) =>
        a.X == b.X && a.Y == b.Y && a.Radius == b.Radius && a.Glow == b.Glow && a.Colour.R == b.Colour.R && a.Colour.G == b.Colour.G && a.Colour.B == b.Colour.B;

    // The relit shader text is spliced into the Legacy program only for the relit variants; the Legacy programs are never edited.
    // h and a are 3x3 matrices indexed [x][y] of the neighbourhood: luminance (a transparent neighbour takes the centre's, so a silhouette
    // is not a cliff; the ground a padded chunk holds at alpha 0 is not transparent for this, ARC-RENDER-3451) and alpha.
    internal const string Declarations = """
        global uniform sampler2D relight_lights;
        global uniform vec4 relight_params;
        uniform int relight_kind = 0;
        // ARC-RENDER-2298: the ambient the night weight reads: the item's Legacy ambient without the carried lights (the relit term takes those from the light list itself).
        uniform vec3 relight_weight = vec3(1.0);
        uniform int relight_scale = 1;
        // ARC-RENDER-3451: the bound texture is a padded terrain chunk: past its drawn texels (round the square, and a channel layer's other channel)
        // a texel with a colour at alpha 0 is ground the neighbourhood reads.
        uniform bool relight_apron = false;
        float rl_lum(vec3 c) { return dot(c, vec3(0.299, 0.587, 0.114)); }
        // The luminance is read reach texels away (ARC-RENDER-2208: calmer than every grain), the alpha of the bevel stride texels away.
        void rl_taps(sampler2D tex, ivec2 p, vec4 centre, int reach, int stride, bool edges, out mat3 h, out mat3 a) {
            ivec2 size = textureSize(tex, 0);
            float hc = rl_lum(centre.rgb);
            for (int x = 0; x < 3; x++) for (int y = 0; y < 3; y++) {
                ivec2 q = p + ivec2(x - 1, y - 1) * reach;
                if (x == 1 && y == 1) { h[x][y] = hc; a[x][y] = centre.a; }
                else if (any(lessThan(q, ivec2(0))) || any(greaterThanEqual(q, size))) { h[x][y] = hc; a[x][y] = 0.0; }
                else {
                    vec4 t = texelFetch(tex, q, 0);
                    h[x][y] = t.a < 0.5 && !(relight_apron && any(greaterThan(t.rgb, vec3(0.0)))) ? hc : rl_lum(t.rgb);
                    a[x][y] = t.a;
                }
                // An N-times HD frame: the silhouette bevel looks N Legacy-pixel-widths less far than in the 1x look unless the alpha taps reach N texels.
                if (edges && stride != reach && !(x == 1 && y == 1)) {
                    ivec2 r = p + ivec2(x - 1, y - 1) * stride;
                    a[x][y] = (any(lessThan(r, ivec2(0))) || any(greaterThanEqual(r, size))) ? 0.0 : texelFetch(tex, r, 0).a;
                }
            }
        }
        vec3 rl_normal(mat3 h, mat3 a, float gain, float bevel) {
            float dx = (h[2][0] + 2.0 * h[2][1] + h[2][2]) - (h[0][0] + 2.0 * h[0][1] + h[0][2]);
            float dy = (h[0][2] + 2.0 * h[1][2] + h[2][2]) - (h[0][0] + 2.0 * h[1][0] + h[2][0]);
            // Outward bevel at a silhouette edge (a missing neighbour on the right pushes the normal to the right).
            float ex = ((a[0][0] + 2.0 * a[0][1] + a[0][2]) - (a[2][0] + 2.0 * a[2][1] + a[2][2])) * 0.25;
            float ey = ((a[0][0] + 2.0 * a[1][0] + a[2][0]) - (a[0][2] + 2.0 * a[1][2] + a[2][2])) * 0.25;
            return normalize(vec3(-dx * gain * 2.0 + ex * bevel, -dy * gain * 2.0 + ey * bevel, 1.0));
        }
        // The relit pixel: the Legacy colour (texel x the lattice tint) plus the normal-mapped diffuse term of the lights, per the mode.
        // relight_weight is the item's Legacy ambient without the carried lights (a uniform of the program), the night weight's measure of darkness: a light's own carrier counts as dark, not as lit by its own light.
        vec4 relit_color(sampler2D tex, vec4 texel, ivec2 p, vec2 frag, float alpha) {
            vec3 tint = light_tint(frag);
            vec3 base = texel.rgb * tint;
            int mode = int(relight_params.x + 0.5);
            int count = int(relight_params.w + 0.5);
            if (mode == 0 || relight_kind == 0 || texel.a <= 0.0 || (count == 0 && mode != 3)) return vec4(base, texel.a * alpha);
            vec4 raster = view_raster();
            vec2 world = (frag - raster.xy) / raster.zw;
            // The surface: x the light added, y the relief, z the bend of the normal, w the bevel.
            vec4 surface = texelFetch(relight_lights, ivec2(relight_kind * 2, 2), 0);
            if (surface.x == 0.0 && surface.y == 0.0 && mode != 3) return vec4(base, texel.a * alpha);
            vec3 more = texelFetch(relight_lights, ivec2(relight_kind * 2 + 1, 2), 0).xyz;
            int reach = int(more.x + 0.5);
            // A step read over more texels is as many times larger on a slope: the gain takes that back.
            float gain = surface.z * float(max(relight_scale, 1)) / float(max(reach, 1));
            float bevel = surface.w;
            vec3 sum = vec3(0.0);
            vec3 glow = vec3(0.0);
            mat3 hh; mat3 aa;
            bool have = false;
            vec3 n = vec3(0.0, 0.0, 1.0);
            // De-light flattens the baked shading everywhere (not only near a light), so the base has no step at a light's edge.
            if (mode == 3) { rl_taps(tex, p, texel, reach, relight_scale, bevel > 0.0, hh, aa); n = rl_normal(hh, aa, gain, bevel); have = true; }
            for (int i = 0; i < count; i++) {
                vec4 l0 = texelFetch(relight_lights, ivec2(i, 0), 0);
                vec4 c = texelFetch(relight_lights, ivec2(i, 1), 0);
                vec2 d = l0.xy - world;
                float att = max(1.0 - length(d) / max(l0.w, 1.0), 0.0);
                if (att <= 0.0) continue;
                if (!have) { rl_taps(tex, p, texel, reach, relight_scale, bevel > 0.0, hh, aa); n = rl_normal(hh, aa, gain, bevel); have = true; }
                vec3 l = normalize(vec3(d, l0.z));
                float lit = max(dot(n, l), 0.0);
                // A light the original does not hold (its alpha is 1 and the factor) gives all of its own light, any other one only what the surface takes on top.
                if (c.a > 0.0) glow += c.rgb * (att * att * (c.a - 1.0) * lit);
                else sum += c.rgb * (att * att * (surface.x * l.z + surface.y * (lit - l.z)));
            }
            if (!have) return vec4(base, texel.a * alpha);
            float w = relight_params.y;
            // Night weighting: a bright ambient (day) leaves the Legacy pixel, a dark one takes the full term.
            if (mode >= 2) w *= clamp(1.0 - rl_lum(relight_weight), 0.0, 1.0);
            if (mode == 3) {
                // Partial de-light: pull the baked shading towards the local mean luminance (contrast reduced by the set share).
                float mean = 0.0;
                for (int x = 0; x < 3; x++) for (int y = 0; y < 3; y++) mean += hh[x][y];
                mean /= 9.0;
                float flat_scale = clamp(mean / max(hh[1][1], 0.02), 0.5, 2.0);
                base = texel.rgb * mix(1.0, flat_scale, relight_params.z) * tint;
            }
            // The side turned away from the light: all channels fall by one factor (a warm light taken away by channel would leave blue), at most to the floor, so nothing turns black. The cap holds the other end.
            vec3 change = texel.rgb * sum * w;
            float change_lum = rl_lum(change);
            vec3 shaped = change_lum < 0.0 ? base * max(1.0 + change_lum / max(rl_lum(base), 0.001), more.z) : max(base + change, base * more.z);
            if (more.y > 0.0) shaped = min(shaped, base * more.y);
            return vec4(shaped + texel.rgb * glow * w, texel.a * alpha);
        }
        """;

    /// <summary>The Legacy blend body replaced by the relit one (Legacy: <c>texel * vec4(light_tint(FRAGCOORD.xy), alpha)</c>).</summary>
    internal const string BlendColor = "relit_color(TEXTURE, texel, ivec2(sx, sy), FRAGCOORD.xy, alpha)";
}
