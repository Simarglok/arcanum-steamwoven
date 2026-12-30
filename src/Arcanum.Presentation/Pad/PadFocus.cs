using Arcanum.Input;

namespace Arcanum.Presentation.Pad;

/// <summary>
/// The one focus of a layer. It is never lost while an element can take it: when its element goes, the next one of the same list takes it, else the one
/// before it, else the first focus of the layer.
/// </summary>
public sealed class PadFocus(string? first)
{
    // A place counts as ahead when its middle lies further by this much, and may overlap the element in hand by this much.
    private const double Ahead = 4, Overlap = 8;

    private IReadOnlyList<PadElement> _elements = [];
    private string? _asked;

    /// <summary>The element that has the focus; null only while the layer has none that takes it.</summary>
    public string? Current { get; private set; }

    /// <summary>What the layer shows now.</summary>
    public void Show(IReadOnlyList<PadElement> elements)
    {
        ArgumentNullException.ThrowIfNull(elements);
        var before = _elements;
        _elements = elements.Where(element => element.TakesFocus).ToArray();
        // A page that shows nothing is closing: the focus stays where it was for the next time.
        if (elements.Count == 0) { (_asked, Current) = (_asked ?? Current, null); return; }
        if (_asked is { } asked && Find(asked) is not null) Current = asked;
        _asked = null;
        if (Current is not null && Find(Current) is not null) return;
        Current = Heir(before) ?? (first is not null && Find(first) is not null ? first : _elements.Count > 0 ? _elements[0].Id : null);
    }

    /// <summary>Puts the focus on an element when the layer is shown next; an element that is not there then changes nothing.</summary>
    public void Set(string id) => _asked = id;

    /// <summary>One step. A list in one line goes round at its end, a grid does not, and neither does a direction that is held.</summary>
    public bool Move(PadDirection direction, bool again = false)
    {
        if (direction == PadDirection.None || Current is null || Find(Current) is not { } from) return false;
        var to = from.Neighbour(direction) is { } named && Find(named) is { } neighbour ? neighbour : Nearest(from, direction) ?? (again ? null : Round(from, direction));
        if (to is null || to.Id == Current) return false;
        Current = to.Id;
        return true;
    }

    private PadElement? Find(string id) => _elements.FirstOrDefault(element => element.Id == id);

    private string? Heir(IReadOnlyList<PadElement> before)
    {
        if (Current is null) return null;
        var at = before.TakeWhile(element => element.Id != Current).Count();
        if (at == before.Count || before[at].List is not { } list) return null;
        return before.Skip(at + 1).Concat(before.Take(at).Reverse()).FirstOrDefault(element => element.List == list && Find(element.Id) is not null)?.Id
            ?? _elements.FirstOrDefault(element => element.List == list)?.Id;
    }

    private PadElement? Nearest(PadElement from, PadDirection direction)
    {
        var (a, best, low) = (Along(from.Box, direction), (PadElement?)null, double.PositiveInfinity);
        foreach (var element in _elements)
        {
            if (ReferenceEquals(element, from)) continue;
            var b = Along(element.Box, direction);
            if (b.Near + b.Far - a.Near - a.Far <= 2 * Ahead) continue;
            var ahead = b.Near - a.Far;
            if (ahead < -Overlap) continue;
            var gap = Math.Max(0, Math.Max(b.Low - a.High, a.Low - b.High));
            var aside = Math.Abs(b.Low + b.High - a.Low - a.High) / 2;
            var score = Math.Max(0, ahead) + gap * 3 + aside * .35;
            if (score < low) (best, low) = (element, score);
        }
        return best;
    }

    // The other end of a list whose elements stand in one line along the direction.
    private PadElement? Round(PadElement from, PadDirection direction)
    {
        if (from.List is null) return null;
        var line = _elements.Where(element => element.List == from.List).Select(element => (Element: element, At: Along(element.Box, direction))).OrderBy(entry => entry.At.Near).ToArray();
        for (var i = 1; i < line.Length; i++) if (line[i].At.Near < line[i - 1].At.Far - Overlap) return null;
        return line[0].Element;
    }

    // The box seen along the direction: from its near to its far edge, and its two edges across.
    private static (double Near, double Far, double Low, double High) Along(PadBox box, PadDirection direction) => direction switch
    {
        PadDirection.Up => (-box.Bottom, -box.Y, box.X, box.Right),
        PadDirection.Down => (box.Y, box.Bottom, box.X, box.Right),
        PadDirection.Left => (-box.Right, -box.X, box.Y, box.Bottom),
        _ => (box.X, box.Right, box.Y, box.Bottom)
    };
}
