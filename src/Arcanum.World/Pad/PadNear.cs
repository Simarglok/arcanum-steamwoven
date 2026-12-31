using Arcanum.Data.Area;
using Arcanum.Data.Terrain;

namespace Arcanum.World;

/// <summary>What a near thing is, for the filters of the pad's list.</summary>
public enum PadNearKind { Person, Thing, DoorOrChest, Other }

/// <summary>
/// One thing near the hero that he may name now (<see cref="PadNear"/>). <paramref name="Cell"/> is the cell it stands on now and <paramref name="Steps"/> its distance from the hero in steps of eight directions.
/// <paramref name="Follower"/>: it follows the hero, directly or through another. <paramref name="After"/>: in combat mode it comes after the living (a dead creature, a follower).
/// </summary>
public readonly record struct PadNearThing(AreaObjectKey Key, string Name, PadNearKind Kind, (long X, long Y) Cell, int Steps, bool Dead, bool Follower, bool After);

/// <summary>Whole screen pixels, right and bottom excluded.</summary>
public readonly record struct PadScreenBox(int Left, int Top, int Right, int Bottom)
{
    public bool IsEmpty => Right <= Left || Bottom <= Top;
}

/// <summary>What the shown world answers for <see cref="PadNear"/>. The points are screen pixels, the same the pointer's pick asks about.</summary>
public interface IPadNearLive
{
    /// <summary>The bodies and names of the hover of the shown map.</summary>
    AreaHoverIndex Index { get; }

    /// <summary>The bodies drawn away from their place in the plan, as the pointer's pick takes them.</summary>
    IReadOnlyList<AreaDrawCommand>? Moving { get; }

    /// <summary>What the pointer's pick asks of the running game.</summary>
    IAreaPickLive Pick { get; }

    /// <summary>Whether the pointer's target test passes the creature the pick found: <see cref="AreaPointerPick.Settle"/> without a tile gives it back. A hidden one is refused unless it sleeps.</summary>
    /// <param name="mask">What the pointer asks of an object, <see cref="AreaPointerPick.HoverMask"/> or <see cref="AreaPointerPick.PressMask"/>.</param>
    bool Accepts(AreaObjectKey creature, ulong mask);

    /// <summary>Whether the hero sees the creature by the game's own sight; null for one that prowls or that nothing is known of, whom nothing may give away. Asked only of a living one that other bodies cover.</summary>
    bool? HeroSees(AreaObjectKey creature);

    /// <summary>The hero's cell of the map.</summary>
    (long X, long Y) HeroCell { get; }

    /// <summary>
    /// Whether the pointer's pick takes the body at all, by which it also covers what lies behind it: false for what is taken, away or switched off, for a trap nobody has spotted and for a wall drawn
    /// faded. A creature with the don't-draw flag answers true, since the pick finds it and only then refuses it (<see cref="AreaPointerPick"/>), unless it sleeps.
    /// </summary>
    bool InPick(AreaDrawCommand body);

    /// <summary>
    /// Whether the player sees the body, asked besides the pick: false under a closed roof and for a creature made invisible, which the pick would still name. A creature with the don't-draw flag
    /// answers true here too: the pick decides about it.
    /// </summary>
    bool Shown(AreaDrawCommand body);

    /// <summary>The part of the body's picture inside the view, at the size and place it is drawn; empty when none is.</summary>
    PadScreenBox OnScreen(AreaDrawCommand body);

    /// <summary>Whether the body's picture, at the size and place it is drawn, covers the pixel.</summary>
    bool Opaque(AreaDrawCommand body, int x, int y);

    /// <summary>Whether a drawn roof covers the pixel, so that nothing is picked there.</summary>
    bool RoofAt(int x, int y);
}

/// <summary>What is asked of the list besides what may be named: how far it reaches, what the pick sees through, and which of the things are wanted.</summary>
/// <param name="Spared">What the pick of the open choice sees through; null: nothing.</param>
/// <param name="Fits">The test of the open choice, asked before the pixels.</param>
public sealed record PadNearAsk(int Reach, Func<AreaObjectKey, bool>? Spared, Func<AreaObjectKey, bool> Fits)
{
    /// <summary>Farther than any view shows a cell from the hero, so the view alone is the limit.</summary>
    public const int WholeView = 40;
}

/// <summary>
/// The things around the hero that he may name now, nearest first. It has no rule of its own about that: a thing is in the list when the pointer's pick would find it on
/// at least one of the pixels tried (<see cref="AreaHoverIndex"/>, <see cref="AreaPickSparing"/>, <see cref="AreaPointerPick"/>). A pad has no pointer to go round a body with, so a living creature
/// whose picture only other bodies cover is in it too when the hero sees it by the game's sight, or when a press of the mouse in combat mode would go through those bodies. So what nobody can see never gets a name here.
/// </summary>
/// <remarks>One thread. It keeps its buffers and the places of one map's bodies, so asking again allocates little.</remarks>
public sealed class PadNear
{
    /// <summary>How far the list reaches, in steps.</summary>
    public const int Reach = 5;

