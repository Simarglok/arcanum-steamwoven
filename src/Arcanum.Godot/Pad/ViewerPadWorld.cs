using Arcanum.Data.Area;
using Arcanum.Data.Terrain;
using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>What <see cref="ViewerPadWorld"/> asks of the client, by the names it has there.</summary>
internal interface IViewerPadWorldPort
{
    AreaHoverIndex? HoverIndex();
    TerrainCanvas? WorldCanvas { get; }
    IAreaPickLive Pick { get; }
    IReadOnlyList<AreaDrawCommand>? AreaMovingCommands();
    byte AreaAlphaAt(AreaDrawCommand body, Transform2D transform, int x, int y);
    /// <summary>The picture of a body as the map read it; null for one it does not hold, as the hero's own.</summary>
    DecodedAreaFrame? PictureOf(AreaDrawCommand body);
    /// <summary>The pointer's pick takes the body: it is not taken, away or a faded wall.</summary>
    bool InPick(AreaDrawCommand body);
    bool AreaRoofHit(Vector2 screen);
    /// <summary>What the pointer's press would find on a pixel of the view.</summary>
    /// <param name="spared">What the pick sees through.</param>
    AreaObjectKey? PointedAt(Vector2 screen, Func<AreaObjectKey, bool>? spared);
    /// <summary>The cell of the drawn chart a click on a pixel means.</summary>
    CellCoord? CellUnder(Vector2 screen);
    bool AcceptsCreature(AreaObjectKey creature, ulong mask);
    /// <summary>The hero sees the creature by the game's own sight; null for one that prowls or that nothing is known of.</summary>
    bool? HeroSees(AreaObjectKey creature);
    (long X, long Y)? ActorCell();
    int HeroFacing { get; }
    /// <summary>Where the hero is drawn, in pixels of the map's picture.</summary>
    TerrainRect? HeroBody { get; }
    /// <summary>The game's own rings are drawn at the target.</summary>
    /// <param name="hasPlace">Its body tells the place it stands on.</param>
    bool RingsTarget(AreaObjectKey key, bool hasPlace);
    PadHeroMotion HeroMotion { get; }
    ObjectPressAnswer WouldDo(AreaObjectKey key, ObjectPressKeys keys);
    ObjectPressOutcome PressByKey(AreaObjectKey key, ObjectPressKeys keys);
    /// <summary>A press would be held back before it reaches the target: a window, a change of place, a cast, an open choice, a thing on the cursor. Only asks.</summary>
    bool PressHeld { get; }
    bool AnotherHasTheTurn { get; }
    bool IsOpenDoor(AreaObjectKey key);
    bool IsFoe(AreaObjectKey key);
    /// <summary>An attack on the object strikes a living creature.</summary>
    bool IsSomebody(AreaObjectKey key);
    /// <summary>The object's examine script lets the game tell of it; asked once when it becomes the target, as when the pointer enters it.</summary>
    bool Examine(AreaObjectKey key);
    /// <summary>The text of the hover window, without showing it.</summary>
    (AreaMessageEntry Entry, (AreaLife Life, bool PcSide)? Life)? ObjectText(AreaObjectKey key);
    void StopHero();
    /// <summary>The texts over the heads, in pixels of the view.</summary>
    IEnumerable<Rect2> SpeechBoxes();
    /// <summary>The part of the view between the original's strips.</summary>
    Rect2 WorldView();
}

/// <summary>
/// The target of the pad in the client: once a frame it reads what is near the hero, lets <see cref="PadTarget"/> choose, and answers <see cref="PadWorldPage"/>
/// with the target where it is drawn now. It names only what <see cref="PadNear"/> lists and presses by <see cref="AreaObjectPress.PressByKey"/> alone.
/// </summary>
internal sealed class ViewerPadWorld(ViewerScene scene, IViewerPadWorldPort client, ViewerPadTargetMenu menu) : IPadWorldPort, IPadNamesPort, IPadNearLive
{
    // What the window tells can change without a revision that says so (the light, the distance), so it is read again after this many seconds.
    private const double ReadAgain = .25;
    // What A does is asked anew after so long, and at once when the target, his death, the combat mode or the turn changes: at a body the question takes half a millisecond.
    private const double AskAgain = .1;
    // Half the width of the ring on the ground, in pixels of the map's picture; a tile is 80 x 40.
    private const double RingRadius = 38;

    // Set by the pad when it takes the world as a part of it, before anything is asked.
    private ViewerPad _pad = null!;

