using Arcanum.Data.Area;

namespace Arcanum.World;

/// <summary>What somebody or something is to the hero, as far as the order of a choice needs it.</summary>
public enum PadChoiceSide { Other, Foe, Friend, Myself }

/// <summary>One entry of a choice of a target. Without a <paramref name="Key"/> it is the hero himself.</summary>
public readonly record struct PadChoiceThing(AreaObjectKey? Key, string Name, (long X, long Y) Cell, int Steps, PadChoiceSide Side, bool Dead = false);

/// <summary>What the player means now: one of the things, or a cell of the ground.</summary>
public readonly record struct PadChoiceAim(PadChoiceThing? Thing, (long X, long Y)? Mark)
{
    public bool None => Thing is null && Mark is null;
    public (long X, long Y)? Cell => Thing?.Cell ?? Mark;
}

/// <summary>
/// The choice of a target with the pad, for spells, items, skills, throws and orders alike: one of the things the game's own test passes, the hero himself among them, or a mark that goes over the ground cell by cell. It has
/// no rule about what may be chosen: the list it gets is asked of the game. The nearest of the wanted side comes first, then the others, the hero himself last but for what helps.
/// </summary>
public sealed class PadChoice
{
    // More cells than a pan of one frame moves the view by.
    private const int FarthestMark = 400;
    // The straight ones first: of two that come equally near the mark takes the one that leaves it more where it was.
    private static readonly (int X, int Y)[] Steps = [(1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1)];
    private readonly List<PadChoiceThing> _things = [];
    private PadChoiceSide _wanted;
    private bool _onGround;
    private (long X, long Y) _mark;
    private AreaObjectKey? _key;
    private bool _chosen, _chosenDead;

    /// <summary>The things in the order the player goes through them.</summary>
    public IReadOnlyList<PadChoiceThing> Things => _things;

    public PadChoiceAim Aim => _onGround ? new(null, _mark) : new(Chosen, null);

    private PadChoiceThing? Chosen => _chosen && At() is var at and >= 0 ? _things[at] : null;

    /// <summary>The choice opens.</summary>
    /// <param name="wanted">The side whose nearest is meant first: <see cref="PadChoiceSide.Foe"/> for what harms, <see cref="PadChoiceSide.Friend"/> for what helps, else none.</param>
    /// <param name="faced">What the player had as his target in the world. He keeps it when it fits and is of the wanted side.</param>
    /// <param name="ground">Where the mark starts when nothing but the ground can be chosen; null: the ground cannot be.</param>
    public void Open(IEnumerable<PadChoiceThing> things, PadChoiceSide wanted, AreaObjectKey? faced, (long X, long Y)? ground)
    {
        (_wanted, _onGround, _chosen, _key) = (wanted, false, false, null);
        Put(things);
        if (_things.Count > 0) Take(faced is { } key && _things.FindIndex(thing => thing.Key == key) is var at and >= 0 && (wanted == PadChoiceSide.Other || _things[at].Side == wanted) ? at : 0);
        else if (ground is { } cell) (_onGround, _mark) = (true, cell);
    }

    /// <summary>
    /// The things as they are now. When the chosen one is gone (it died since it was chosen, went out of sight, or is spared now), the next of the wanted side takes its place. Nobody else does: the next press would strike
    /// somebody the player never meant. A dead one stays when it was dead as it was chosen.
    /// </summary>
    public void Update(IEnumerable<PadChoiceThing> things)
    {
        Put(things);
        if (!_chosen || At() is var at and >= 0 && _things[at].Dead == _chosenDead) return;
        _chosen = false;
        if (_wanted != PadChoiceSide.Other && _things.Count > 0 && _things[0].Side == _wanted) Take(0);
    }

    /// <summary>Goes on by <paramref name="by"/> places, round the ends; from the ground, or with nothing chosen, +1 is the first and -1 the last. False when there is nothing.</summary>
    public bool Step(int by)
    {
        if (_things.Count == 0) return false;
        var at = _onGround || !_chosen ? -1 : At();
        if (at < 0 && by < 0) at = 0;
        Take((int)((((long)at + by) % _things.Count + _things.Count) % _things.Count));
        return true;
    }

