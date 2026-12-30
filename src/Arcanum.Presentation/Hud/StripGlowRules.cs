namespace Arcanum.Presentation.Hud;

/// <summary>How strong the light of the bottom strip's lamps and columns is.</summary>
public enum StripGlowStrength { Weak, Medium, Strong }

/// <summary>
/// The light the lit parts of the bottom strip throw on the kit's strip under them in the Steamwoven look: the liquid of the health and fatigue columns and the burning tubes of the experience strip, each a line of
/// light with its own colour. A place is lit by the share of the line it sees, so a low column gives little light and an empty one none; the light ends at <see cref="ColumnReach"/> and <see cref="TubeReach"/>.
/// Units are the original's, from the strip's top left corner. Engine-free; the viewer's shader does the same sum for each pixel. (ARC-UI-5807)
/// </summary>
public static class StripGlowRules
{
    /// <summary>How far the light goes from the liquid and from a tube, and the distance over which it halves close to them.</summary>
    public const float ColumnReach = 30, ColumnSoft = 6, TubeReach = 15, TubeSoft = 4;

    /// <summary>A tube is short beside its distance to the brass, so its light is raised to look as strong as the column's.</summary>
    public const float TubeGain = 4;

    /// <summary>The top and the bottom of the tubes.</summary>
    public const float TubeTop = 41, TubeBottom = 45.3f;

    /// <summary>The left and the right end of the ten tubes, in the order of <see cref="AreaExperienceStripLayout.Rows"/> (the kit's tubes, <c>RAIL_TUBES</c> of <c>tools/steamwoven_ui/strips/gauge_kit.py</c>, at 3.6 master pixels a unit).</summary>
    public static IReadOnlyList<(float Left, float Right)> Tubes { get; } =
        [.. new[] { (802, 852), (942, 991), (1081, 1134), (1224, 1274), (1364, 1415), (1484, 1541), (1624, 1678), (1765, 1818), (1905, 1958), (2046, 2099) }.Select(tube => (tube.Item1 / 3.6f, tube.Item2 / 3.6f))];

    /// <summary>The light's colours, linear parts of red, green and blue: those of the liquids and of the burning tube.</summary>
    public static readonly (float R, float G, float B) Health = (1, .06f, .03f), Poisoned = (.55f, 1, .12f), Tube = (1, .06f, .03f);

    /// <summary>The fatigue column's light is blue alone and has a strength of its own, near the red's to the eye: the shader raises only the blue of what it falls on, and warm metal only to a limit, or brass would turn to silver.</summary>
    public const float FatigueGain = .6f;

    /// <summary>What the light is multiplied by.</summary>
    public static float Gain(StripGlowStrength strength) => strength switch
    {
        StripGlowStrength.Weak => 2,
        StripGlowStrength.Medium => 4.5f,
        StripGlowStrength.Strong => 9,
        _ => throw new ArgumentOutOfRangeException(nameof(strength)),
    };

    /// <summary>The rectangle of a column's liquid <paramref name="level"/> units high in <paramref name="gauge"/> of the 800 × 600 screen, or null when it is empty.</summary>
    public static (float Left, float Top, float Right, float Bottom)? Liquid((int X, int Y, int Width, int Height) gauge, double level)
    {
        if (!(level > 0)) return null;
        var top = gauge.Y - AreaGameBarLayout.BottomTop;
        return (gauge.X, (float)(top + gauge.Height - Math.Min(level, gauge.Height)), gauge.X + gauge.Width, top + gauge.Height);
    }

    /// <summary>
    /// The light at a place <paramref name="across"/> units beside a line's surface and <paramref name="along"/> units along it, for a line from <paramref name="from"/> to <paramref name="to"/>: 1 at the middle of a long
    /// line's surface, 0 from <paramref name="reach"/> on.
    /// </summary>
    public static float Light(float across, float along, float from, float to, float soft, float reach)
    {
        if (to <= from) return 0;
        var beside = Math.Max(across, 0);
        var past = Math.Max(Math.Max(from - along, along - to), 0);
        var r = beside + soft;
        double Side(float end) => (end - along) / Math.Sqrt(r * r + (end - along) * (end - along));
        var near = Math.Max(0, 1 - Math.Sqrt(beside * beside + past * past) / reach);
        return (float)((Side(to) - Side(from)) / 2 * soft / r * near * near);
    }
}