    private readonly PadNear _near = new();
    // What a finger chose farther away than what is near, as long as it is the target.
    private readonly PadNear _farOff = new();
    private AreaObjectKey? _far;
    private int _farSteps;
    private double _now;
    private readonly PadTarget _target = new();
    // The thing in focus among the names. It is marked in place of the target, which stays as it is until the player acts.
    private readonly PadTarget _named = new();
    // Things whose examine script kept them silent since the names came; they have no name there either.
    private readonly HashSet<AreaObjectKey> _silent = [];
    // Whether the hero sees those whom other bodies cover: asked anew after ReadAgain and when he or they stand elsewhere.
    private readonly Dictionary<AreaObjectKey, ((long, long) Hero, (long, long) Cell, double At, bool? Sees)> _sight = [];
    private AreaLoadResult? _area;
    private IReadOnlyList<PadNearThing> _list = [];
    private PadNearThing? _thing;
    private ObjectPressAnswer _answer;
    private AreaObjectKey? _told;
    // Those the player attacks although they are no foes; the question comes once in a fight.
    private readonly HashSet<AreaObjectKey> _agreed = [];
    private bool _examined, _attacks;
    private double _toldAt, _wordAt, _menuAt, _turnListedAt = double.NegativeInfinity;
    private (AreaObjectKey Key, bool Dead, bool Combat, bool Held, bool Waits)? _wordFor;
    private long _toldRevision;
    private IReadOnlyList<(string, string)> _lines = [];
    private AreaHoverIndex _index = null!;
    private Transform2D _transform;
    private Rect2 _view;

    public PadWorldTarget? Target { get; private set; }
    public PadTargetWord Word { get; private set; }
    public IReadOnlyList<PadTargetEntry> Entries { get; private set; } = [];
    public PadTargetOrder? Asked { get; private set; }
    public IReadOnlyList<PadBox> KeepInView { get; private set; } = [];
    public PadBox Free { get; private set; }

    internal void PartOf(ViewerPad pad) => _pad = pad;

    /// <summary>One frame of the world, after it moved and before it is drawn.</summary>
    /// <param name="plays">The world is on screen and the pad plays by its layers.</param>
    /// <param name="chooses">The world is the top layer; under a question nothing else is chosen.</param>
    /// <param name="holds">The button of A is down: what the player presses on is not changed under the finger.</param>
    /// <param name="turn">A round runs: the target is the one the player chose for the turn, from the whole view, and it stays when another one has the turn.</param>
    public void Update(bool plays, bool chooses, bool holds, double now, double seconds, bool turn = false)
    {
        (OnlyChooses, _now) = (turn, now);
        if (!SameArea()) return;
        if (!plays) { Target = null; return; }
        if (See() is not { } hero) return;
        if (turn && !_pad.Turn.Acts) { (Target, Near, _thing, _list, _turnListedAt) = (null, null, null, [], double.NegativeInfinity); return; }
        // The whole view takes longer to read, and in the hero's turn nobody else moves. That the target fell is seen in the same frame.
        if (!turn) _list = WithFar(_near.Read(this));
        else if (Math.Abs(now - _turnListedAt) >= AskAgain || _thing is { Kind: PadNearKind.Person } last && (client.Pick.Target(last.Key)?.Dead == true) != last.Dead) (_list, _turnListedAt) = (_near.Read(this, new(PadNearAsk.WholeView, AreaPickSparing.Spared(client.Pick, altHeld: true), _ => true)), now);
        var motion = holds || !chooses || turn ? PadHeroMotion.Sent : client.HeroMotion;
        _target.Update(_list, hero, (NeighborDirection)client.HeroFacing, motion, Covered, seconds);
        if (_pad.Names is { } names)
        {
            if (names.Marked is { } marked) { if (marked != _named.Key) _named.Choose(marked, hero, Near?.Any(thing => thing.Key == marked && thing.Dead) == true); }
            // While the names wait for the next window of the map the focus is not told, but it stays.
            else if (Near is not null) _named.Clear();
            _named.Update(_list, hero, (NeighborDirection)client.HeroFacing, PadHeroMotion.Sent, _near.Covered, seconds);
        }
        else _named.Clear();
        if (!client.Pick.HeroInCombatMode) _agreed.Clear();
        Show(now);
        Near = _pad.Names is null ? null : ReadNames();
    }

    // False: no map is shown. Another map forgets what was held of the last.
    private bool SameArea()
    {
        if (scene.Area is not { } area || scene.Mode != TerrainViewerMode.Area) { Clear(); return false; }
        if (!ReferenceEquals(area, _area)) { if (_area is not null) Clear(); _area = area; }
        return true;
    }

    // The picture of this frame, which everything below is measured on, and the hero's cell; null without one.
    private (long X, long Y)? See()
    {
        if (client.HoverIndex() is not { } index || client.ActorCell() is not { } hero || client.WorldCanvas is not { } canvas) { Clear(); return null; }
        (_index, _transform, _view) = (index, AreaDrawItem.RasterTransform(canvas.GetViewport()), client.WorldView());
        KeepFree();
        return hero;
    }

