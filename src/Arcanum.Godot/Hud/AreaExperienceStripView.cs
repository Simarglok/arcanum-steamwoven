using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Steamwoven;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-1365: the experience progress strip of the bottom interface strip, under the hot-key bar (ledger GB13, GB14): the pieces
/// <see cref="AreaExperienceStripLayout.Pieces"/> picks for the hero's progress toward the next level, each drawn from its own interface
/// art at the table's place in the strip's own coordinates (the panel scales the whole strip), the last row cut to its percent of the
/// art's width. The strip's art under it is the original's empty track, so nothing is repainted first. The view takes no pointer.
/// </summary>
public partial class AreaExperienceStripView : Control
{
    private IReadOnlyDictionary<int, Texture2D[]> _art = new Dictionary<int, Texture2D[]>();
    private int? _progress;

    // How far each section burns; it fades in and out while the strip's glow is on, else it is there or not.
    private readonly LevelGlide[] _burning = [.. StripGlowRules.Tubes.Select(_ => new LevelGlide())];

    /// <summary>The light the burning sections throw on the strip. (ARC-UI-5807)</summary>
    internal AreaStripGlow? Glow { get; init; }

    // A moving strip: the way of the line and the lamps, the shader that dims each lamp and ends the line where it stands now, and the light over the line. (ARC-UI-6780)
    private readonly StripLineRun _run = new();
    private readonly AreaLineCurrentView _current = new();
    private readonly float[] _lamps = new float[StripGlowRules.Tubes.Count];
    private ShaderMaterial? _living;
    private bool Alive => _living is not null;
    private const float LineFrom = 216, LineLength = 372;
    private static readonly StringName LampName = "lamp", EndName = "line_end", OriginName = "origin", UnitName = "unit";
    private const string LivingCode = """
        shader_type canvas_item;
        uniform vec2 origin = vec2(0.0);          // the strip's corner and the device pixels a unit
        uniform float unit = 1.0;
        uniform float lamp[10];                   // how bright each lamp burns, about 1
        uniform float line_end = 0.0;             // device pixels
        varying vec2 at;
        void vertex() { at = (MODEL_MATRIX * vec4(VERTEX, 0.0, 1.0)).xy; }
        void fragment() {
            vec2 place = (at - origin) / unit;
            if (place.y >= 46.9) COLOR.a *= clamp(line_end - at.x + 0.5, 0.0, 1.0);
            else {
                float burns = lamp[clamp(int((place.x - 211.0) / 38.2), 0, 9)];
                COLOR = vec4(COLOR.rgb * max(burns, 1.0) + max(burns - 1.0, 0.0) * vec3(0.5, 0.35, 0.2), COLOR.a * min(burns, 1.0));
            }
        }
        """;
    private static Shader? _livingShader;

    private Transform2D _drawnDevice;
    private IReadOnlyDictionary<int, (Texture2D Texture, SteamwovenKitDraw Draw)>? _kit;

    /// <summary>ARC-UI-5805: the kit's lit sections by art number while the kit's strip lies under the view (null: the whole pieces are drawn from their own arts).</summary>
    internal IReadOnlyDictionary<int, (Texture2D Texture, SteamwovenKitDraw Draw)>? Kit
    {
        get => _kit;
        set
        {
            if (_kit is null && value is null) return;
            _kit = value;
            // As the kit's strip: the baked pixels are the device pixels, or the parts are scaled smoothly.
            TextureFilter = value is null ? TextureFilterEnum.ParentNode : value.Values.All(item => item.Draw.Exact) ? TextureFilterEnum.Nearest : TextureFilterEnum.Linear;
            Turn();
            QueueRedraw();
        }
    }

    /// <summary>The pieces the last draw put on the strip, with the width each one was cut to, for the self-test.</summary>
    internal IReadOnlyList<(AreaExperiencePiece Piece, int Width)> DrawnForSelfTest { get; private set; } = [];