    /// <summary>Means one of the things, the hero himself without a key; false when it is none of them.</summary>
    public bool Choose(AreaObjectKey? key)
    {
        if (_things.FindIndex(thing => thing.Key == key) is not (>= 0 and var at)) return false;
        Take(at);
        return true;
    }

    /// <summary>Means the first of the things that lies on the cell; false when none does.</summary>
    public bool ChooseOn((long X, long Y) cell)
    {
        if (_things.FindIndex(thing => thing.Key is not null && thing.Cell == cell) is not (>= 0 and var at)) return false;
        Take(at);
        return true;
    }

    /// <summary>Puts the mark on a cell.</summary>
    public void PutMark((long X, long Y) cell) => (_onGround, _mark, _chosen, _key) = (true, cell, false, null);

    /// <summary>Moves the mark one cell. From a thing the mark begins at its cell.</summary>
    /// <param name="hero">Where the mark begins with nothing chosen.</param>
    /// <param name="allowed">Whether the mark may stand on a cell: it stays in the view.</param>
    public bool MoveMark((int X, int Y) by, (long X, long Y) hero, Func<(long X, long Y), bool> allowed)
    {
        ArgumentNullException.ThrowIfNull(allowed);
        var from = Aim.Cell ?? hero;
        var to = (from.X + by.X, from.Y + by.Y);
        if (!allowed(to)) return false;
        PutMark(to);
        return true;
    }

    /// <summary>Keeps the mark where the player sees it: from outside it goes to the edge of the view, cell by cell.</summary>
    /// <param name="away">How far a cell is from the view; 0 inside it.</param>
    public void KeepMark(Func<(long X, long Y), double> away)
    {
        ArgumentNullException.ThrowIfNull(away);
        if (!_onGround) return;
        for (var (at, steps) = (away(_mark), 0); at > 0 && steps < FarthestMark; steps++)
        {
            var (best, near) = (_mark, at);
            foreach (var (x, y) in Steps)
                if ((_mark.X + x, _mark.Y + y) is var cell && away(cell) is var there && there < near) (best, near) = (cell, there);
            if (near >= at) return;
            (_mark, at) = (best, near);
        }
    }

    public void Clear()
    {
        _things.Clear();
        (_onGround, _chosen, _key, _mark) = (false, false, null, default);
    }

    /// <summary>The first cell the test passes, going out from the start in rings, each from the side of the hero; the start itself when none does.</summary>
    public static (long X, long Y) StartOfMark((long X, long Y) start, (long X, long Y) hero, Func<(long X, long Y), bool> fits, int rings = 2)
    {
        ArgumentNullException.ThrowIfNull(fits);
        for (var ring = 0; ring <= rings; ring++)
        {
            (long X, long Y)? best = null;
            for (var y = -ring; y <= ring; y++)
                for (var x = -ring; x <= ring; x++)
                    if (Math.Max(Math.Abs(x), Math.Abs(y)) == ring && (start.X + x, start.Y + y) is var cell && (best is not { } nearest || PadNear.Square(cell, hero) < PadNear.Square(nearest, hero)) && fits(cell)) best = cell;
            if (best is { } found) return found;
        }
        return start;
    }

    private void Put(IEnumerable<PadChoiceThing> things)
    {
        ArgumentNullException.ThrowIfNull(things);
        // The list comes nearest first, and equal ones keep that order.
        var ordered = things.OrderBy(Order).ToArray();
        _things.Clear();
        _things.AddRange(ordered);
    }

    // Of what helps a friend the hero comes before the strangers. What neither harms nor helps goes to the nearest who is not of the party: a friend is entangled only by choice.
    private int Order(PadChoiceThing thing) => thing.Side == _wanted || _wanted == PadChoiceSide.Other && thing.Side == PadChoiceSide.Foe ? 0 : thing.Side != PadChoiceSide.Myself ? 2 : _wanted == PadChoiceSide.Friend ? 1 : 3;

    private void Take(int at) => (_onGround, _chosen, _key, _chosenDead) = (false, true, _things[at].Key, _things[at].Dead);

    private int At() => _things.FindIndex(thing => thing.Key == _key);
}
