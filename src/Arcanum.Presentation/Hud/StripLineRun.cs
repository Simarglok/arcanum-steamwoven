namespace Arcanum.Presentation.Hud;

/// <summary>
/// The way of the experience line and its lamps to a new value. Within a section the line grows to its new place. When a gain passes one lamp or several, or a level, it grows once to the right end, there the lamps change to
/// those of the new value, and it grows once from the left to its new place. A gain on the way goes on from where the line stands. The value itself changes at once; this is only what is drawn. (ARC-UI-6780)
/// </summary>
public sealed class StripLineRun : IStripRun
{
    /// <summary>The time of a way over no length and over the whole line.</summary>
    public const double ShortSeconds = 0.25, LongSeconds = 1.1;

    /// <summary>The drawn end at which the line is full.</summary>
    public const double Full = 100;

    private readonly double[] _struck = [.. Enumerable.Repeat(double.PositiveInfinity, 10)];
    private int? _progress;
    private int _whole, _rest;
    private bool _passes;
    private double _from, _to, _age, _takes;

    /// <summary>How far the line reaches now, in percent of its length.</summary>
    public double Line { get; private set; }

    /// <summary>How many lamps burn now.</summary>
    public int Lamps { get; private set; }

    /// <summary>The line has not reached its place yet.</summary>
    public bool Growing { get; private set; }

    /// <summary>The seconds since the line last reached the right end on a gain, or infinity.</summary>
    public double SinceEnd { get; private set; } = double.PositiveInfinity;

    /// <summary>Something still moves: the line, a new lamp or the sparks at the end.</summary>
    public bool Moving => Growing || SinceEnd < EndSeconds || _struck.Any(age => age < StripMotionRules.StrikeSeconds);

    /// <summary>How long the sparks at the right end live.</summary>
    public const double EndSeconds = 0.7;

    /// <summary>The seconds since a lamp's first blink: below 0 while it waits for its turn, infinity when it did not come on by a gain.</summary>
    public double Struck(int lamp) => _struck[lamp];

    /// <summary>Takes the hero's progress in thousandths (null: none). <paramref name="atOnce"/>, a first value and none stand at once; any other new value is a gain, a smaller one a new level.</summary>
    public void To(int? progress, bool atOnce)
    {
        if (progress == _progress && !atOnce) return;
        var (whole, rest) = Parts(progress);
        var passes = _passes || whole != _whole || progress < _progress;
        atOnce |= _progress is null || progress is null;
        (_progress, _whole, _rest) = (progress, whole, rest);
        if (atOnce)
        {
            (Line, Lamps, Growing, _passes, SinceEnd) = (rest, whole, false, false, double.PositiveInfinity);
            Array.Fill(_struck, double.PositiveInfinity);
            return;
        }
        // Already on the way to the right end, it goes on there.
        if (_passes) return;
        _passes = passes;
        Go(passes ? Full : rest);
    }

    /// <summary>Moves on by <paramref name="seconds"/>; a time that is no number or runs backwards counts as none.</summary>
    public void Step(double seconds)
    {
        if (!(seconds > 0) || !double.IsFinite(seconds)) return;
        SinceEnd += seconds;
        for (var i = 0; i < _struck.Length; i++) _struck[i] += seconds;
        if (!Growing) return;
        _age += seconds;
        if (_age < _takes)
        {
            var way = _age / _takes;
            Line = _from + (_to - _from) * way * way * (3 - 2 * way);
            return;
        }
        var over = _age - _takes;
        (Line, Growing) = (_to, false);
        if (!_passes) return;
        _passes = false;
        var late = 0.0;
        for (var i = 0; i < _struck.Length; i++)
        {
            if (i >= _whole) { _struck[i] = double.PositiveInfinity; continue; }
            if (i < Lamps) continue;
            _struck[i] = over - late;
            late = Math.Min(late + StripMotionRules.StrikeStep, StripMotionRules.StrikeSpread);
        }
        (Lamps, SinceEnd, Line) = (_whole, over, 0);
        Go(_rest);
    }

    private void Go(double to)
    {
        // A line that is full already (progress 1000) still arrives at the end, or the lamps would never change.
        (_from, _to, _age, Growing) = (Line, to, 0, to != Line || _passes);
        _takes = ShortSeconds + (LongSeconds - ShortSeconds) * Math.Abs(to - Line) / Full;
    }

    // The same split as the drawn pieces': whole lamps and the percent of the line.
    private static (int Whole, int Percent) Parts(int? progress)
    {
        var pieces = AreaExperienceStripLayout.Pieces(progress);
        var line = AreaExperienceStripLayout.Rows[^1].Art;
        return (Math.Min(pieces.Count(piece => piece.Art != line), 10), pieces.LastOrDefault(piece => piece.Art == line).WidthPercent);
    }
}