    /// <summary>ARC-UI-3060: how many rectangles the last draw made by code for the remainder piece (art 772, under the HD option) instead of the art's pixels.</summary>
    internal int CodeRectsForSelfTest { get; private set; }

    public override void _Ready()
    {
        Name = "ExperienceStrip";
        MouseFilter = MouseFilterEnum.Ignore;
        Position = Vector2.Zero;
        Size = CustomMinimumSize = new Vector2(AreaGameBarLayout.ScreenWidth, AreaGameBarLayout.BottomHeight);
        // ARC-UI-3060: the code-drawn remainder piece follows the HD option and the device scale.
        SetNotifyTransform(true);
        SetProcess(_burning.Any(section => section.Moving));
        AddChild(_current);
        Turn();
    }

    public override void _EnterTree()
    {
        if (Glow is not null) { Glow.Life.Beat += Beat; Glow.Turned += Turn; }
        InterfaceHd.Changed += QueueRedraw;
        StripGlow.Changed += BurnAtOnce;
        GetViewport().SizeChanged += QueueRedraw; // the stretch (a window resize) moves the device pixel grid without moving the strip's own transform
    }

    public override void _ExitTree()
    {
        if (Glow is not null) { Glow.Life.Beat -= Beat; Glow.Turned -= Turn; }
        InterfaceHd.Changed -= QueueRedraw;
        StripGlow.Changed -= BurnAtOnce;
        if (GetViewport() is { } viewport) viewport.SizeChanged -= QueueRedraw;
    }

    public override void _Notification(int what)
    {
        if (what == NotificationTransformChanged && AreaThinBarDraw.Active && IsInsideTree() && AreaThinBarDraw.Device(this) != _drawnDevice) QueueRedraw();
    }

    /// <summary>Gives the view the hero's progress in thousandths (null: nothing drawn) and the arts' frames by number; <paramref name="atOnce"/>: no section fades to its new state.</summary>
    public void Set(int? progress, IReadOnlyDictionary<int, Texture2D[]> art, bool atOnce = false)
    {
        if (_progress == progress && ReferenceEquals(_art, art) && !atOnce) return;
        _progress = progress; _art = art;
        _run.To(progress, atOnce || !Alive);
        Burn(atOnce);
        QueueRedraw();
    }

    private void BurnAtOnce() { Turn(); _run.To(_progress, true); Burn(true); QueueRedraw(); }

    // The strip began or ceased to move, or lies elsewhere.
    private void Turn()
    {
        var alive = Glow is { Alive: true } && _kit is not null;
        if (alive != Alive)
        {
            Material = _living = alive ? new ShaderMaterial { Shader = _livingShader ??= new Shader { Code = LivingCode } } : null;
            _run.To(_progress, true);
            _current.Visible = false;
            Burn(true);
            QueueRedraw();
        }
        if (_living is null) return;
        _living.SetShaderParameter(OriginName, Glow!.At.Origin);
        _living.SetShaderParameter(UnitName, Glow.At.Unit);
        Shine(StripMotionRules.Place(Glow.Life.Now), 0); // the first picture has its lamps and its line too
    }

    /// <summary>The way of the line and the lamps, for the self-test.</summary>
    internal StripLineRun Run => _run;

    // One frame of the moving strip.
    private void Beat(double now, double delta)
    {
        if (!Alive || !IsVisibleInTree()) return;
        var (lamps, drawn) = (_run.Lamps, _burning.Count(section => section.Shown > 0));
        _run.Step(delta);
        foreach (var section in _burning) section.Step(delta);
        if (lamps != _run.Lamps) Burn(false);
        Shine(now, delta);
        if (lamps != _run.Lamps || drawn != _burning.Count(section => section.Shown > 0)) QueueRedraw();
    }

