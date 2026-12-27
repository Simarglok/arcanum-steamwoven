using GamepadLab.Core;

namespace Arcanum.Input;

/// <summary>A rectangle in a window's own frame.</summary>
public readonly record struct FocusRect(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;
    public double Bottom => Y + Height;
    public Vec2 Centre => new(X + Width / 2, Y + Height / 2);
}

public enum FocusDirection { Up, Down, Left, Right }

/// <summary>
/// One place of a window the pad can stand on. <paramref name="Id"/> names it as long as it means the same thing, <paramref name="Section"/> is the part of the window LB and RB go through,
/// <paramref name="Rect"/> is its hit region and <paramref name="Point"/> the point of it a press is made at.
/// </summary>
public sealed record FocusTarget(string Id, string Section, FocusRect Rect, Vec2 Point)
{
    public FocusTarget(string id, string section, FocusRect rect) : this(id, section, rect, rect.Centre) { }
}

/// <summary>
/// The places of one window as it is now. The neighbours follow from the places themselves: a window declares its hit regions once and no table of links beside them. A step goes to the nearest
/// target that lies in line with the one it leaves, else to the nearest one beside the line; a target of the same section always comes before one of another.
/// </summary>
public sealed class FocusMap
{
    private static readonly FocusDirection[] Directions = Enum.GetValues<FocusDirection>();
    public static FocusMap Empty { get; } = new([]);
    private readonly Dictionary<string, FocusTarget> _byId = new(StringComparer.Ordinal);
    private Dictionary<(string, FocusDirection), FocusTarget>? _steps;

    public FocusMap(IReadOnlyList<FocusTarget> targets)
    {
        Targets = [.. targets ?? throw new ArgumentNullException(nameof(targets))];
        foreach (var target in Targets)
        {
            if (!(target.Rect.Width > 0) || !(target.Rect.Height > 0)) throw new ArgumentException($"focus target {target.Id} has no area", nameof(targets));
            if (!_byId.TryAdd(target.Id, target)) throw new ArgumentException($"focus target {target.Id} is declared twice", nameof(targets));
        }
        Sections = [.. Targets.Select(target => target.Section).Distinct(StringComparer.Ordinal)];
    }

    public IReadOnlyList<FocusTarget> Targets { get; }

    /// <summary>The sections in the order the window declares them.</summary>
    public IReadOnlyList<string> Sections { get; }

    public FocusTarget? Find(string? id) => id is not null && _byId.TryGetValue(id, out var target) ? target : null;

    /// <summary>The target one step from <paramref name="from"/>, or null at the edge.</summary>
    public FocusTarget? Neighbour(FocusTarget from, FocusDirection direction)
    {
        ArgumentNullException.ThrowIfNull(from);
        return (_steps ??= Steps()).GetValueOrDefault((from.Id, direction));
    }

    // Places of many sizes can leave one that is the nearest of none, about one pack in four hundred. It then takes the step back from a place it itself steps to, if no other place is lost by that.
    private Dictionary<(string, FocusDirection), FocusTarget> Steps()
    {
        var steps = new Dictionary<(string, FocusDirection), FocusTarget>();
        foreach (var from in Targets)
            foreach (var direction in Directions)
                if (NearestBeyond(from, direction) is { } to) steps[(from.Id, direction)] = to;
        var reached = Reached(steps);
        foreach (var lost in Targets)
            foreach (var direction in Directions)
            {
                if (reached.Contains(lost.Id)) break;
                if (!steps.TryGetValue((lost.Id, direction), out var other) || !reached.Contains(other.Id)) continue;
                var back = (other.Id, Opposite(direction));
                var kept = steps.GetValueOrDefault(back);
                steps[back] = lost;
                var now = Reached(steps);
                if (now.IsSupersetOf(reached)) reached = now;
                else if (kept is null) steps.Remove(back);
                else steps[back] = kept;
            }
        return steps;
    }

    // What steps reach from the first place of each section, where LB and RB lead.
    private HashSet<string> Reached(Dictionary<(string, FocusDirection), FocusTarget> steps)
    {
        var reached = new HashSet<string>(Sections.Select(section => Targets.First(target => target.Section == section).Id), StringComparer.Ordinal);
        var open = new Queue<string>(reached);
        while (open.TryDequeue(out var id))
            foreach (var direction in Directions)
                if (steps.TryGetValue((id, direction), out var next) && reached.Add(next.Id)) open.Enqueue(next.Id);
        return reached;
    }

    private FocusTarget? NearestBeyond(FocusTarget from, FocusDirection direction)
    {
        FocusTarget? best = null;
        var least = (true, true, double.MaxValue, double.MaxValue);
        foreach (var target in Targets)
        {
            if (!Beyond(from.Rect, target.Rect, direction)) continue;
            var aside = Aside(from.Rect, target.Rect, direction);
            var rank = (target.Section != from.Section, aside > 0, Gap(from.Rect, target.Rect, direction) + 2 * aside, Vec2.Distance(target.Point, from.Point));
            if (best is null || rank.CompareTo(least) < 0) (best, least) = (target, rank);
        }
        return best;
    }

    private static FocusDirection Opposite(FocusDirection direction) => direction switch
    {
        FocusDirection.Up => FocusDirection.Down,
        FocusDirection.Down => FocusDirection.Up,
        FocusDirection.Left => FocusDirection.Right,
        _ => FocusDirection.Left,
    };

    /// <summary>The target nearest to a place that is gone, one of its section first.</summary>
    public FocusTarget? Nearest(FocusTarget gone)
    {
        ArgumentNullException.ThrowIfNull(gone);
        return Targets.OrderBy(target => target.Section != gone.Section).ThenBy(target => Vec2.Distance(target.Point, gone.Point)).FirstOrDefault();
    }

    private static bool Vertical(FocusDirection direction) => direction is FocusDirection.Up or FocusDirection.Down;

    // Along the step, forward is growing: an upward or leftward step reads the axis backwards.
    private static (double Near, double Far) Along(FocusRect rect, FocusDirection direction) => direction switch
    {
        FocusDirection.Up => (-rect.Bottom, -rect.Y),
        FocusDirection.Down => (rect.Y, rect.Bottom),
        FocusDirection.Left => (-rect.Right, -rect.X),
        _ => (rect.X, rect.Right),
    };

    private static (double Low, double High) Across(FocusRect rect, FocusDirection direction) => Vertical(direction) ? (rect.X, rect.Right) : (rect.Y, rect.Bottom);

    private static bool Beyond(FocusRect from, FocusRect to, FocusDirection direction)
    {
        var (a, b) = (Along(from, direction), Along(to, direction));
        return b.Near > a.Near && b.Near + b.Far > a.Near + a.Far;
    }

    private static double Gap(FocusRect from, FocusRect to, FocusDirection direction) => Math.Max(0, Along(to, direction).Near - Along(from, direction).Far);

    // How far the target lies beside the line of the step; 0 while the two overlap across it. Regions that only touch do not overlap.
    private static double Aside(FocusRect from, FocusRect to, FocusDirection direction)
    {
        var (a, b) = (Across(from, direction), Across(to, direction));
        var apart = Math.Max(b.Low - a.High, a.Low - b.High);
        return apart < 0 ? 0 : apart + 1;
    }
}
