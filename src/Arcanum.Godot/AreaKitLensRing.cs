using Arcanum.TerrainViewer.Core;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-3296: the kit's lens ring parts of the open window. The bar panel publishes the ones the set holds exactly while it draws that window's kit background; a window's <see cref="AreaKitLensRingView"/> then draws the ring once over the
/// game view and the window draws no lens art. With nothing published (no kit background, a set without the part, the HD option off) the window draws the old lens art's ring.
/// </summary>
internal static class AreaKitLensRing
{
    private static readonly Dictionary<string, Texture2D> Held = [];

    internal static bool Same(IReadOnlyDictionary<string, Texture2D>? rings) =>
        Held.Count == (rings?.Count ?? 0) && (rings is null || rings.All(pair => Held.TryGetValue(pair.Key, out var held) && ReferenceEquals(held, pair.Value)));

    internal static void Publish(IReadOnlyDictionary<string, Texture2D>? rings)
    {
        Held.Clear();
        if (rings is not null) foreach (var pair in rings) Held[pair.Key] = pair.Value;
    }

    /// <summary>The published ring for the lens art <paramref name="art"/>, or null.</summary>
    internal static Texture2D? Of(int art) => Held.GetValueOrDefault(AreaKitLens.RingPartOf(art));

    /// <summary>The ring views in the tree, for the self-test.</summary>
    internal static readonly HashSet<AreaKitLensRingView> ViewsForSelfTest = [];

    private static IEnumerable<AreaKitLensRingView> OnScreen => ViewsForSelfTest.Where(view => view.GetParent() is CanvasItem window && window.IsVisibleInTree());

    /// <summary>The parts the windows on screen show as their lens ring now, for the self-test: a kit window with a lens has exactly one.</summary>
    internal static IReadOnlyList<string> ShownForSelfTest => [.. OnScreen.Where(view => view.Part is not null).Select(view => view.Part!)];

    /// <summary>The windows on screen whose last draw used the old lens art's ring, for the self-test.</summary>
    internal static int ArtRingsForSelfTest => OnScreen.Count(view => view.DrewArt);
}

/// <summary>
/// ARC-UI-3296: one window's lens ring, a child of the window's view (over the view's own draws, under its later child layers). The ring is sampled in canvas coordinates round the lens square's logical centre, the same source as the round
/// view and the background's hole: the viewport snaps canvas items to whole pixels, which would move a plain texture draw off the lens by up to half a pixel (0.2 units at 2560 x 1440). The sampling is bilinear on premultiplied
/// texels (no fringe from the clear pixels); at an exact step with the centre on the pixel grid it is the baked pixels themselves.
/// </summary>
internal sealed partial class AreaKitLensRingView : Control
{
    private const string RingShader = """
        shader_type canvas_item;
        render_mode unshaded;
        uniform sampler2D ring : filter_nearest, repeat_disable;
        uniform vec2 centre;
        uniform float side = 1.0;
        // The pixel's place in canvas coordinates: MODEL_MATRIX is the transform as it is drawn (snapped), so the sampling below does not move with the snap.
        varying vec2 place;
        void vertex() {
            place = (MODEL_MATRIX * vec4(VERTEX, 0.0, 1.0)).xy;
        }
        vec4 texel(ivec2 p) {
            ivec2 size = textureSize(ring, 0);
            if (any(lessThan(p, ivec2(0))) || any(greaterThanEqual(p, size))) return vec4(0.0);
            vec4 c = texelFetch(ring, p, 0);
            return vec4(c.rgb * c.a, c.a);
        }
        void fragment() {
            vec2 t = ((place - centre) / side + vec2(0.5)) * vec2(textureSize(ring, 0)) - vec2(0.5);
            ivec2 i = ivec2(floor(t));
            vec2 f = fract(t);
            vec4 m = mix(mix(texel(i), texel(i + ivec2(1, 0)), f.x), mix(texel(i + ivec2(0, 1)), texel(i + ivec2(1, 1)), f.x), f.y);
            COLOR *= vec4(m.a > 0.0 ? m.rgb / m.a : vec3(0.0), m.a); // the incoming colour is the item's modulate
        }
        """;
    private static Shader? s_shader;
    private readonly ShaderMaterial _material = new() { Shader = s_shader ??= new Shader { Code = RingShader } };
    private Texture2D? _texture;
    private Rect2 _rect;
    private Vector2? _centre;
    private (Vector2 Centre, float Side) _placed;

    public AreaKitLensRingView() { Name = "KitLensRing"; MouseFilter = MouseFilterEnum.Ignore; Material = _material; Visible = false; }

    /// <summary>The ring part shown, or null.</summary>
    internal string? Part { get; private set; }

    /// <summary>The window's last draw drew the old lens art's ring instead (<see cref="UseArt"/>).</summary>
    internal bool DrewArt { get; private set; }

    /// <summary>The window draws the lens art this time.</summary>
    internal void UseArt() => DrewArt = true;

    /// <summary>
    /// Shows the ring of the lens art <paramref name="art"/> over the lens whose square has its corner at (<paramref name="x"/>, <paramref name="y"/>) window units, <paramref name="scale"/> being the view's units of one window unit;
    /// false (and nothing shows) when no ring is published, so the caller draws the art. <paramref name="texture"/> replaces the published ring (the creation editor, whose kit body is not the bar panel's); <paramref name="centre"/>, in canvas coordinates, replaces the lens square's own centre (the lens of the editor's drawn body).
    /// </summary>
    internal bool Show(int art, float x, float y, float scale = 1f, Texture2D? texture = null, Vector2? centre = null)
    {
        texture ??= AreaKitLensRing.Of(art);
        if (texture is null) { Clear(); return false; }
        DrewArt = false;
        _centre = centre;
        var (left, top, side) = AreaKitLens.RingRect(x, y);
        Part = AreaKitLens.RingPartOf(art);
        (_texture, _rect) = (texture, new Rect2((float)left * scale, (float)top * scale, (float)side * scale, (float)side * scale));
        _material.SetShaderParameter("ring", texture);
        Visible = true;
        Place();
        QueueRedraw();
        return true;
    }

    // The ring's centre and side in canvas coordinates, from the logical (unsnapped) transforms.
    private void Place()
    {
        if (!IsInsideTree()) return;
        var logical = GetGlobalTransform();
        var placed = (_centre ?? logical * _rect.GetCenter(), _rect.Size.X * logical.Scale.X);
        if (placed == _placed) return;
        _placed = placed;
        _material.SetShaderParameter("centre", placed.Item1);
        _material.SetShaderParameter("side", placed.Item2);
    }

    /// <summary>A window moved or rescaled without a redraw of its own keeps the ring on its lens.</summary>
    public override void _Process(double delta) { if (_texture is not null) Place(); }

    /// <summary>No ring: the view is hidden.</summary>
    internal void Clear()
    {
        DrewArt = false;
        if (Part is null) return;
        (Part, _texture, Visible) = (null, null, false);
    }

    public override void _EnterTree() => AreaKitLensRing.ViewsForSelfTest.Add(this);

    public override void _ExitTree() => AreaKitLensRing.ViewsForSelfTest.Remove(this);

    // A margin of one view unit holds the snapped pixel's shift; outside the ring's square the shader's texels are clear.
    public override void _Draw()
    {
        if (_texture is not null) DrawRect(_rect.Grow(2f), Colors.White);
    }
}