    // Gives the shaders the lamps and the line as they stand.
    private void Shine(double now, double delta)
    {
        var parts = StripGlow.Effects;
        for (var i = 0; i < _lamps.Length; i++)
            _lamps[i] = (float)(_burning[i].Shown * StripMotionRules.Strike(_run.Struck(i), parts.LampFlicker) * StripMotionRules.Lamp(now, i, parts.LampFlicker));
        _living!.SetShaderParameter(LampName, _lamps);
        var end = LineFrom + LineLength * (float)_run.Line / 100;
        // At rest the line ends on the pixel where the still one ends.
        if (!_run.Growing) end = LineFrom + AreaExperienceStripLayout.CutWidth((int)LineLength, (int)_run.Line);
        var (origin, unit) = Glow!.At;
        var device = origin.X + end * unit;
        _living.SetShaderParameter(EndName, _run.Growing ? device : MathF.Round(device));
        _current.Beat(now, delta, _run, LineFrom, end, LineFrom + LineLength, unit, parts.Current);
        Glow.Tubes(_lamps);
    }

    private void Burn(bool atOnce)
    {
        var whole = AreaExperienceStripLayout.Pieces(_progress).Where(piece => piece.WidthPercent >= 100).Select(piece => piece.Art).ToHashSet();
        if (Alive)
        {
            // A new lamp is there at once and its blinking dims it; one that goes out fades.
            for (var i = 0; i < _burning.Length; i++) _burning[i].To(i < _run.Lamps ? 1 : 0, atOnce || i < _run.Lamps || !StripGlow.Smooth);
            SetProcess(false);
            return;
        }
        for (var i = 0; i < _burning.Length; i++) _burning[i].To(whole.Contains(AreaExperienceStripLayout.Rows[i].Art) ? 1 : 0, atOnce || !StripGlow.Smooth);
        Burning();
    }

    private void Burning()
    {
        SetProcess(_burning.Any(section => section.Moving));
        Glow?.Tubes([.. _burning.Select(section => (float)section.Shown)]);
    }

    public override void _Process(double delta)
    {
        foreach (var section in _burning) section.Step(delta);
        Burning();
        QueueRedraw();
    }

    public override void _Draw()
    {
        var drawn = new List<(AreaExperiencePiece, int)>();
        CodeRectsForSelfTest = 0;
        if (Alive) { DrawLiving(drawn); DrawnForSelfTest = drawn; return; }
        // The sections that burn out.
        for (var i = 0; i < _burning.Length; i++)
            if (_burning[i] is { Target: 0, Moving: true } && _kit?.TryGetValue(AreaExperienceStripLayout.Rows[i].Art, out var old) == true) DrawKit(old, i);
        foreach (var piece in AreaExperienceStripLayout.Pieces(_progress))
        {
            if (!_art.TryGetValue(piece.Art, out var frames) || frames.Length == 0) continue;
            var texture = frames[0];
            var width = piece.WidthPercent >= 100 ? texture.GetWidth() : AreaExperienceStripLayout.CutWidth(texture.GetWidth(), piece.WidthPercent);
            if (width <= 0) continue;
            // ARC-UI-3060: the pack has no frame for art 772 (372 × 3), so under the HD option the remainder piece is a fill by value at the same rectangle.
            if (piece.Art == AreaThinBarCode.ExperienceArt && AreaThinBarDraw.Active)
            {
                _drawnDevice = AreaThinBarDraw.Device(this);
                CodeRectsForSelfTest += AreaThinBarDraw.Draw(this, piece.Art, piece.X, piece.Y, width);
                drawn.Add((piece, width));
                continue;
            }
            // ARC-UI-5805: over the kit's strip a lit section is the kit's clear layer, at the device rectangle the composer gives it.
            if (_kit is not null && _kit.TryGetValue(piece.Art, out var lit))
            {
                DrawKit(lit, piece.Art - AreaExperienceStripLayout.Rows[0].Art);
                drawn.Add((piece, width));
                continue;
            }
            // ARC-UI-5805: the pack's frames of the sections have a grey line along their edges; it stays off the strip.
            if (piece.WidthPercent >= 100 && texture is HdInterfaceTexture { IsHd: true })
            {
                _drawnDevice = AreaThinBarDraw.Device(this);
                var region = AreaExperienceStripLayout.PackRegion(width, texture.GetHeight(), _drawnDevice.Scale.X, AreaExperienceStripLayout.PackRightEdge(piece.Art));
                DrawTextureRectRegion(texture, new Rect2(piece.X + region.X, piece.Y + region.Y, region.Width, region.Height), new Rect2(region.X, region.Y, region.Width, region.Height));
                // The light runs on over the edges left out, one device row at a time, on the strip's own art.
                var row = 1 / _drawnDevice.Scale.Y;
                for (var y = region.Y; y < texture.GetHeight() - row / 2; y += row)
                {
                    var light = new Color(Color.Color8(AreaExperienceStripLayout.EdgeLightRgb >> 16, AreaExperienceStripLayout.EdgeLightRgb >> 8 & 0xFF, AreaExperienceStripLayout.EdgeLightRgb & 0xFF), AreaExperienceStripLayout.EdgeLight(y + row / 2));
                    DrawRect(new Rect2(piece.X, piece.Y + y, region.X, row), light);
                    DrawRect(new Rect2(piece.X + region.X + region.Width, piece.Y + y, width - region.X - region.Width, row), light);
                }
                drawn.Add((piece, width));
                continue;
            }
            DrawTextureRectRegion(texture, new Rect2(piece.X, piece.Y, width, texture.GetHeight()), new Rect2(0, 0, width, texture.GetHeight()));
            drawn.Add((piece, width));
        }
        DrawnForSelfTest = drawn;
    }

