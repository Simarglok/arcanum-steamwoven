using Arcanum.Data.Area;
using Arcanum.Data.Terrain;
using Arcanum.Input;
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
    /// <summary>The pointer's pick takes the body: it is not taken, away or a faded wall.</summary>
    bool InPick(AreaDrawCommand body);
    bool AreaRoofHit(Vector2 screen);
    bool AcceptsCreature(AreaObjectKey creature, ulong mask);
    (long X, long Y)? ActorCell();
    int HeroFacing { get; }
    /// <summary>Where the hero is drawn, in pixels of the map's picture.</summary>
    TerrainRect? HeroBody { get; }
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
/// with the target where it is drawn now. It names only what the pointer could name and presses by <see cref="AreaObjectPress.PressByKey"/> alone.
/// </summary>
internal sealed class ViewerPadWorld(ViewerScene scene, IViewerPadWorldPort client, ViewerPadTargetMenu menu) : IPadWorldPort, IPadNearLive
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
    private readonly PadTarget _target = new();
    private AreaLoadResult? _area;
    private IReadOnlyList<PadNearThing> _list = [];
    private PadNearThing? _thing;
    private AreaObjectKey? _told;
    // Those the player attacks although they are no foes; the question comes once in a fight.
    private readonly HashSet<AreaObjectKey> _agreed = [];
    private bool _examined, _attacks;
    private double _toldAt, _wordAt, _menuAt;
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
    public void Update(bool plays, bool chooses, bool holds, double now, double seconds)
    {
        if (scene.Area is not { } area || scene.Mode != TerrainViewerMode.Area) { Clear(); return; }
        if (!ReferenceEquals(area, _area)) { if (_area is not null) Clear(); _area = area; }
        if (!plays) { Target = null; return; }
        if (client.HoverIndex() is not { } index || client.ActorCell() is not { } hero || client.WorldCanvas is not { } canvas) { Clear(); return; }
        (_index, _transform, _view) = (index, AreaDrawItem.RasterTransform(canvas.GetViewport()), client.WorldView());
        _list = _near.Read(this);
        var motion = holds || !chooses ? PadHeroMotion.Sent : client.HeroMotion;
        _target.Update(_list, hero, (NeighborDirection)client.HeroFacing, motion, _near.Covered, seconds);
        if (!client.Pick.HeroInCombatMode) _agreed.Clear();
        Show(now);
    }

    internal bool TargetByHandForSelfTest => _target.ByHand;
    internal void ReadNearForSelfTest() => _near.Read(this);

    /// <summary>For a failed test: what stands near the hero and how the asked thing stands with it.</summary>
    internal string WhyForSelfTest(AreaObjectKey key)
    {
        if (_index is null || !_index.Contains(key) || Body(key) is not { } body) return "no body";
        IPadNearLive live = this;
        return $"near {_list.Count}, covered {_near.Covered.Count}, target {_target.Key?.SourceIndex}, body {body.MapX},{body.MapY}, name '{_index.Name(key)}', in the pick {live.InPick(body)}, shown {live.Shown(body)}, on screen {live.OnScreen(body)}, view {_view}";
    }

    /// <summary>The scene goes for another window of the same map: its bodies are held no longer, but the target and what the player agreed to stay.</summary>
    public void WindowMoved()
    {
        (_area, _list, _thing, _told, _wordFor, _lines, _index, Target, Word) = (null, [], null, null, null, [], null!, null, default);
        _near.Clear();
    }

    /// <summary>The map is left: nothing of it is held.</summary>
    public void Clear()
    {
        WindowMoved();
        _agreed.Clear(); _target.Clear();
    }

    private void Show(double now)
    {
        _thing = null;
        if (_target.Key is { } key)
            foreach (var thing in _list.Concat(_near.Covered)) if (thing.Key == key) { _thing = thing; break; }
        if (_thing is not { } faced || Body(faced.Key) is not { } body) { (Target, Word, _wordFor, _told) = (null, default, null, null); return; }
        Tell(faced.Key, now);
        var about = (faced.Key, faced.Dead, client.Pick.HeroInCombatMode, client.PressHeld, client.AnotherHasTheTurn);
        if (_wordFor != about || Math.Abs(now - _wordAt) >= AskAgain)
        {
            var answer = AnswerOf(faced);
            var word = WordOf(faced, answer);
            // The entries tell the same as the word, so they are read again with it.
            if (word != Word) _menuAt = double.NegativeInfinity;
            (Word, _attacks, _wordFor, _wordAt) = (word, answer.Branch == ObjectPressBranch.Attack, about, now);
        }
        if (MenuOpen && Math.Abs(now - _menuAt) >= ReadAgain) (Entries, _menuAt) = (EntriesOf(faced), now);
        var drawn = Picked(body);
        var at = drawn.Hot is { } hot ? new Vector2(drawn.Destination.X + hot.X, drawn.Destination.Y + hot.Y)
            : new Vector2(drawn.Destination.X + drawn.Destination.Width / 2f, drawn.Destination.Y + drawn.Destination.Height);
        var ground = Units(_transform * new Rect2(at - new Vector2((float)RingRadius, (float)RingRadius / 2), new((float)RingRadius * 2, (float)RingRadius)));
        Target = new(faced.Key, _examined ? faced.Name : string.Empty, _lines, Units(OnView(drawn.Destination)), ground) { Person = faced.Kind == PadNearKind.Person };
        var keep = new List<PadBox>();
        if (client.HeroBody is { } hero) keep.Add(Units(OnView(hero)));
        keep.AddRange(client.SpeechBoxes().Select(Units));
        if (_pad.Hud.Stands) keep.AddRange(_pad.Hud.Elements.Select(element => element.Box));
        KeepInView = keep;
        // Not over the edge a television hides, nor over the line of prompts and what is told beside it.
        var free = Units(_view);
        var (left, top) = (Math.Max(free.X, PadPicture.PromptLine.X), Math.Max(free.Y, 54));
        var bottom = _pad.Layers.Notice?.Invoke() is { Length: > 0 } ? PadPicture.NoticeTop : PadPicture.PromptLine.Y;
        Free = new(left, top, Math.Min(free.Right, PadPicture.PromptLine.Right) - left, Math.Min(free.Bottom, bottom) - 12 - top);
    }

    // The body as it is drawn: a moved one before the one of the map's plan.
    private AreaDrawCommand? Body(AreaObjectKey key) =>
        Moving?.FirstOrDefault(body => body.Identity == key) ?? _index.Bodies.FirstOrDefault(body => body.Identity == key);

    private void Tell(AreaObjectKey key, double now)
    {
        var entered = _told != key;
        if (entered) { _told = key; _examined = client.Examine(key); _lines = []; }
        var revision = scene.Session?.Version.Revision ?? 0;
        if (!_examined || !entered && now - _toldAt < ReadAgain && (revision == _toldRevision || now == _toldAt)) return;
        (_toldAt, _toldRevision) = (now, revision);
        _lines = client.ObjectText(key) is { } text ? PadWorldPage.Lines(text.Entry, text.Life) : [];
    }

    private ObjectPressKeys Keys(PadNearThing thing) => PadTargetWords.Keys(client.Pick.HeroInCombatMode, thing.Dead);

    private ObjectPressAnswer AnswerOf(PadNearThing thing) => client.WouldDo(thing.Key, Keys(thing));

    private PadTargetWord WordOf(PadNearThing thing, ObjectPressAnswer answer) => PadTargetWords.Now(client.PressHeld, client.AnotherHasTheTurn, answer, KindOf(thing));

    private IReadOnlyList<PadTargetEntry> EntriesOf(PadNearThing thing) => PadTargetMenu.Entries(menu.Facts(thing, KindOf(thing), AnswerOf(thing), Keys(thing),
        client.PressHeld ? PadTargetWords.NotNow : client.AnotherHasTheTurn ? PadTargetWords.NotYourTurn : null, _lines.Count > 0));

    private PadTargetThing KindOf(PadNearThing thing) =>
        thing.Dead ? PadTargetThing.Body : client.IsOpenDoor(thing.Key) ? PadTargetThing.OpenDoor : PadTargetThing.Other;

    public bool HasOthers => _list.Count > 1 || _list.Count == 1 && _list[0].Key != _thing?.Key;
    public bool HeroWalks => client.HeroMotion == PadHeroMotion.Sent;
    // Whether somebody is a foe may ask a script of theirs, so it is asked at the press and not in every frame of the question.
    public bool AttacksNoFoe(PadTargetOrder order) => _thing is { } thing && Attacks(order, thing) && !_agreed.Contains(thing.Key) && (_pad.AsksAttack || !client.IsFoe(thing.Key));
    private bool Attacks(PadTargetOrder order, PadNearThing thing) => order switch
    {
        PadTargetOrder.Act or PadTargetOrder.FromHere => _attacks && Word.Acts, PadTargetOrder.Attack => client.IsSomebody(thing.Key), _ => false,
    };
    public bool MenuOpen => _pad.TargetMenuOpen;
    public GlyphFamily Family => _pad.Controllers.PadFamily;
    public double Measure(string text, double size, bool heavy) => _pad.EnsureCanvas().Measure(text, size, heavy);

    public void Press(PadTargetOrder order)
    {
        // The world may have changed since the word was drawn: then the press does nothing and the new word shows.
        _wordFor = null;
        if (_thing is not { } thing) return;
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

    public void Step(int by) { if (client.ActorCell() is { } hero) _target.Step(_list, by, hero); }
    public void Drop() { if (client.ActorCell() is { } hero) _target.Drop(hero); }
    public void StopHero() => client.StopHero();
    public void Ask(PadTargetOrder? attack) { Asked = attack; _pad.AskAttack(attack is not null); }

    // What PadNear asks of the shown world.
    AreaHoverIndex IPadNearLive.Index => _index;
    IAreaPickLive IPadNearLive.Pick => client.Pick;
    public IReadOnlyList<AreaDrawCommand>? Moving => client.AreaMovingCommands();
    bool IPadNearLive.Accepts(AreaObjectKey creature, ulong mask) => client.AcceptsCreature(creature, mask);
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

    private PadBox Units(Rect2 pixels)
    {
        var view = client.WorldCanvas!.GetViewport().GetVisibleRect().Size;
        var (scale, x, y) = PadPicture.Place(view.X, view.Y);
        return new((pixels.Position.X - x) / scale, (pixels.Position.Y - y) / scale, pixels.Size.X / scale, pixels.Size.Y / scale);
    }
}