    /// <summary>The world of this frame for a choice that lies over it; null without a map.</summary>
    internal (long X, long Y)? SeeForChoice() => SameArea() ? See() : null;

    /// <summary>The target the player had before a choice opened.</summary>
    internal AreaObjectKey? Faced => _target.Key;

    /// <summary>A thing as the world shows its target: where it is drawn and what the window tells of it. Null when the map draws no body of it.</summary>
    internal PadWorldTarget? Shown(AreaObjectKey key, string name, double now)
    {
        // The choice reaches farther than what is near the hero.
        if ((Moving?.FirstOrDefault(other => other.Identity == key) ?? _index.Bodies.FirstOrDefault(other => other.Identity == key)) is not { } body) return null;
        Tell(key, now);
        return Placed(key, name, true, body);
    }

    private PadWorldTarget Placed(AreaObjectKey key, string name, bool person, AreaDrawCommand body)
    {
        var drawn = Picked(body);
        var at = drawn.Hot is { } hot ? new Vector2(drawn.Destination.X + hot.X, drawn.Destination.Y + hot.Y)
            : new Vector2(drawn.Destination.X + drawn.Destination.Width / 2f, drawn.Destination.Y + drawn.Destination.Height);
        return new(key, _examined ? name : string.Empty, _lines, Units(OnView(drawn.Destination)), Ring(at)) { Person = person, Ringed = client.RingsTarget(key, drawn.Hot is not null) };
    }

    private PadBox Ring(Vector2 at) => Units(_transform * new Rect2(at - new Vector2((float)RingRadius, (float)RingRadius / 2), new((float)RingRadius * 2, (float)RingRadius)));

    /// <summary>The hero where he is drawn, else his cell.</summary>
    internal PadBox HeroBox((long X, long Y) cell) => client.HeroBody is { } hero ? Units(OnView(hero)) : GroundBox(cell);

    /// <summary>The game's own rings are drawn at the hero when he is the target.</summary>
    internal bool HeroRinged => client.RingsTarget(TerrainCanvas.ActorSentinel, client.HeroBody is not null);

    /// <summary>A place of the world's canvas as it is seen now, in units of 1920 × 1080.</summary>
    internal (double X, double Y) Seen(Vector2 place) => Units(_transform * new Rect2(place, Vector2.Zero)) is var at ? (at.X, at.Y) : default;

    /// <summary>The ring around the middle of a cell.</summary>
    internal PadBox RingOn((long X, long Y) cell) => Ring(Middle(cell));

    /// <summary>A box of the world's canvas as it is seen now, in units of 1920 × 1080.</summary>
    internal PadBox SeenBox(Rect2 place) => Units(_transform * place);

    /// <summary>The square of cells around one, as the box of its rhomb.</summary>
    internal PadBox GroundBox((long X, long Y) cell, int radius = 0) => GroundBoxOf(ChartCell(cell), 2 * radius + 1);

    /// <summary>The rhomb of a cell of the drawn chart, so many times as large.</summary>
    internal PadBox GroundBoxOf(CellCoord cell, double size)
    {
        var half = new Vector2(AreaCellPicking.HalfWidth, AreaCellPicking.HalfHeight) * (float)size;
        return Units(_transform * new Rect2(Middle(cell) - half, half * 2));
    }

    /// <summary>The zoom after the shown one, the first again after the last.</summary>
    /// <param name="scale">The scale of the Steamwoven steps; null while they are off.</param>
    internal static double? NextZoom(TerrainCameraController camera, Vector2 viewport, double? scale) =>
        WorldZoomPolicy.NextStep(camera.State.Zoom, scale is { } steps ? SteamwovenWorldZoom.Steps(steps) : WorldZoomPolicy.PadSteps, camera.ZoomFloor(viewport) / camera.ZoomScale);

    /// <summary>A drawn roof covers the middle of the cell.</summary>
    internal bool UnderRoof(CellCoord cell) => client.AreaRoofHit(_transform * Middle(cell));

    /// <summary>The middle of the cell is in the part of the view where a mark is seen.</summary>
    internal bool InView((long X, long Y) cell) => AwayFromView(cell) <= 0;

    /// <summary>How far the middle of the cell is from that part; 0 inside it.</summary>
    internal double AwayFromView((long X, long Y) cell) => GroundBox(cell) is var box ? Math.Max(0, Math.Max(Free.X - box.CentreX, box.CentreX - Free.Right)) + Math.Max(0, Math.Max(Free.Y - box.CentreY, box.CentreY - Free.Bottom)) : 0;