    // Every burning section whole and the line in its full length: the shader dims the one and ends the other.
    private void DrawLiving(List<(AreaExperiencePiece, int)> drawn)
    {
        foreach (var (row, i) in AreaExperienceStripLayout.Rows.SkipLast(1).Select((row, i) => (row, i)))
        {
            if (_burning[i].Shown <= 0 || !_kit!.TryGetValue(row.Art, out var lit)) continue;
            DrawKit(lit, i, 1);
            drawn.Add((new(row.Art, row.X, row.Y, 100), _art.TryGetValue(row.Art, out var own) && own.Length > 0 ? own[0].GetWidth() : 0));
        }
        var line = AreaExperienceStripLayout.Rows[^1];
        if (!_art.TryGetValue(line.Art, out var frames) || frames.Length == 0) return;
        if (AreaThinBarDraw.Active) CodeRectsForSelfTest += AreaThinBarDraw.Draw(this, line.Art, line.X, line.Y, (int)LineLength);
        else DrawTextureRectRegion(frames[0], new Rect2(line.X, line.Y, LineLength, frames[0].GetHeight()), new Rect2(0, 0, LineLength, frames[0].GetHeight()));
        _drawnDevice = AreaThinBarDraw.Device(this);
        drawn.Add((new(line.Art, line.X, line.Y, (int)_run.Line), AreaExperienceStripLayout.CutWidth((int)LineLength, (int)_run.Line)));
    }

    // A section of the kit, as strong as it burns.
    private void DrawKit((Texture2D Texture, SteamwovenKitDraw Draw) lit, int section, float? burns = null)
    {
        DrawSetTransformMatrix(GetGlobalTransformWithCanvas().AffineInverse());
        var rect = Rect(lit.Draw.Rect);
        if (AreaSourceProbe.On) AreaSourceProbe.Kit(this, rect, lit.Draw.PartId);
        DrawTextureRect(lit.Texture, rect, false, new Color(1, 1, 1, burns ?? (float)_burning[section].Shown));
        DrawSetTransformMatrix(Transform2D.Identity);
    }

    private static Rect2 Rect(PixelRect rect) => new(rect.X, rect.Y, rect.Width, rect.Height);
}
