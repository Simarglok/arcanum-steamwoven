using Arcanum.Presentation.Hud;
using Arcanum.Session.Launcher;

namespace Arcanum.Presentation.Pad;

/// <summary>Who has the turn and who follows, as the HUD shows it.</summary>
/// <param name="Acts">The first one has the turn; else only the hero is seen and somebody he does not see has it.</param>
/// <param name="Turns">The one who acts and those behind him, no more than there are plates for.</param>
/// <param name="More">How many more the hero sees.</param>
public sealed record PadOrderShown(bool Acts, IReadOnlyList<PadFightTurn> Turns, int More)
{
    /// <summary>Another order for the eye is one where another acts: only then the accent runs.</summary>
    public bool Equals(PadOrderShown? other) => other is not null && Acts == other.Acts && Turns.Count > 0 && other.Turns.Count > 0 && Turns[0] == other.Turns[0];
    public override int GetHashCode() => Turns.Count > 0 ? Turns[0].GetHashCode() : 0;
}

/// <summary>The points of the turn as the HUD shows them.</summary>
/// <param name="Lamps">What is left, what the plan takes and how many there were; while another acts the running lights.</param>
public sealed record PadPointsShown(PadTurnLamps Lamps)
{
    /// <summary>The running lights step without an accent.</summary>
    public bool Equals(PadPointsShown? other) => other is not null && Lamps with { Cue = Another(Lamps) } == other.Lamps with { Cue = Another(other.Lamps) };
    public override int GetHashCode() => (Lamps with { Cue = Another(Lamps) }).GetHashCode();
    private static int? Another(PadTurnLamps lamps) => lamps.Cue is null ? null : 0;
}

/// <summary>Who is in the order of the turns.</summary>
public static class PadFightOrder
{
    /// <summary>Somebody counts as seen only where that is known: he stands open on the screen, or the hero's own sight reaches him. Where the camera is tells nothing of one behind a wall.</summary>
    /// <param name="hero">The hero's own sight; null: it cannot be told, as of one that prowls.</param>
    public static bool Sees(bool open, bool? hero) => open || hero == true;

    /// <summary>
    /// The order as the hero knows it. One he does not see is not in it, and nothing says so: while that one acts, the last one before him whom the hero sees keeps the turn, in place of the hero, who would be told that he may act, the next one he sees.
    /// With nobody seen but the hero he stands there alone and has no turn.
    /// </summary>
    /// <param name="count">All who take part, in the order of the round.</param>
    /// <param name="current">The one who acts.</param>
    /// <param name="hero">The place of the hero; less than 0: he is not in it.</param>
    /// <param name="seen">The hero sees the one at this place.</param>
    /// <returns>The places in the round, from the one who acts, and whether he does.</returns>
    public static (IReadOnlyList<int> Places, bool Acts) Of(int count, int current, int hero, Func<int, bool> seen)
    {
        ArgumentNullException.ThrowIfNull(seen);
        if (count <= 0 || current < 0 || current >= count) return ([], false);
        int[] known = [.. Enumerable.Range(0, count).Select(i => (current + i) % count).Where(place => place == hero || seen(place))];
        if (known.Length == 0) return ([], false);
        if (known[0] == current) return (known, true);
        // From the nearest before the one who acts to the farthest.
        var at = Array.FindLastIndex(known, place => place != hero);
        return at < 0 ? (known, false) : ([.. known[at..], .. known[..at]], true);
    }
}

/// <summary>How the order of the turns and the points look in this frame: the chosen styles and how far their motion is.</summary>
public sealed record PadHudRound(FightMarksChoice Choice, string Theme)
{
    public static PadHudRound Usual { get; } = new(FightMarksChoice.Workshop, PadThemes.Usual);

    public PadFightPhase Order { get; init; } = PadFightPhase.Rest;
    public PadFightPhase Points { get; init; } = PadFightPhase.Rest;
    /// <summary>What the points showed before the change whose accent runs; null without one.</summary>
    public PadTurnLamps? Before { get; init; }

    internal string OrderStyle => PadFightTable.Number(Choice[FightMark.Order]);
    internal string PointsStyle => PadFightTable.Number(Choice[FightMark.Points]);
    /// <summary>Everybody in the order has his picture, not only the one who acts.</summary>
    internal bool AllPictured => OrderStyle == "36" ? Choice[FightMark.Order] != "36b" : Choice[FightMark.Order] == "37a";
    /// <summary>The hero has a lamp for each of his own points and no more.</summary>
    internal bool OwnPlaces => Choice[FightMark.Points] == "38b";

    internal PadColour Ink(string name, double strength = 1) => PadFightTable.Standard.Colour(Theme, name) with { A = (byte)Math.Round(255 * Math.Clamp(strength, 0, 1)) };
}

/// <summary>Since when the order and the points show what they show. Names, pictures, numbers and prices are right in the first frame; only an accent takes the time.</summary>
public sealed class PadHudRoundTracks
{
    private readonly PadFightTable _table = PadFightTable.Standard;
    private PadFightTrack<PadOrderShown> _order = new();
    private PadFightTrack<PadPointsShown> _points = new();

    /// <summary>The next frame looks different without a change of the facts.</summary>
    public bool Moves { get; private set; }

    /// <param name="facts">What the HUD tells now; null: it does not stand.</param>
    /// <param name="time">Milliseconds of a clock that only goes forward.</param>
    public PadHudRound Step(PadHudFacts? facts, FightMarksChoice choice, string theme, double time)
    {
        ArgumentNullException.ThrowIfNull(choice);
        var gap = _table.Motion.RestartGap;
        // Who is out of the fight leaves the screen at once: nothing stands there for a turn that is over.
        _order.Feed(facts is { Order.Count: > 0 } ? facts.Turns : null, time, opens: true, gap);
        _points.Feed(facts is { Points: not null } or { Acting: not null } ? new(facts!.Lamps) : null, time, opens: true, gap);
        var round = new PadHudRound(choice, theme);
        var order = _order.At(time, PadOrderLook.MotionOf(round.OrderStyle), _table.Motion, choice.Motion)?.Phase ?? PadFightPhase.Rest;
        var points = _points.At(time, PadPointsLook.MotionOf(round.PointsStyle), _table.Motion, choice.Motion)?.Phase ?? PadFightPhase.Rest;
        Moves = order.Moves || points.Moves;
        return round with { Order = order, Points = points, Before = points.Change < 1 && _points.Before is { Lamps: { Cue: null } before } ? before : null };
    }

    /// <summary>Another scene: nothing of this one goes on.</summary>
    public void Clear() => (_order, _points, Moves) = (new(), new(), false);
}