    // A walking body is drawn up to one cell from the cell it counts as standing on.
    private const int DrawnAway = 2;
    // The side of a square of the map's picture by which bodies in front are found, as a power of two.
    private const int BlockBits = 8;
    // Points tried along each side of a body: a few first, which finds nearly all, then a close net for a thin or half hidden one.
    private const int CoarseNet = 4, CloseNet = 12;

    private readonly List<PadNearThing> _things = [], _covered = [];
    private readonly List<(PadNearThing Thing, AreaDrawCommand Body, int Order)> _candidates = [];
    private readonly HashSet<AreaObjectKey> _moved = [], _listed = [];
    private readonly List<AreaDrawCommand> _front = [], _movingNear = [];
    private readonly HashSet<int> _frontSeen = [];
    private AreaHoverIndex? _index;
    private (long X, long Y) _hero;
    private Dictionary<(int X, int Y), List<int>> _byCell = [], _byBlock = [];

    /// <summary>What <see cref="Read"/> left out only because other bodies stand before it: a pointer could name it but for them, and the hero does not see it either.</summary>
    public IReadOnlyList<PadNearThing> Covered => _covered;

    /// <summary>The list of the last <see cref="Read"/>, and in its own place this thing also while only other bodies cover it.</summary>
    public IReadOnlyList<PadNearThing> With(AreaObjectKey? key)
    {
        if (_covered.FindIndex(thing => thing.Key == key) is not (>= 0 and var covered)) return _things;
        var things = new List<PadNearThing>(_things.Count + 1);
        things.AddRange(_things);
        var at = things.FindIndex(thing => Compare(thing, _covered[covered], _hero) > 0);
        things.Insert(at < 0 ? things.Count : at, _covered[covered]);
        return things;
    }

    /// <summary>The body by which a listed or covered thing was found; null for any other.</summary>
    public AreaDrawCommand? Body(AreaObjectKey key)
    {
        foreach (var (thing, body, _) in _candidates) if (thing.Key == key) return body;
        return null;
    }

    /// <summary>Other bodies hide the whole picture of a thing of the last <see cref="Read"/>, also when the hero sees it or the press goes through them.</summary>
    public bool Hides(IPadNearLive live, AreaObjectKey key)
    {
        ArgumentNullException.ThrowIfNull(live);
        foreach (var (thing, body, order) in _candidates) if (thing.Key == key) return !Reached(live, body, order, null, out var behind) && behind;
        return false;
    }

    /// <summary>The list as it is now. The returned list is used again by the next call.</summary>
    /// <param name="ask">What an open choice of a target asks; null: what is near.</param>
    public IReadOnlyList<PadNearThing> Read(IPadNearLive live, PadNearAsk? ask = null)
    {
        ArgumentNullException.ThrowIfNull(live);
        Bind(live.Index);
        _things.Clear(); _covered.Clear(); _candidates.Clear(); _moved.Clear(); _listed.Clear();
        var pick = live.Pick;
        var moving = live.Moving ?? [];
        // The list is asked as with Alt held, so the dead and the followers stay in it in combat mode.
        var spared = ask is null ? AreaPickSparing.Spared(pick, altHeld: true) : ask.Spared;
        var reach = ask?.Reach ?? Reach;
        var hero = _hero = live.HeroCell;
        foreach (var body in moving) if (body.Identity is { } moved) _moved.Add(moved);

        var followers = pick.FollowerTree();
        var combat = pick.AttackMapActive && pick.HeroInCombatMode;
        foreach (var body in moving) if (Steps((body.MapX, body.MapY), hero) <= reach + DrawnAway && Pickable(live, body)) Consider(body, -1);
        for (var y = hero.Y - reach - DrawnAway; y <= hero.Y + reach + DrawnAway; y++)
            for (var x = hero.X - reach - DrawnAway; x <= hero.X + reach + DrawnAway; x++)
                if (_byCell.TryGetValue(((int)x, (int)y), out var bodies))
                    foreach (var order in bodies)
                        if (!_moved.Contains(live.Index.Bodies[order].Identity!.Value)) Consider(live.Index.Bodies[order], order);

        GatherMoving(live, moving);
        Func<AreaObjectKey, bool>? pressed = null;
        var mask = pick.HeroInCombatMode ? AreaPointerPick.PressMask : AreaPointerPick.HoverMask;
        foreach (var (thing, body, order) in _candidates)
        {
            if (_listed.Contains(thing.Key) || !Accepted(live, thing, mask)) continue;
            if (Reached(live, body, order, spared, out var behind)) { _listed.Add(thing.Key); _things.Add(thing); }
            else if (behind && thing is { Kind: PadNearKind.Person, Dead: false } && live.HeroSees(thing.Key) is { } sees && (sees || Pressed(body, order))) { _listed.Add(thing.Key); _things.Add(thing); }
            else if (behind) _covered.Add(thing);
        }
        _things.Sort((a, b) => Compare(a, b, hero));
        return _things;

        // The press of the mouse in combat mode goes through what covers him. Also for an open choice: whoever is a target in the fight stays one when a spell is chosen for him.
        // Asked right after Reached, whose bodies in front tell whether the press sees through any of them.
        bool Pressed(AreaDrawCommand body, int order)
        {
            if (!combat) return false;
            pressed ??= AreaPickSparing.InCombat(pick)!;
            return _front.Exists(other => pressed(other.Identity!.Value)) && Reached(live, body, order, pressed, out _);
        }

        void Consider(AreaDrawCommand body, int order)
        {
            var key = body.Identity!.Value;
            var row = live.Index.Row(key);
            var person = row.Type == AreaHoverIndex.NpcType;
            // A creature counts where it stands, not where its step is drawn; anything else lies where it is drawn, as its row may still name the place it had.
            var cell = person ? pick.LiveCell(row) : (body.MapX, body.MapY);
            var steps = Steps(cell, hero);
            if (steps > reach || !live.InPick(body) || !live.Shown(body) || live.Index.Name(key) is not { } name || string.IsNullOrWhiteSpace(name) || ask?.Fits(key) == false) return;
            var target = person ? pick.Target(key) : null;
            var dead = target?.Dead == true;
            var follower = pick.IsCompanion(key) || target is { } known && followers.Contains(known.Entity);
            _candidates.Add((new(key, name, KindOf(row.Type), cell, (int)steps, dead, follower, combat && (dead || follower)), body, order));
        }
    }

