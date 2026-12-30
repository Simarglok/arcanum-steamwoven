using Arcanum.Input;


namespace Arcanum.Presentation.Pad;

/// <summary>
/// The way of the focus from thing to thing by where they lie (docs/ui/console-interface/prototype.md, the bag). A step goes to the nearest one that lies wholly on the pressed
/// side; what lies aside counts as three times as far. Where that alone would leave one out of reach, the step that costs least more is turned to it. The same step from the same
/// place always leads to the same one. Places of two fields, such as the bag and the body, are crossed by left and right alone, and only where the field ends.
/// </summary>
public sealed class PadWalk
{
    private static readonly PadDirection[] Directions = [PadDirection.Up, PadDirection.Down, PadDirection.Left, PadDirection.Right];

    // More than any way inside a field costs.
    private const double Crossing = 1e6;

    private (string Id, PadBox Box, int Field)[] _places = [];
    private readonly Dictionary<(string, PadDirection), string> _to = [];

    /// <summary>The place a step leads to; null when nothing lies on that side.</summary>
    public string? this[string from, PadDirection direction] => _to.GetValueOrDefault((from, direction));

    /// <summary>The places there are now. The ways are worked out again only when one changed.</summary>
    public void Lay(IReadOnlyList<(string Id, PadBox Box, int Field)> places)
    {
        ArgumentNullException.ThrowIfNull(places);
        if (_places.AsSpan().SequenceEqual([.. places])) return;
        _places = [.. places];
        _to.Clear();
        var (count, go) = (_places.Length, new int[_places.Length, Directions.Length]);
        for (var a = 0; a < count; a++)
            for (var dir = 0; dir < Directions.Length; dir++)
            {
                (go[a, dir], var low) = (-1, double.PositiveInfinity);
                for (var b = 0; b < count; b++) if (Cost(a, b, dir) is var cost && cost < low) (go[a, dir], low) = (b, cost);
            }
        // First what the first one does not reach, then what does not lead back to it.
        foreach (var back in new[] { false, true })
            while (count > 0 && Met(go, back) is var met && met.Contains(false) && Turn(go, met, back)) { }
        for (var a = 0; a < count; a++)
            for (var dir = 0; dir < Directions.Length; dir++)
                if (go[a, dir] >= 0) _to[(_places[a].Id, Directions[dir])] = _places[go[a, dir]].Id;
    }

    private double Cost(int a, int b, int dir)
    {
        var (across, crosses) = (Directions[dir] is PadDirection.Up or PadDirection.Down, _places[a].Field != _places[b].Field);
        if (a == b || across && crosses) return double.PositiveInfinity;
        var (from, to) = (_places[a].Box, _places[b].Box);
        var ahead = Directions[dir] switch { PadDirection.Up => from.Y - to.Bottom, PadDirection.Down => to.Y - from.Bottom, PadDirection.Left => from.X - to.Right, _ => to.X - from.Right };
        if (ahead < 0) return double.PositiveInfinity;
        var (gap, aside) = across
            ? (Math.Max(to.X - from.Right, from.X - to.Right), Math.Abs(to.CentreX - from.CentreX)) : (Math.Max(to.Y - from.Bottom, from.Y - to.Bottom), Math.Abs(to.CentreY - from.CentreY));
        return ahead + Math.Max(0, gap) * 3 + aside * .35 + (crosses ? Crossing : 0);
    }

    // What can be reached from the first place, or (back) from where the first place can be reached.
    private bool[] Met(int[,] go, bool back)
    {
        var (met, open) = (new bool[_places.Length], new Queue<int>([0]));
        met[0] = true;
        while (open.TryDequeue(out var a))
            for (var b = 0; b < met.Length; b++)
                if (!met[b] && (back ? Leads(b, a) : Leads(a, b))) { met[b] = true; open.Enqueue(b); }
        return met;

        bool Leads(int from, int to) { for (var dir = 0; dir < Directions.Length; dir++) if (go[from, dir] == to) return true; return false; }
    }

    // Turns the cheapest step that reaches more and loses nothing; false when there is none.
    private bool Turn(int[,] go, bool[] met, bool back)
    {
        var turns = new List<(double More, int From, int Dir, int To)>();
        for (var a = 0; a < met.Length; a++)
            for (var b = 0; b < met.Length; b++)
                if (met[a] != back && met[b] == back)
                    for (var dir = 0; dir < Directions.Length; dir++)
                        if (Cost(a, b, dir) is var cost && cost < double.PositiveInfinity) turns.Add((cost - Cost(a, go[a, dir], dir), a, dir, b));
        var (reached, other) = (met.Count(one => one), Met(go, !back).Count(one => one));
        foreach (var (_, from, dir, to) in turns.OrderBy(turn => turn.More))
        {
            var was = go[from, dir];
            go[from, dir] = to;
            if (Met(go, back).Count(one => one) > reached && Met(go, !back).Count(one => one) >= other) return true;
            go[from, dir] = was;
        }
        return false;
    }
}
