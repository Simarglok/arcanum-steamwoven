using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// The light of the pad's strip of the experience: the burning lamps and the line, which move as those of the bottom strip do in HD, by the same rules (<see cref="StripMotionRules"/>). On a gain the line runs to
/// its end and a new lamp blinks and burns, each lamp with a run of its own (<see cref="PadStripRun"/>); at rest the lamps tremble faintly and a current runs in the line. It lies over the canvas of the HUD, which draws the holder and what is dark, and is drawn anew only when a lamp comes or goes:
/// all movement is in the shaders. The player's strengths of these movements hold here too (<see cref="HdEffects"/>); they ask for no HD, as the pad's interface looks the same without it.
/// </summary>
internal sealed partial class PadStripLight : Control
{
    private const string LampCode = """
        shader_type canvas_item;
        uniform float lamp[10];                   // how bright each lamp burns, about 1
        uniform float from = 0.0;                 // the middle of the gap before the first lamp, and from one lamp to the next, pixels
        uniform float step_to = 1.0;
        varying vec2 at;
        void vertex() { at = VERTEX; }
        void fragment() {
            float burns = lamp[clamp(int((at.x - from) / step_to), 0, 9)];
            COLOR = vec4(COLOR.rgb * max(burns, 1.0) + max(burns - 1.0, 0.0) * vec3(0.5, 0.35, 0.2), COLOR.a * min(burns, 1.0));
        }
        """;
    private const string LineCode = """
        shader_type canvas_item;
        uniform float line_end = 0.0;             // pixels
        varying vec2 at;
        void vertex() { at = VERTEX; }
        void fragment() { COLOR.a *= clamp(line_end - at.x + 0.5, 0.0, 1.0); }
        """;
    // The current is made for the strip of the mouse: there the line begins at this place, and one unit of it is so many of the pad's.
    private const float CurrentFrom = 216, CurrentMiddle = 48.5f, CurrentUnit = 1.5f;
    private const double Rim = 1.5;

    private static readonly StringName LampName = "lamp", FromName = "from", StepName = "step_to", EndName = "line_end";
    private static Shader? _lampShader, _lineShader;

    private readonly Control _lampView = new() { Name = "Lamps", MouseFilter = MouseFilterEnum.Ignore }, _lineView = new() { Name = "Line", MouseFilter = MouseFilterEnum.Ignore };
    private readonly ShaderMaterial _lampMaterial = new() { Shader = _lampShader ??= new Shader { Code = LampCode } }, _lineMaterial = new() { Shader = _lineShader ??= new Shader { Code = LineCode } };
    private readonly AreaLineCurrentView _current = new();
    private readonly AreaStripLife _life = new() { Runs = true };
    private readonly LevelGlide[] _burning = [.. Enumerable.Range(0, 10).Select(_ => new LevelGlide())];
    private readonly float[] _shines = new float[10];
    private (Rect2[] Lamps, Rect2 Line, double Scale, PadKitPictures Parts, int Made, PadPart Lamp, PadPart LinePart)? _laid;
    private SessionExperienceView? _shown;

    /// <summary>The way of the line and the lamps to the value that holds.</summary>
    internal PadStripRun Run { get; } = new();

    /// <summary>The lamps and the line move.</summary>
    internal static bool Alive => StripGlow.Effects is { Glow: true, Animation: true };

    public PadStripLight()
    {
        (Name, MouseFilter, Visible) = ("PadStripLight", MouseFilterEnum.Ignore, false);
        (_lampView.Material, _lineView.Material) = (_lampMaterial, _lineMaterial);
        AddChild(_lampView); AddChild(_lineView); AddChild(_current); AddChild(_life);
        _lampView.Draw += DrawLamps;
        _lineView.Draw += DrawLine;
        _life.Beat += Beat;
    }