    private Vector2 Middle((long X, long Y) cell) => Middle(ChartCell(cell));
    /// <summary>The middle of a cell of the drawn chart on the world's canvas.</summary>
    internal static Vector2 Middle(CellCoord cell) => AreaCellPicking.Center(cell) is var at ? new((float)at.X, (float)at.Y) : default;

    /// <summary>The cell of the drawn chart that a cell of the map is.</summary>
    internal CellCoord ChartCell((long X, long Y) cell) => scene.Actor.Session is AreaGridSession grid ? grid.Chart.ToChart(new(cell.X, cell.Y)) : new(checked((int)cell.X), checked((int)cell.Y));

    internal bool TargetByHandForSelfTest => _target.ByHand;
    internal void ReadNearForSelfTest() => _near.Read(this);

    /// <summary>For a failed test: what stands near the hero and how the asked thing stands with it.</summary>
    internal string WhyForSelfTest(AreaObjectKey key)
    {
        if (_index is null || !_index.Contains(key) || (Body(key) ?? _index.Bodies.FirstOrDefault(other => other.Identity == key)) is not { } body) return "no body";
        IPadNearLive live = this;
        return $"near {_list.Count}, covered {_near.Covered.Count}, target {_target.Key?.SourceIndex}, body {body.MapX},{body.MapY}, name '{_index.Name(key)}', in the pick {live.InPick(body)}, shown {live.Shown(body)}, on screen {live.OnScreen(body)}, view {_view}";
    }

    /// <summary>The scene goes for another window of the same map: its bodies are held no longer, but the target and what the player agreed to stay.</summary>
    public void WindowMoved()
    {
        (_area, _list, _thing, _told, _wordFor, _lines, _index, Target, Word, Near) = (null, [], null, null, null, [], null!, null, default, null);
        _near.Clear(); _farOff.Clear(); _sight.Clear();
        _turnListedAt = double.NegativeInfinity;
    }

    /// <summary>The map is left: nothing of it is held.</summary>
    public void Clear()
    {
        WindowMoved();
        _agreed.Clear(); _target.Clear(); _named.Clear();
    }

    public bool OnlyChooses { get; private set; }

    /// <summary>The thing in focus now, with what a press on it would do; null without one. For the plan of a turn.</summary>
    internal (PadNearThing Thing, ObjectPressAnswer Answer)? Meant => _thing is { } thing ? (thing, _answer) : null;

    /// <summary>Everything in view that may be named, nearest first (<see cref="PadNear"/>).</summary>
    internal IReadOnlyList<PadNearThing> Things => _list;

    /// <summary>A press on it would do something.</summary>
    internal bool TakesPress(PadNearThing thing) => AnswerOf(thing) is { Goal: not Arcanum.Simulation.Goals.HeroClickGoal.None } or { Branch: ObjectPressBranch.Attack };

    internal void Choose(PadNearThing thing, (long X, long Y) hero) => _target.Choose(thing.Key, hero, thing.Dead);

    /// <summary>The creatures that stand on this map and the player does not see: under a roof, invisible, hidden.</summary>
    internal IReadOnlyCollection<(AreaObjectKey, CellCoord)> Unseen()
    {
        if (_index is null) return [];
        IPadNearLive live = this;
        var unseen = new List<(AreaObjectKey, CellCoord)>();
        foreach (var body in _index.Bodies.Concat(Moving ?? []))
            if (body.Identity is { } key && _index.Contains(key) && _index.Row(key) is { Type: AreaHoverIndex.NpcType } row && !(live.InPick(body) && live.Shown(body) && client.AcceptsCreature(key, AreaPointerPick.PressMask)))
                unseen.Add((key, ChartCell(client.Pick.LiveCell(row))));
        return unseen;
    }

    // Where a creature is drawn now, also one that left its first place.
    private AreaDrawCommand? AnyBody(AreaObjectKey key) => Moving?.LastOrDefault(body => body.Identity == key) ?? _index?.Bodies.FirstOrDefault(body => body.Identity == key);

    /// <summary>The player sees the creature, wherever on the map it is: it is not under a roof, invisible or hidden, and it stands open on the screen or the hero sees it himself.</summary>
    internal bool Sees(AreaObjectKey key) => _index is not null && _index.Contains(key) && AnyBody(key) is { } body && (IPadNearLive)this is var live && live.InPick(body) && live.Shown(body)
        && client.AcceptsCreature(key, AreaPointerPick.PressMask) && PadFightOrder.Sees(client.WorldCanvas?.AreaBodyOpen(key) == true, client.HeroSees(key));

