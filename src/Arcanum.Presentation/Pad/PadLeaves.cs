using Arcanum.Session.Launcher;

namespace Arcanum.Presentation.Pad;

/// <summary>A page that turns over. All of it follows from the time: how far it is over runs from <paramref name="From"/> to <paramref name="To"/>, 0 at the right and 1 at the left.</summary>
/// <param name="Page">The page at the right that is lifted; its back is the next one at the left.</param>
/// <param name="Way">Where its outer edge ran ahead to before, 1 to the left and −1 to the right.</param>
/// <param name="Lean">Where it runs ahead to now.</param>
public readonly record struct PadLeaf(int Page, double At, double Seconds, double From, double To, double Way, double Lean)
{
    public bool Goes(double now) => now < At + Seconds;

    /// <summary>How far the page is over.</summary>
    public double Over(double now)
    {
        var part = Math.Clamp((now - At) / Seconds, 0, 1);
        return PadLeaves.Mix(From, To, From is 0 or 1 ? .3 * part + .7 * part * part * (3 - 2 * part) : 1 - Math.Pow(1 - part, 1.7));
    }

    public double Ahead(double now) => PadLeaves.Mix(Way, Lean, Math.Clamp((now - At) / PadLeaves.Swing, 0, 1));
}

/// <summary>The edge of a strip of a bent page.</summary>
/// <param name="X">From the spine to the right.</param>
/// <param name="Z">Up from the book.</param>
/// <param name="Slope">Of the strip before it: 0 flat at the right, half a turn flat at the left.</param>
public readonly record struct PadBend(double X, double Z, double Slope);

/// <summary>The turns of the pages of a writing. The page that counts changes at the press; what is in the air is only drawn and never waited for.</summary>
public static class PadLeaves
{
    /// <summary>The seconds of a turn, the most of one that makes room for the next, the least of one that goes back from the air, the fade where the player wants calm, and how soon the outer edge runs the other way.</summary>
    public const double Whole = .6, Hurry = .17, Return = .2, Calm = .12, Swing = .13;
    private const int Most = 3;
    // How far the outer edge runs ahead of the spine, in half turns, and the units of a page that are laid as one flat piece.
    private const double Bend = .56, Strip = 8;

    internal static double Mix(double from, double to, double part) => from + (to - from) * part;

    /// <summary>Turns on (1) or back (−1) from a page. The page in the air falls quickly and the next one begins at once; the same page turned the other way goes back from where it is.</summary>
    public static IReadOnlyList<PadLeaf> Turn(IReadOnlyList<PadLeaf> turns, int page, int by, double now)
    {
        ArgumentNullException.ThrowIfNull(turns);
        var (mine, to, air) = (by > 0 ? page : page - 1, by > 0 ? 1 : 0, turns.Where(turn => turn.Goes(now)).ToArray());
        List<PadLeaf> next = [];
        foreach (var turn in air.Where(turn => turn.Page != mine))
        {
            var (over, seconds) = (turn.Over(now), Hurry * Math.Max(.35, Math.Abs(turn.To - turn.Over(now))));
            next.Add(turn.At + turn.Seconds - now <= seconds ? turn : turn with { At = now, Seconds = seconds, From = over, Way = turn.Ahead(now) });
        }
        if (air.Any(turn => turn.Page == mine))
        {
            var old = air.Last(turn => turn.Page == mine);
            next.Add(new(mine, now, Math.Max(Return, Whole * Math.Abs(to - old.Over(now))), old.Over(now), to, old.Ahead(now), by));
        }
        else next.Add(new(mine, now, Whole, 1 - to, to, by, by));
        return next[Math.Max(0, next.Count - Most)..];
    }

    /// <summary>How a page lies: the edges of its strips from the spine outwards. Its outer edge is ahead of the spine, so the paper bends.</summary>
    /// <param name="over">How far it is over, 0 to 1.</param>
    /// <param name="ahead">−1 to 1 (<see cref="PadLeaf.Ahead"/>).</param>
    public static IReadOnlyList<PadBend> Bent(double over, double ahead, double width)
    {
        var count = (int)Math.Ceiling(width / Strip);
        var (edges, spread, x, z) = (new PadBend[count + 1], Bend * Math.Sin(Math.PI * over) * ahead, 0d, 0d);
        for (var i = 0; i < count; i++)
        {
            var slope = Math.PI * Math.Clamp(over + spread * ((i + .5) / count - .5), 0, 1);
            edges[i + 1] = new(x += Math.Cos(slope) * width / count, z += Math.Sin(slope) * width / count, slope);
        }
        return edges;
    }
}

/// <summary>A writing with the page that is open and the pages in the air, as they are at one moment. At rest the moment is 0, so nothing is drawn anew.</summary>
public sealed record PadSheet(PadWriting Writing, int Page, IReadOnlyList<PadLeaf> Turns, FightMarksMotion Motion, double Now)
{
    public static PadSheet At(PadWriting writing, int page, IReadOnlyList<PadLeaf> turns, FightMarksMotion motion, double now)
    {
        ArgumentNullException.ThrowIfNull(writing);
        ArgumentNullException.ThrowIfNull(turns);
        // Words on stone have no page that could be lifted: they fade.
        if (writing.Kind == PadWritingKind.Plaque && motion == FightMarksMotion.Full) motion = FightMarksMotion.Calm;
        PadLeaf[] air = motion switch
        {
            FightMarksMotion.Full => [.. turns.Where(turn => turn.Goes(now)).OrderBy(turn => turn.Page)], FightMarksMotion.Calm when turns.Count > 0 && now < turns[^1].At + PadLeaves.Calm => [turns[^1]], _ => [],
        };
        return new(writing, page, air.Length == 0 ? [] : air, motion, air.Length == 0 ? 0 : now);
    }

    /// <summary>The words and lines of what is open: both pages of a book, or the sheet.</summary>
    public IEnumerable<PadMark> Open => Writing.Kind == PadWritingKind.Book ? Writing.Pages.Skip(2 * Page).Take(2).SelectMany(page => page) : Writing.Pages.ElementAtOrDefault(Page) ?? [];

    public bool Moves => Turns.Count > 0;
    /// <summary>The pages that are lifted now, the first one first.</summary>
    public IReadOnlyList<PadLeaf> Air => Motion == FightMarksMotion.Full ? Turns : [];
    /// <summary>The page that lies open under those in the air at the left, and at the right.</summary>
    public int Under => Air.Count > 0 ? Air[0].Page : Page;
    public int Upper => Air.Count > 0 ? Air[^1].Page + 1 : Page;
    /// <summary>The page that goes while the new one comes softly, and how far that is.</summary>
    public (int Page, double Part) Going => Motion == FightMarksMotion.Calm && Moves ? (Turns[0].To > 0 ? Page - 1 : Page + 1, Math.Clamp((Now - Turns[0].At) / PadLeaves.Calm, 0, 1)) : (Page, 1);
    /// <summary>How much of the book lies at the left, 0 to 1.</summary>
    public double Part => Writing.Count < 2 ? .5 : (Page + Air.Sum(turn => turn.Over(Now) - turn.To)) / (Writing.Count - 1);
}