    /// <summary>Where the lamps and the line lie on the screen, and the parts they are drawn with.</summary>
    /// <param name="hero">The level, the experience and the way to the next level.</param>
    /// <param name="atOnce">It is another game: nothing runs to the new value.</param>
    public void Lay(Rect2[] lamps, Rect2 line, double scale, PadKitPictures parts, PadPart lamp, PadPart linePart, SessionExperienceView hero, bool atOnce)
    {
        if (_laid is not { } laid || !laid.Lamps.AsSpan().SequenceEqual(lamps) || laid.Line != line || laid.Scale != scale || laid.Made != parts.Count || laid.Lamp != lamp || laid.LinePart != linePart)
        {
            _laid = (lamps, line, scale, parts, parts.Count, lamp, linePart);
            var step = lamps.Length > 1 ? lamps[1].Position.X - lamps[0].Position.X : 1;
            _lampMaterial.SetShaderParameter(StepName, step);
            _lampMaterial.SetShaderParameter(FromName, lamps[0].Position.X - (step - lamps[0].Size.X) / 2);
            var unit = (float)scale * CurrentUnit;
            (_current.Scale, _current.Position) = (new(unit, unit), new Vector2(line.Position.X + (float)(Rim * scale), line.GetCenter().Y) - new Vector2(CurrentFrom, CurrentMiddle) * unit);
            _current.Field = new(CurrentFrom - 12, 37, Length + 26, 20);
            _lampView.QueueRedraw(); _lineView.QueueRedraw();
        }
        // Hidden for a while, by a window or a talk, it tells on its return what was gained meanwhile.
        if (_shown != hero || atOnce) { Run.To(hero.Level, hero.Experience, hero.Progress, atOnce || _shown is null, !Alive); Burn(atOnce || !Visible); }
        (_shown, Visible) = (hero, true);
        Shine(StripMotionRules.Place(_life.Now), 0);
    }

    // The length of the line in the units of its current.
    private float Length => _laid is { } laid ? (float)((laid.Line.Size.X / laid.Scale - 2 * Rim) / CurrentUnit) : 0;

    private void Beat(double now, double delta)
    {
        if (_laid is null) return;
        var (lamps, drawn) = (Run.Lamps, _burning.Count(lamp => lamp.Shown > 0));
        if (!Alive && Run.Growing && _shown is { } hero) Run.To(hero.Level, hero.Experience, hero.Progress, false, true);
        Run.Step(delta);
        foreach (var lamp in _burning) lamp.Step(delta);
        if (lamps != Run.Lamps) Burn(false);
        Shine(now, delta);
        if (drawn != _burning.Count(lamp => lamp.Shown > 0)) _lampView.QueueRedraw();
    }

    // A new lamp is there at once and its blinking dims it; one that goes out fades.
    private void Burn(bool atOnce)
    {
        for (var i = 0; i < _burning.Length; i++) _burning[i].To(i < Run.Lamps ? 1 : 0, atOnce || !Alive || i < Run.Lamps);
        _lampView.QueueRedraw();
    }

    private void Shine(double now, double delta)
    {
        if (_laid is not { } laid) return;
        var (flicker, current) = Alive ? (StripGlow.Effects.LampFlicker, StripGlow.Effects.Current) : (0, 0);
        // Nearer to the eye than the bar of the mouse, a new lamp dims only by half between its blinks.
        for (var i = 0; i < _shines.Length; i++) _shines[i] = (float)(_burning[i].Shown * StripMotionRules.Strike(Run.Struck(i), Math.Min(flicker, 100) / 2) * StripMotionRules.Lamp(now, i, flicker));
        _lampMaterial.SetShaderParameter(LampName, _shines);
        var end = CurrentFrom + Length * (float)Run.Line / 100;
        var pixel = _current.Position.X + end * _current.Scale.X;
        // At rest the line ends on a whole pixel.
        _lineMaterial.SetShaderParameter(EndName, Run.Line <= 0 ? laid.Line.Position.X - 99 : Run.Growing ? pixel : MathF.Round(pixel));
        _current.Beat(now, delta, Run, CurrentFrom, end, CurrentFrom + Length, _current.Scale.X, current);
    }

    private void DrawLamps()
    {
        if (_laid is not { } laid) return;
        for (var i = 0; i < laid.Lamps.Length; i++)
            if (_burning[i].Shown > 0) laid.Parts.Draw(_lampView, new(PadMarkKind.Part, default, PadPicture.White) { Part = laid.Lamp }, laid.Lamps[i], null, laid.Scale);
    }

    private void DrawLine()
    {
        if (_laid is { } laid) laid.Parts.Draw(_lineView, new(PadMarkKind.Part, default, PadPicture.White) { Part = laid.LinePart }, laid.Line, null, laid.Scale);
    }
}