    /// <summary>The creature as it is drawn now, for one whose body has no standing frames (<see cref="TerrainCanvas.FigureOf"/>).</summary>
    internal BodyFigure? FigureOf(AreaObjectKey key) => client.WorldCanvas?.FigureOf(key, AnyBody(key));

    private void Show(double now)
    {
        _thing = null;
        if ((_pad.Names is null ? _target : _named).Key is { } key)
            foreach (var thing in _list.Concat(Covered)) if (thing.Key == key) { _thing = thing; break; }
        if (_thing is not { } faced || Body(faced.Key) is not { } body) { (Target, Word, _wordFor, _told) = (null, default, null, null); return; }
        Tell(faced.Key, now);
        var about = (faced.Key, faced.Dead, client.Pick.HeroInCombatMode, client.PressHeld, client.AnotherHasTheTurn);
        if (_wordFor != about || Math.Abs(now - _wordAt) >= AskAgain)
        {
            var answer = AnswerOf(faced);
            var word = WordOf(faced, answer);
            // The entries tell the same as the word, so they are read again with it.
            if (word != Word) _menuAt = double.NegativeInfinity;
            (Word, _answer, _attacks, _wordFor, _wordAt) = (word, answer, answer.Branch == ObjectPressBranch.Attack, about, now);
        }
        if (MenuOpen && Math.Abs(now - _menuAt) >= ReadAgain) (Entries, _menuAt) = (EntriesOf(faced), now);
        Target = Placed(faced.Key, faced.Name, faced.Kind == PadNearKind.Person, body);
    }

    private void KeepFree()
    {
        var keep = new List<PadBox>();
        if (client.HeroBody is { } hero) keep.Add(Units(OnView(hero)));
        Speech = [.. client.SpeechBoxes().Select(Units)];
        keep.AddRange(Speech);
        if (_pad.Hud.Stands) keep.AddRange(_pad.Hud.Elements.Select(element => element.Box));
        keep.AddRange(_pad.SlotBoxes);
        KeepInView = keep;
        // Not over the edge a television hides, nor over the line of prompts and what is told beside it.
        var free = Units(_view);
        var (left, top) = (Math.Max(free.X, PadPicture.PromptLine.X), Math.Max(free.Y, 54));
        var bottom = _pad.Layers.Notice?.Invoke() is { Length: > 0 } ? PadPicture.NoticeTop(Look, _pad.Layers.LineRaise) : PadPicture.PromptLine.Y - _pad.Layers.LineRaise;
        Free = new(left, top, Math.Min(free.Right, _pad.Names?.ListBox?.X - 12 ?? PadPicture.PromptLine.Right) - left, Math.Min(free.Bottom, bottom) - 12 - top);
    }

    private AreaDrawCommand? Body(AreaObjectKey key) => _near.Body(key) ?? (_far == key ? _farOff.Body(key) : null);

    private IReadOnlyList<PadNearThing> Covered => _far is null || _farOff.Covered.Count == 0 ? _near.Covered : [.. _near.Covered, .. _farOff.Covered.Where(thing => _near.Body(thing.Key) is null)];

    public IReadOnlyList<PadNamed>? Near { get; private set; }
    // Without the slots, which go when the names come.
    public IReadOnlyList<PadBox> Hud => _pad.Hud.Stands ? [.. _pad.Hud.Values.Select(element => element.Box)] : [];
    public IReadOnlyList<PadBox> Speech { get; private set; } = [];
    public bool HasNear => _list.Count > 0;
    public bool NamesStand => _pad.Names is { ListBox: null };

    // The list, and in its place the thing in focus while somebody passes before it: the focus does not jump then.
    private List<PadNamed> ReadNames()
    {
        var things = _near.With(_named.Key);
        var names = new List<PadNamed>(things.Count);
        foreach (var thing in things)
            if (Body(thing.Key) is { } body)
                names.Add(new(thing.Key, _silent.Contains(thing.Key) ? "Something" : thing.Name, thing.Kind, thing.Steps, Units(OnView(Picked(body).Destination))) { Dead = thing.Dead, Follower = thing.Follower });
        return names;
    }

    public void OpenNames()
    {
        if (_index is null || _list.Count == 0 || client.ActorCell() is not { } hero) return;
        _silent.Clear();
        if (_thing is { } faced)
        {
            // Also a target that somebody covers for a moment is among the names and has the focus.
            _named.Choose(faced.Key, hero, faced.Dead);
            if (!_examined) _silent.Add(faced.Key);
        }
        Near = ReadNames();
        _pad.OpenNames(_thing?.Key);
    }

