using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Magic;

namespace Arcanum.World;

/// <summary>The places the parts of one eye candy hold in its object's three lists: foreground 0..6, background 0..6, underlay 0..3; −1 for a part it has not.</summary>
public readonly record struct EyeCandyPlaces(int Foreground, int Background, int Underlay);

/// <summary>
/// Which place of its object's lists each shown eye candy holds (ledger R6439-1 to R6439-4): every part takes the first free one, a run at its first begin (0x4CD7A0) and a cast eye candy when its goal shows it, and keeps it until the
/// run is gone or its next eye candy begins. The object draw goes through the lists by these numbers (<see cref="AreaPartOrder"/>). They are not saved: after a load the shown ones take places again in the order of the goal table.
/// </summary>
internal sealed class AreaEyeCandyPlaces
{
    private readonly Dictionary<GoalHandle, (string Owner, int Entry, EyeCandyPlaces Places)> _held = [];

    /// <summary>The places the run holds for the entry it shows, or null when it has none yet.</summary>
    public EyeCandyPlaces? Of(GoalHandle run, int entry) => _held.TryGetValue(run, out var held) && held.Entry == entry ? held.Places : null;

    /// <summary>The run takes the first free place of its owner in each list its parts go to; what it held before is free for it. The places of runs <paramref name="holds"/> denies are given back first.</summary>
    public void Take(GoalHandle run, string owner, int entry, EyeCandyParts parts, Func<GoalHandle, int, bool> holds)
    {
        foreach (var gone in _held.Where(h => h.Key == run || !holds(h.Key, h.Value.Entry)).Select(h => h.Key).ToArray()) _held.Remove(gone);
        var others = _held.Values.Where(h => h.Owner == owner).Select(h => h.Places).ToArray();
        int Free(bool part, Func<EyeCandyPlaces, int> of) => part ? Enumerable.Range(0, others.Length + 1).First(place => others.All(o => of(o) != place)) : -1;
        _held[run] = (owner, entry, new(Free(parts.Foreground, p => p.Foreground), Free(parts.Background, p => p.Background), Free(parts.Underlay, p => p.Underlay)));
    }
}