    /// <summary>The map is left: nothing of it is held.</summary>
    public void Clear()
    {
        _index = null; _byCell = []; _byBlock = [];
        _things.Clear(); _covered.Clear(); _candidates.Clear(); _moved.Clear(); _listed.Clear(); _front.Clear(); _movingNear.Clear(); _frontSeen.Clear();
    }

    /// <summary>The kind of an object type.</summary>
    public static PadNearKind KindOf(int type) => type switch
    {
        1 or 2 => PadNearKind.DoorOrChest,
        >= 5 and <= 14 => PadNearKind.Thing,
        15 or AreaHoverIndex.NpcType => PadNearKind.Person,
        _ => PadNearKind.Other,
    };

    /// <summary>The square of the straight distance between two cells.</summary>
    internal static long Square((long X, long Y) a, (long X, long Y) b) => (a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y);

    private static long Steps((long X, long Y) a, (long X, long Y) b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    // The last parts only keep the order of equally near things the same from frame to frame.
    private static int Compare(PadNearThing a, PadNearThing b, (long X, long Y) hero)
    {
        var c = a.After.CompareTo(b.After); if (c != 0) return c;
        c = a.Steps.CompareTo(b.Steps); if (c != 0) return c;
        c = Square(a.Cell, hero).CompareTo(Square(b.Cell, hero)); if (c != 0) return c;
        c = a.Key.Kind.CompareTo(b.Key.Kind); if (c != 0) return c;
        c = a.Key.SourceIndex.CompareTo(b.Key.SourceIndex); if (c != 0) return c;
        return a.Key.Offset.CompareTo(b.Key.Offset);
    }

    // Only a creature is hidden at run time, as in the pointer's own pick.
    private static bool Accepted(IPadNearLive live, PadNearThing thing, ulong mask) =>
        thing.Kind != PadNearKind.Person || live.Accepts(thing.Key, mask);

    // Whether the pointer's pick finds the body on one of the tried pixels: it covers the pixel, no roof does and no body drawn after it does.
    // Behind: only other bodies keep it from that.
    private bool Reached(IPadNearLive live, AreaDrawCommand body, int order, Func<AreaObjectKey, bool>? spared, out bool behind)
    {
        behind = false;
        if (spared?.Invoke(body.Identity!.Value) == true) return false;
        var box = live.OnScreen(body);
        if (box.IsEmpty) return false;
        InFront(live, body, order, spared);
        var covered = false;
        var reached = Tried(CoarseNet) || Tried(CloseNet);
        behind = !reached && covered;
        return reached;

        bool Tried(int net)
        {
            int width = box.Right - box.Left, height = box.Bottom - box.Top, columns = Math.Min(net, width), rows = Math.Min(net, height);
            for (var row = 0; row < rows; row++)
                for (var column = 0; column < columns; column++)
                {
                    // The middle of each part, so that no point lies on the empty edge of a picture.
                    var x = box.Left + (2 * column + 1) * width / (2 * columns);
                    var y = box.Top + (2 * row + 1) * height / (2 * rows);
                    if (!live.Opaque(body, x, y)) continue;
                    if (CoveredAt(live, x, y)) covered = covered || !live.RoofAt(x, y);
                    else if (!live.RoofAt(x, y)) return true;
                }
            return false;
        }
    }

    private bool CoveredAt(IPadNearLive live, int x, int y)
    {
        for (var i = 0; i < _front.Count; i++)
        {
            if (!live.Opaque(_front[i], x, y)) continue;
            // What covers one point mostly covers the next: it is asked first there.
            (_front[0], _front[i]) = (_front[i], _front[0]);
            return true;
        }
        return false;
    }

    // The bodies the pick would find before this one where their pictures meet.
    private void InFront(IPadNearLive live, AreaDrawCommand body, int order, Func<AreaObjectKey, bool>? spared)
    {
        _front.Clear(); _frontSeen.Clear();
        var at = Around(body.Destination);
        var seen = false;
        foreach (var other in _movingNear)
        {
            if (ReferenceEquals(other, body)) { seen = true; continue; }
            if (!Meet(other.Destination, at) || other.Identity == body.Identity) continue;
            // Two moving bodies of one place: the later in the list is in front.
            if (AreaHoverIndex.DrawnBefore(body, other) && (order >= 0 || seen || !AreaHoverIndex.DrawnBefore(other, body))) Add(other);
        }
        for (var y = at.Y >> BlockBits; y <= at.Y + at.Height >> BlockBits; y++)
            for (var x = at.X >> BlockBits; x <= at.X + at.Width >> BlockBits; x++)
                if (_byBlock.TryGetValue((x, y), out var bodies))
                    foreach (var number in bodies)
                    {
                        if (order >= 0 && number <= order) continue;
                        var other = live.Index.Bodies[number];
                        if (!Meet(other.Destination, at) || other.Identity == body.Identity || order < 0 && AreaHoverIndex.DrawnBefore(other, body) || _moved.Contains(other.Identity!.Value) || !_frontSeen.Add(number)) continue;
                        Add(other);
                    }

        void Add(AreaDrawCommand other)
        {
            if (live.InPick(other) && spared?.Invoke(other.Identity!.Value) != true) _front.Add(other);
        }
    }

    // The moving bodies whose pictures meet those of the candidates, so that each candidate does not ask all of the map's.
    private void GatherMoving(IPadNearLive live, IReadOnlyList<AreaDrawCommand> moving)
    {
        _movingNear.Clear();
        if (_candidates.Count == 0 || moving.Count == 0) return;
        int left = int.MaxValue, top = int.MaxValue, right = int.MinValue, bottom = int.MinValue;
        foreach (var (_, body, _) in _candidates)
        {
            var at = body.Destination;
            left = Math.Min(left, at.X); top = Math.Min(top, at.Y); right = Math.Max(right, at.X + at.Width); bottom = Math.Max(bottom, at.Y + at.Height);
        }
        var around = Around(new(left, top, right - left, bottom - top));
        foreach (var body in moving) if (Meet(body.Destination, around) && Pickable(live, body)) _movingNear.Add(body);
    }

    private static bool Pickable(IPadNearLive live, AreaDrawCommand body) =>
        body.Identity is { } key && live.Index.Contains(key) && !AreaHoverIndex.ClickThrough(live.Index.Row(key));

    // A body that wades is drawn lower than its place says, this one or the other.
    private static TerrainRect Around(TerrainRect at) => new(at.X, at.Y - AreaOverlayPartRules.WadingShift, at.Width, at.Height + 2 * AreaOverlayPartRules.WadingShift);

    private static bool Meet(TerrainRect a, TerrainRect b) => a.X < b.X + b.Width && b.X < a.X + a.Width && a.Y < b.Y + b.Height && b.Y < a.Y + a.Height;

    private void Bind(AreaHoverIndex index)
    {
        if (ReferenceEquals(_index, index)) return;
        _index = index; _byCell = []; _byBlock = [];
        for (var order = 0; order < index.Bodies.Count; order++)
        {
            var body = index.Bodies[order]; var at = body.Destination;
            Put(_byCell, (body.MapX, body.MapY), order);
            for (var y = at.Y >> BlockBits; y <= at.Y + at.Height >> BlockBits; y++)
                for (var x = at.X >> BlockBits; x <= at.X + at.Width >> BlockBits; x++) Put(_byBlock, (x, y), order);
        }

        static void Put(Dictionary<(int X, int Y), List<int>> places, (int X, int Y) place, int order)
        {
            if (!places.TryGetValue(place, out var bodies)) places.Add(place, bodies = []);
            bodies.Add(order);
        }
    }
}