    public bool Paper => _thing is { } thing && Written(thing.Key) && _answer.Goal == Arcanum.Simulation.Goals.HeroClickGoal.Pickup;
    private bool Written(AreaObjectKey key) => _index is not null && _index.Contains(key) && _index.Row(key).Type == (int)Arcanum.Session.SessionItemType.Written;
    public void WillRead() => _pad.Papers.WillRead();
    public bool Holds => _pad.Controllers.Settings.Preferences.Holds == PadHoldMode.Hold;
    public string? Given => _pad.Papers.Given;
    public void ReadGiven() => _pad.Papers.ReadGiven();

    public bool HasCompanions => _pad.Companions.Any;
    public void OpenCompanions() => _pad.OpenCompanions(null);

    public void Choose() { if (_thing is { } thing && client.ActorCell() is { } hero) _target.Choose(thing.Key, hero, thing.Dead); }

    private void Tell(AreaObjectKey key, double now)
    {
        var entered = _told != key;
        if (entered) { _told = key; _examined = client.Examine(key); _lines = []; if (!_examined) _silent.Add(key); }
        var revision = scene.Session?.Version.Revision ?? 0;
        if (!_examined || !entered && now - _toldAt < ReadAgain && (revision == _toldRevision || now == _toldAt)) return;
        (_toldAt, _toldRevision) = (now, revision);
        _lines = client.ObjectText(key) is { } text ? PadWorldPage.Lines(text.Entry, text.Life) : [];
    }

    private ObjectPressKeys Keys(PadNearThing thing) => PadTargetWords.Keys(client.Pick.HeroInCombatMode, thing.Dead) with { Aim = OnlyChooses ? _pad.Turn.Choice.Aimed : null };

    private ObjectPressAnswer AnswerOf(PadNearThing thing) => client.WouldDo(thing.Key, Keys(thing));

    private PadTargetWord WordOf(PadNearThing thing, ObjectPressAnswer answer) => PadTargetWords.Now(client.PressHeld, client.AnotherHasTheTurn, answer, KindOf(thing));

    private IReadOnlyList<PadTargetEntry> EntriesOf(PadNearThing thing)
    {
        var facts = menu.Facts(thing, KindOf(thing), AnswerOf(thing), Keys(thing),
            client.PressHeld ? PadTargetWords.NotNow : client.AnotherHasTheTurn ? PadTargetWords.NotYourTurn : null, _lines.Count > 0) with { TakesOrders = _pad.Companions.EntityOf(thing.Key) is not null };
        return OnlyChooses ? PadTurnWords.Entries(facts, _pad.Turn.MenuOf(thing, asSeen: true)) : PadTargetMenu.Entries(facts);
    }

    private PadTargetThing KindOf(PadNearThing thing) =>
        thing.Dead ? PadTargetThing.Body : client.IsOpenDoor(thing.Key) ? PadTargetThing.OpenDoor : PadTargetThing.Other;

    // In a fight without rounds the D-pad goes over the living, and over the rest only where nobody is near.
    private IReadOnlyList<PadNearThing> Others => PadTarget.StepsOver(_list, client.Pick.HeroInCombatMode);
    public bool HasOthers => Others is var others && (others.Count > 1 || others.Count == 1 && others[0].Key != _thing?.Key);
    public bool HeroWalks => client.HeroMotion == PadHeroMotion.Sent;
    // Whether somebody is a foe may ask a script of theirs, so it is asked at the press and not in every frame of the question.
    public bool AttacksNoFoe(PadTargetOrder order) => _thing is { } thing && Attacks(order, thing) && !_agreed.Contains(thing.Key) && (_pad.AsksAttack || !client.IsFoe(thing.Key));
    private bool Attacks(PadTargetOrder order, PadNearThing thing) => order switch
    {
        PadTargetOrder.Act or PadTargetOrder.FromHere => _attacks && Word.Acts, PadTargetOrder.Attack => client.IsSomebody(thing.Key), _ => false,
    };
    public bool MenuOpen => _pad.TargetMenuOpen;
    public GlyphFamily Family => _pad.Controllers.PadFamily;
    public double Measure(string text, double size, bool heavy) => _pad.Measure(text, size, heavy);
    public PadLook Look => _pad.Look;

