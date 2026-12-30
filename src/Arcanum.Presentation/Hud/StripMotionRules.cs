namespace Arcanum.Presentation.Hud;

/// <summary>
/// How the lit parts of the bottom strip move in the Steamwoven look: how hard a column boils, how bright its light and a lamp are at a moment, how a new lamp blinks before it burns, and where the clots of light run on the
/// experience line. Everything is a function of the time in seconds, so the same time gives the same picture; all of it comes back after <see cref="Loop"/>. Units are the original's. Engine-free; the shaders of the viewer
/// draw from these numbers. (ARC-UI-6780)
/// </summary>
public static class StripMotionRules
{
    /// <summary>The time after which every movement is where it began, so the clock of a long game stays small.</summary>
    public const double Loop = 60;

    /// <summary>The strengths a player can choose for a movement, in percent; 100 is the look the owner chose.</summary>
    public static IReadOnlyList<int> Powers { get; } = [0, 25, 50, 75, 100, 125, 150];

    /// <summary>How hard a column boils, 0 to 1, by the share of its maximum that is left: not at all from a half on and in an empty column, the most from a tenth down.</summary>
    public static double Boil(double share)
    {
        if (!(share > 0)) return 0;
        var left = Math.Clamp((0.5 - share) / 0.4, 0, 1);
        return left * left * (3 - 2 * left);
    }

    /// <summary>What a column's light is multiplied by. Calm, it swells and fades once in five seconds; boiling, it is stronger and restless, at most <see cref="FastestLight"/> times a second, so it never flashes.</summary>
    /// <param name="column">0 for health, 1 for fatigue: they do not move together.</param>
    public static double ColumnLight(double time, int column, double boil, int liquid, int boiling)
    {
        var calm = 0.27 * Math.Sin(Turn(time, 12) + column * 2.1) * liquid / 100;
        double restless = 0, all = 0;
        for (var k = 1; k <= 6; k++)
        {
            var part = 1 / Math.Sqrt(k);
            restless += part * Math.Sin(Turn(time, 24 * k) + k * k * 1.7 + column * 2.9 * k);
            all += part;
        }
        return Math.Clamp(1 + calm + boil * (0.42 + 1.1 * restless / all) * boiling / 100, 0.17, 2.25);
    }

    /// <summary>The fastest part of a boiling column's light, in changes a second.</summary>
    public const double FastestLight = 24 * 6 / Loop;

    /// <summary>How bright a burning lamp is: about 1, with a faint tremble and a short dip about every twelve seconds, each lamp at its own time.</summary>
    public static double Lamp(double time, int lamp, int power)
    {
        double tremble = 0;
        for (var k = 0; k < 5; k++) tremble += Math.Sin(Turn(time, 71 + 67 * k + 13 * lamp % 29) + lamp * 1.9 + k * 2.3);
        var since = (Place(time) + lamp * 2.9 + 10.7) % 12 - 6;
        return 1 + (0.022 * tremble - 0.16 * Math.Exp(-since * since / 0.0025)) * power / 100;
    }

    /// <summary>How long a new lamp takes from its first blink until it burns steadily, and how much later the next new lamp to its right begins, all of them within <see cref="StrikeSpread"/>.</summary>
    public const double StrikeSeconds = 1.6, StrikeStep = 0.08, StrikeSpread = 0.4;

    // Each blink: when it begins, how fast it dies and how bright it is.
    private static readonly (double At, double Dies, double Bright)[] Blinks = [(0, .07, .55), (.22, .05, .35), (.50, .12, .95), (.78, .06, .45), (.98, .16, 1.1)];
    private const double Catches = 1.2;

    /// <summary>How bright a lamp is <paramref name="age"/> seconds after its first blink: dark before it, 1 from <see cref="StrikeSeconds"/> on. A weaker <paramref name="power"/> dims less between the blinks.</summary>
    public static double Strike(double age, int power)
    {
        if (age >= StrikeSeconds) return 1;
        if (!(age >= 0)) return 0;
        double bright = 0;
        foreach (var (at, dies, blink) in Blinks) if (age >= at) bright = Math.Max(bright, blink * Math.Exp(-(age - at) / dies));
        if (age > Catches)
        {
            // It catches, a little too bright, and settles exactly at 1.
            var way = (age - Catches) / (StrikeSeconds - Catches);
            bright = Math.Max(bright, 1 - Math.Pow(1 - way, 4) + 0.16 * Math.Sin(Math.PI * way) * (1 - way));
        }
        var depth = Math.Min(power, 100) / 100.0;
        // What a weak setting leaves of the blinking lies over a plain rise.
        return bright * depth + Math.Min(age / LevelGlide.Seconds, 1) * (1 - depth);
    }

    /// <summary>The two clots of light on the line from <paramref name="from"/> to <paramref name="to"/>: each runs the whole way in <see cref="ClotSeconds"/>, a half apart, and comes in and goes out beyond the ends.</summary>
    public static (double First, double Second) Clots(double time, double from, double to)
    {
        double At(double behind) => from - ClotRoom + (Place(time) / ClotSeconds + behind) % 1 * (to - from + 2 * ClotRoom);
        return (At(0), At(0.5));
    }

    public const double ClotSeconds = 5, ClotRoom = 14;

    /// <summary>The time within <see cref="Loop"/>; a time that is no number counts as the start.</summary>
    public static double Place(double time) => double.IsFinite(time) ? (time % Loop + Loop) % Loop : 0;

    // The angle of a movement that repeats a whole number of times in the loop.
    private static double Turn(double time, int times) => 2 * Math.PI * (Place(time) * times / Loop % 1);
}
