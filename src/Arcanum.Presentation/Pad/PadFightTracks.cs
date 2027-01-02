using Arcanum.Session.Launcher;

namespace Arcanum.Presentation.Pad;

/// <summary>How far the motion of an element is at a moment. Place, price and end are whole on the first frame; only an accent takes the time.</summary>
/// <param name="Run">0 to 1 while the element opens, for what runs along a line.</param>
/// <param name="Open">The same with the easing of its style, for what grows.</param>
/// <param name="Change">0 to 1 after it changed, with the easing.</param>
/// <param name="Opacity">Of the whole element.</param>
/// <param name="Moves">The next frame looks different without a change of the picture.</param>
/// <param name="Idle">0 to 1 while something runs at rest (<see cref="PadFightIdle"/>); null: nothing does.</param>
public readonly record struct PadFightPhase(double Run, double Open, double Change, double Opacity, bool Moves, double? Idle = null)
{
    public static PadFightPhase Rest { get; } = new(1, 1, 1, 1, false);
}

/// <summary>What an element shows, what it showed before, and since when.</summary>
public sealed class PadFightTrack<T> where T : class
{
    private const double Never = double.NegativeInfinity;
    private double _entered = Never, _changed = Never, _last = Never, _left = Never;
    private T? _gone;

    public T? Now { get; private set; }
    /// <summary>What stood there before the last change whose accent runs; null when it was opened.</summary>
    public T? Before { get; private set; }

    internal void Feed(T? next, double time, bool opens, double gap)
    {
        // Whatever comes next cuts what was fading.
        _gone = null;
        if (next is not null && Now is null) (_entered, _changed, _last, Before) = (time, Never, Never, null);
        else if (next is null && Now is not null) { if (!opens) (_gone, _left) = (Now, time); }
        else if (next is not null && !next.Equals(Now))
        {
            if (time - _last >= gap) (_changed, Before) = (time, Now);
            _last = time;
        }
        Now = next;
    }

    /// <summary>What is drawn now, and how far its motion is; null when nothing is.</summary>
    /// <param name="idle">What runs again and again while the element is open; only the whole motion has it.</param>
    public (T What, PadFightPhase Phase)? At(double time, PadFightMotion style, PadFightMotions all, FightMarksMotion motion, PadFightIdle? idle = null)
    {
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(all);
        static double Part(double passed, double whole) => Math.Clamp(passed / whole, 0, 1);
        if (Now is { } now)
        {
            if (motion == FightMarksMotion.Off) return (now, PadFightPhase.Rest);
            var run = Part(time - _entered, motion == FightMarksMotion.Calm ? all.Calm.Enter : style.Enter);
            if (motion == FightMarksMotion.Calm) return (now, PadFightPhase.Rest with { Opacity = all.Calm.From + (1 - all.Calm.From) * run, Moves = run < 1 });
            var changed = Part(time - _changed, style.Change);
            var rests = idle is not null && run >= 1 ? (time - _entered - style.Enter) % idle.Every / idle.Run : 1;
            return (now, new(run, PadFightEasing.At(all.Easing[style.Easing], run), PadFightEasing.At(all.Easing[style.Easing], changed), 1, run < 1 || changed < 1 || rests < 1, rests < 1 ? rests : null));
        }
        if (_gone is not { } gone || motion == FightMarksMotion.Off) return null;
        var left = 1 - Part(time - _left, motion == FightMarksMotion.Calm ? all.Calm.Exit : style.Exit);
        return left > 0 ? (gone, PadFightPhase.Rest with { Opacity = left, Moves = true }) : null;
    }
}

/// <summary>The elements of a fight over the time. It is told every picture; one like the last starts nothing.</summary>
public sealed class PadFightTracks(PadFightMotions motions)
{
    public PadFightTrack<PadFightReach> Reach { get; private set; } = new();
    public PadFightTrack<PadFightWay> Way { get; private set; } = new();
    public PadFightTrack<PadFightTarget> Target { get; private set; } = new();
    public PadFightTrack<PadFightSpell> Spell { get; private set; } = new();
    /// <summary>The area has no style of its own yet, but the reach steps back under it.</summary>
    public PadFightArea? Area { get; private set; }

    /// <param name="time">Milliseconds of a clock that only goes forward.</param>
    /// <returns>True when the picture is another one.</returns>
    public bool Feed(PadFightPicture? picture, double time)
    {
        var (reach, way, area, spell) = (picture?.Reach, picture?.Way, picture?.Area, picture?.Spell);
        // Only one that is struck has a style; who is helped or used is marked as in the world.
        var target = picture?.Target is { Foe: true } foe ? foe : null;
        if (Equals(reach, Reach.Now) && Equals(way, Way.Now) && Equals(area, Area) && Equals(target, Target.Now) && Equals(spell, Spell.Now)) return false;
        var opens = reach is not null && Reach.Now is null || way is not null && Way.Now is null || area is not null && Area is null || spell is not null && Spell.Now is null
            || target is { Aside: PadFightAside.None } && Target.Now is null;
        Reach.Feed(reach, time, opens, motions.RestartGap);
        Way.Feed(way, time, opens, motions.RestartGap);
        Target.Feed(target, time, opens, motions.RestartGap);
        Spell.Feed(spell, time, opens, motions.RestartGap);
        Area = area;
        return true;
    }

    /// <summary>The target fell or is gone: it is unmarked at once, and nothing of it fades.</summary>
    public void DropTarget() => Target = new();

    /// <summary>Another scene: nothing of this one fades.</summary>
    public void Clear() => (Reach, Way, Target, Spell, Area) = (new(), new(), new(), new(), null);
}

/// <summary>The easing of a motion: a cubic curve from (0, 0) to (1, 1) by its two handles, as in CSS.</summary>
public static class PadFightEasing
{
    public static double At(IReadOnlyList<double> handles, double x)
    {
        ArgumentNullException.ThrowIfNull(handles);
        if (x is <= 0 or >= 1) return Math.Clamp(x, 0, 1);
        static double Curve(double a, double b, double t) => 3 * a * t * (1 - t) * (1 - t) + 3 * b * t * t * (1 - t) + t * t * t;
        var (low, high) = (0d, 1d);
        for (var i = 0; i < 24; i++) { var middle = (low + high) / 2; if (Curve(handles[0], handles[2], middle) < x) low = middle; else high = middle; }
        return Curve(handles[1], handles[3], (low + high) / 2);
    }
}