    public void Press(PadTargetOrder order)
    {
        // The world may have changed since the word was drawn: then the press does nothing and the new word shows.
        _wordFor = null;
        _pad.Papers.Pressed(_thing is { } meant && Written(meant.Key));
        if (_thing is not { } thing) return;
        if (order == PadTargetOrder.Orders) { if (_pad.Companions.EntityOf(thing.Key) is { } who) _pad.OpenCompanions(who); return; }
        if (OnlyChooses && _pad.Turn.MenuOf(thing, asSeen: false).Refuses(order) is not null)
        {
            // An entry that is lit only because the player does not see who stands in the way: he goes as near as he can, as with A.
            if (PadTargetMenu.Holds(Entries, EntriesOf(thing), order)) _pad.Turn.GoNearer(_pad.Turn.MenuOf(thing, asSeen: true), order);
            return;
        }
        ObjectPressOutcome outcome;
        var attacks = Attacks(order, thing);
        if (order == PadTargetOrder.Act)
        {
            if (!Word.Acts || WordOf(thing, AnswerOf(thing)) != Word) return;
            if (attacks) _agreed.Add(thing.Key);
            outcome = client.PressByKey(thing.Key, Keys(thing));
        }
        else
        {
            if (!PadTargetMenu.Holds(Entries, EntriesOf(thing), order) || order == PadTargetOrder.FromHere && WordOf(thing, AnswerOf(thing)) != Word) return;
            if (attacks) _agreed.Add(thing.Key);
            outcome = menu.Carry(order, thing.Key, Keys(thing));
        }
        GD.Print($"Pad press on {thing.Key.SourceIndex}: {(order == PadTargetOrder.Act ? Word.Text : order)}, {outcome}");
    }

    public void OpenMenu(bool open)
    {
        if (open && _thing is { } thing) Entries = EntriesOf(thing);
        _pad.OpenTargetMenu(open);
        if (open && Entries is [var first, ..]) Focus(first.Order);
    }

    public void Focus(PadTargetOrder entry) => _pad.Layers.SetFocus(PadTargetMenuPage.IdOf(entry));

    public void Step(int by) { if (client.ActorCell() is { } hero) _target.Step(Others, by, hero); }
    public void Drop() { if (client.ActorCell() is { } hero) _target.Drop(hero); }

    /// <summary>The same after the target of this frame was read: what was read of it goes too.</summary>
    internal void LetGo() { Drop(); (Target, Word, _thing, _wordFor, _told) = (null, default, null, null, null); }

    public void StopHero() { _pad.Papers.Stopped(); client.StopHero(); }

    // The near things, and the one a finger chose farther away.
    private IReadOnlyList<PadNearThing> WithFar(IReadOnlyList<PadNearThing> near)
    {
        if (_far is not { } key) return near;
        if (_target.Key != key) { _far = null; _farOff.Clear(); return near; }
        if (near.Any(thing => thing.Key == key)) return near;
        // Neither he nor it is more than a few steps away from where they were a frame ago.
        if (_farOff.Read(this, new(Math.Min(PadNearAsk.WholeView, _farSteps + 4), AreaPickSparing.Spared(client.Pick, altHeld: true), other => other == key)) is not [var far, ..]) return near;
        _farSteps = far.Steps;
        return [.. near, far];
    }

    /// <summary>What a finger on a place means: what the pointer finds there, then what is drawn smaller than a finger and lies under it, the nearest first. Whether it can be named or chosen the asker knows.</summary>
    /// <param name="spared">What the pick of an open choice sees through; null: what the press on the world does.</param>
    internal IReadOnlyList<AreaObjectKey> SeenAt(double x, double y, Func<AreaObjectKey, bool>? spared = null)
    {
        if (_index is null || client.WorldCanvas is null) return [];
        var seen = new List<AreaObjectKey>();
        if (client.PointedAt(Pixels(x, y), spared ?? AreaPickSparing.Spared(client.Pick, altHeld: true)) is { } found) seen.Add(found);
        const double reach = PadTouch.Least / 2;
        seen.AddRange(_index.Bodies.Concat(Moving ?? []).Where(body => body.Identity is { } key && _index.Contains(key)).Select(body => (body.Identity!.Value, Box: Units(OnView(Picked(body).Destination))))
            .Where(body => Under(x, body.Box.CentreX, body.Box.Width) && Under(y, body.Box.CentreY, body.Box.Height) && (body.Box.Width < PadTouch.Least || body.Box.Height < PadTouch.Least))
            .OrderBy(body => Math.Pow(body.Box.CentreX - x, 2) + Math.Pow(body.Box.CentreY - y, 2)).Select(body => body.Value).Where(key => !seen.Contains(key)));
        return seen;

        static bool Under(double at, double middle, double size) => Math.Abs(at - middle) <= Math.Max(reach, size / 2);
    }

    /// <summary>The hero is drawn at the place.</summary>
    internal bool HeroAt(double x, double y, (long X, long Y) cell) => HeroBox(cell) is var box && x >= box.X && x < box.Right && y >= box.Y && y < box.Bottom;

    /// <summary>The cell of the map a click at the place means.</summary>
    internal (long X, long Y)? CellAt(double x, double y) => client.WorldCanvas is null || client.CellUnder(Pixels(x, y)) is not { } cell ? null
        : scene.Actor.Session is AreaGridSession grid ? grid.Chart.ToWorld(cell) is var at ? (at.X, at.Y) : null : (cell.X, cell.Y);

