using Arcanum.Presentation.Hud;

namespace Arcanum.Presentation.Pad;

/// <summary>
/// The way of the pad's experience strip to a new value, as the accepted prototype moves it: each lamp that a gain wins has a run of the line of its own. With one lamp or none a run takes the time of its way (<see cref="StripLineRun"/>); with several every
/// run after the first is short, and all of them stay within <see cref="Longest"/>. Of a gain that wins more than fits there only the run of the last lamp is shown, and the strip tells its sum. After the tenth lamp one more run brings the level. The value itself changes at once; this is only what is drawn.
/// </summary>
public sealed class PadStripRun : IStripRun
{
    /// <summary>The seconds of every run after the first, and of all runs together where a gain wins several lamps.</summary>
    public const double Further = .18, Longest = 1.2;

    /// <summary>How long the strip tells of a new level or of a sum.</summary>
    public const double TellSeconds = 2.6;

    private const int Lamped = 10, InALevel = Lamped + 1;

    private readonly double[] _struck = [.. Enumerable.Repeat(double.PositiveInfinity, Lamped)];
    private (int Level, int Experience, int? Progress)? _value;
    // The parts of the way from level 0 that are drawn, how many runs to the right end come yet, and how long the last one takes.
    private int _all, _runs, _rest, _sum, _told;
    private double _from, _to, _age, _takes, _last, _sinceLevel = double.PositiveInfinity, _sinceSum = double.PositiveInfinity;

    public double Line { get; private set; }
    public int Lamps => _all % InALevel;
    public bool Growing { get; private set; }
    public double SinceEnd { get; private set; } = double.PositiveInfinity;
    public bool Moving => Growing || SinceEnd < StripLineRun.EndSeconds || _struck.Any(age => age < StripMotionRules.StrikeSeconds);

    /// <summary>The seconds since a lamp's first blink; infinity when it did not come on by a gain.</summary>
    public double Struck(int lamp) => _struck[lamp];

    /// <summary>What the strip tells for a while: a level that was reached, and the sum of a gain whose runs are not all shown.</summary>
    public IReadOnlyList<string> Tells =>
    [
        .. _sinceLevel < TellSeconds ? [$"New level: {_all / InALevel}"] : Array.Empty<string>(),
        .. _sinceSum < TellSeconds ? [$"Experience +{_told}"] : Array.Empty<string>(),
    ];

    /// <summary>Takes the hero's values. With <paramref name="afresh"/>, another game, a first value and one that is less than before stand at once and nothing is told.</summary>
    /// <param name="still">Nothing moves: a gain stands at once, and a level is told all the same.</param>
    public void To(int level, int experience, int? progress, bool afresh, bool still)
    {
        var (before, value) = (_value, (level, experience, progress));
        if (before == value && !afresh) { if (still && Growing) Stand(); return; }
        _value = value;
        var (lamps, rest) = progress is { } way ? AreaExperienceStripLayout.Split(way) : (0, 0);
        var all = level * InALevel + lamps;
        if (afresh || before is not { Progress: not null } old || progress is null || level < old.Level || experience < old.Experience || all < _all)
        {
            (_all, _rest, _sinceLevel, _sinceSum) = (all, rest, double.PositiveInfinity, double.PositiveInfinity);
            Stand();
            return;
        }
        var (won, gained) = (all - _all, experience - old.Experience);
        _rest = rest;
        if (still)
        {
            if (level > old.Level) _sinceLevel = 0;
            _all = all;
            Stand();
            return;
        }
        // A gain while the line still grows belongs to the same sum.
        _sum = Growing ? _sum + gained : gained;
        _last = Takes(won > 0 ? 0 : Line, rest);
        if (won == 0) { Go(rest, _last); return; }
        var first = Takes(Line, StripLineRun.Full);
        _runs = won;
        if (won > 1)
        {
            _last = Math.Min(_last, StripLineRun.ShortSeconds);
            var room = Longest - (won - 1) * Further - _last;
            if (room >= Further) first = Math.Min(first, room);
            else
            {
                if ((all - 1) / InALevel > _all / InALevel) _sinceLevel = 0;
                (_all, _runs, Line, first, _told, _sinceSum) = (all - 1, 1, 0, Longest - _last, _sum, 0);
                for (var lamp = 0; lamp < _struck.Length; lamp++) _struck[lamp] = lamp >= Lamps ? double.PositiveInfinity : lamp >= Lamps - (won - 1) ? 0 : _struck[lamp];
            }
        }
        Go(StripLineRun.Full, first);
    }

    /// <summary>Moves on by <paramref name="seconds"/>; a time that is no number or runs backwards counts as none.</summary>
    public void Step(double seconds)
    {
        if (!(seconds > 0) || !double.IsFinite(seconds)) return;
        (SinceEnd, _sinceLevel, _sinceSum) = (SinceEnd + seconds, _sinceLevel + seconds, _sinceSum + seconds);
        for (var i = 0; i < _struck.Length; i++) _struck[i] += seconds;
        if (!Growing) return;
        _age += seconds;
        // A long frame can hold the ends of several runs.
        while (_age >= _takes)
        {
            (Line, Growing) = (_to, false);
            if (_runs == 0) return;
            var over = _age - _takes;
            (_runs, _all, SinceEnd, Line) = (_runs - 1, _all + 1, over, 0);
            if (Lamps == 0) { _sinceLevel = over; Array.Fill(_struck, double.PositiveInfinity); }
            else _struck[Lamps - 1] = over;
            if (_runs > 0) Go(StripLineRun.Full, Further); else Go(_rest, _last);
            _age = over;
            if (!Growing) return;
        }
        var way = _age / _takes;
        Line = _from + (_to - _from) * way * way * (3 - 2 * way);
    }

    private void Go(double to, double takes) => (_from, _to, _age, _takes, Growing) = (Line, to, 0, takes, to != Line || _runs > 0);

    // What is drawn is the value itself.
    private void Stand()
    {
        if (_value is { } value) _all = value.Level * InALevel + (value.Progress is { } way ? AreaExperienceStripLayout.Split(way).Item1 : 0);
        (Line, Growing, _runs, SinceEnd) = (_rest, false, 0, double.PositiveInfinity);
        Array.Fill(_struck, double.PositiveInfinity);
    }

    private static double Takes(double from, double to) => StripLineRun.ShortSeconds + (StripLineRun.LongSeconds - StripLineRun.ShortSeconds) * Math.Abs(to - from) / StripLineRun.Full;
}
