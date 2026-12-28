using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Magic;

namespace Arcanum.World;

/// <summary>The places the parts of one eye candy hold in its object's three lists: foreground 0..6, background 0..6, underlay 0..3; −1 for a part it has not.</summary>
public readonly record struct EyeCandyPlaces(int Foreground, int Background, int Underlay);

/// <summary>
/// Which place of its object's lists each shown eye candy holds (ledger R6439-1 to R6439-5): every part takes the first free one, a run at its first begin (0x4CD7A0) and a cast eye candy when its goal shows it, and keeps it until the
/// run is gone or its next eye candy begins. An eye candy queued in a run gets at its begin the places that were free when it was queued. The object draw goes through the lists by these numbers (<see cref="AreaPartOrder"/>).
/// They are not saved: after a load the shown ones take places again in the order of the goal table. <paramref name="holds"/> says whether a run still shows the entry, <paramref name="lives"/> whether it is still in the table.
/// </summary>
internal sealed class AreaEyeCandyPlaces(Func<GoalHandle, int, bool> holds, Func<GoalHandle, bool> lives)
{
    private readonly Dictionary<GoalHandle, (string Owner, int Entry, EyeCandyPlaces Places)> _held = [];
    // The runs whose first eye candy took places (the original's run flag 0x2000): only a later one of the run is a queued one.
    private readonly HashSet<GoalHandle> _searched = [];
    private readonly List<(GoalHandle Run, int Entry, EyeCandyPlaces Places)> _queued = [];

    /// <summary>The places the run holds for the entry it shows, or null when it has none yet.</summary>
    public EyeCandyPlaces? Of(GoalHandle run, int entry) => _held.TryGetValue(run, out var held) && held.Entry == entry ? held.Places : null;

    /// <summary>An eye candy is queued in the run (0x4CCF70 with play flag 0x2): it remembers the places that are free now and holds none of them.</summary>
    public void Queue(GoalHandle run, string owner, int entry, EyeCandyParts parts)
    {
        _queued.Add((run, entry, FirstFree(owner, parts)));
    }

    /// <summary>The run's eye candy takes its places: the remembered ones of a queued one, else the first free of its owner in each list its parts go to; what the run held before is free for it.</summary>
    public void Take(GoalHandle run, string owner, int entry, EyeCandyParts parts)
    {
        _queued.RemoveAll(q => !lives(q.Run)); _searched.RemoveWhere(r => !lives(r));
        _held.Remove(run);
        var places = FirstFree(owner, parts);
        if (!_searched.Add(run) && _queued.FindIndex(q => q.Run == run && q.Entry == entry) is >= 0 and var next)
        {
            // The original writes over an effect that took a remembered place meanwhile and loses it (R6439-5, a technical bug); here the queued one goes to the first free place then.
            var kept = _queued[next].Places;
            if (!Others(owner).Any(o => Same(o.Foreground, kept.Foreground) || Same(o.Background, kept.Background) || Same(o.Underlay, kept.Underlay))) places = kept;
            _queued.RemoveAt(next);
        }
        _held[run] = (owner, entry, places);

        static bool Same(int a, int b) => a >= 0 && a == b;
    }

    // The places of runs that do not show their entry any more are given back here.
    private EyeCandyPlaces[] Others(string owner)
    {
        foreach (var gone in _held.Where(h => !holds(h.Key, h.Value.Entry)).Select(h => h.Key).ToArray()) _held.Remove(gone);
        return [.. _held.Values.Where(h => h.Owner == owner).Select(h => h.Places)];
    }

    private EyeCandyPlaces FirstFree(string owner, EyeCandyParts parts)
    {
        var others = Others(owner);
        int Free(bool part, Func<EyeCandyPlaces, int> of) => part ? Enumerable.Range(0, others.Length + 1).First(place => others.All(o => of(o) != place)) : -1;
        return new(Free(parts.Foreground, p => p.Foreground), Free(parts.Background, p => p.Background), Free(parts.Underlay, p => p.Underlay));
    }
}