    internal bool InRound => _pad.Turn.InRound;

    public bool ChooseAt(double x, double y)
    {
        if (client.ActorCell() is not { } hero || SeenAt(x, y) is not { Count: > 0 } seen) return false;
        // Everything in view, as in a turn: the pointer reaches farther than what is near.
        var things = _farOff.Read(this, new(PadNearAsk.WholeView, AreaPickSparing.Spared(client.Pick, altHeld: true), seen.Contains));
        foreach (var key in seen)
        {
            if (things.FirstOrDefault(thing => thing.Key == key) is not { Name: not null } thing || !TakesPress(thing)) continue;
            (_far, _farSteps, _wordFor) = (key, thing.Steps, null);
            _target.Choose(key, hero, thing.Dead);
            if (_list.All(near => near.Key != key)) _list = [.. _list, thing];
            Show(_now);
            return true;
        }
        return false;
    }

    public void WalkTo(double x, double y)
    {
        if (client.WorldCanvas is null || client.CellUnder(Pixels(x, y)) is not { } cell) return;
        _pad.EndStickFollow();
        _pad.Turn.WalkTo(cell, null);
    }
    public void Ask(PadTargetOrder? attack) { Asked = attack; _pad.AskAttack(attack is not null); }

    // What PadNear asks of the shown world.
    AreaHoverIndex IPadNearLive.Index => _index;
    IAreaPickLive IPadNearLive.Pick => client.Pick;
    public IReadOnlyList<AreaDrawCommand>? Moving => client.AreaMovingCommands();
    bool IPadNearLive.Accepts(AreaObjectKey creature, ulong mask) => client.AcceptsCreature(creature, mask);
    bool? IPadNearLive.HeroSees(AreaObjectKey creature)
    {
        var (hero, cell) = (client.ActorCell() ?? default, client.Pick.LiveCell(_index.Row(creature)));
        if (_sight.TryGetValue(creature, out var known) && known.Hero == hero && known.Cell == cell && Math.Abs(_now - known.At) < ReadAgain) return known.Sees;
        var sees = client.HeroSees(creature);
        _sight[creature] = (hero, cell, _now, sees);
        return sees;
    }
    (long X, long Y) IPadNearLive.HeroCell => client.ActorCell() ?? default;
    bool IPadNearLive.InPick(AreaDrawCommand body) => client.InPick(body);
    bool IPadNearLive.Shown(AreaDrawCommand body) => client.WorldCanvas is { } canvas && !canvas.AreaRoofCovers(body.Identity!.Value) && !canvas.AreaBodyUnseen(body);
    bool IPadNearLive.Opaque(AreaDrawCommand body, int x, int y) => client.AreaAlphaAt(Picked(body), _transform, x, y) != 0;
    bool IPadNearLive.RoofAt(int x, int y) => client.AreaRoofHit(new(x, y));
    PadScreenBox IPadNearLive.OnScreen(AreaDrawCommand body)
    {
        var box = OnView(Picked(body).Destination).Intersection(_view);
        return new((int)Math.Floor(box.Position.X), (int)Math.Floor(box.Position.Y), (int)Math.Ceiling(box.End.X), (int)Math.Ceiling(box.End.Y));
    }

    private AreaDrawCommand Picked(AreaDrawCommand body) => client.WorldCanvas?.AreaPickedBody(body) ?? body;
    private Rect2 OnView(TerrainRect at) => _transform * new Rect2(at.X, at.Y, at.Width, at.Height);

    /// <summary>A way over the screen, in units, as a way over the drawn world.</summary>
    internal Vector2 Ground((double X, double Y) way)
    {
        var view = client.WorldCanvas!.GetViewport().GetVisibleRect().Size;
        return new Vector2((float)way.X, (float)way.Y) * (float)PadPicture.Place(view.X, view.Y).Scale / _transform.Scale;
    }

    private Vector2 Pixels(double x, double y)
    {
        var view = client.WorldCanvas!.GetViewport().GetVisibleRect().Size;
        var (scale, left, top) = PadPicture.Place(view.X, view.Y);
        return new((float)(left + x * scale), (float)(top + y * scale));
    }

    private PadBox Units(Rect2 pixels)
    {
        var view = client.WorldCanvas!.GetViewport().GetVisibleRect().Size;
        var (scale, x, y) = PadPicture.Place(view.X, view.Y);
        return new((pixels.Position.X - x) / scale, (pixels.Position.Y - y) / scale, pixels.Size.X / scale, pixels.Size.Y / scale);
    }
}
