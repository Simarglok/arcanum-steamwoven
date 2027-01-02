using Arcanum.Input;

namespace Arcanum.Presentation.Pad;

/// <summary>One prompt: the sign of its button, its word, and for a row with a held action that word and how far the hold is, 0 to 1.</summary>
/// <param name="Text">Empty when only the held action can act now.</param>
/// <param name="Lasts">The action lasts while the button is held.</param>
public sealed record PadPrompt(string Id, string Sign, string Text, string? HeldText = null, double Held = 0, bool Lasts = false)
{
    /// <summary>The prompt as plain text.</summary>
    public string Line => Text.Length == 0 ? $"Hold {Sign} {HeldText}" : $"{(Lasts ? "Hold " : "")}{Sign} {Text}";
}

/// <summary>What a page may ask of the layers: the focus of its own layer, and to lay one over it.</summary>
public interface IPadLayers
{
    /// <summary>The element of a layer that had the focus when the layer was shown last.</summary>
    string? Held(string layer);
    /// <summary>Puts the focus of a layer on an element, at the latest when it is shown next.</summary>
    void SetFocus(string layer, string id);
    void Open(IPadPage page);
    /// <summary>How far the held action of a row is, 0 to 1.</summary>
    double Filled(string row);
    /// <summary>Takes a layer of the pad away, with those over it.</summary>
    void Close(string id);
    /// <summary>The layer lies there now, on top or under another.</summary>
    bool IsOpen(string id);
}

/// <summary>
/// The layers of the pad. The lowest is the page of the screen the game shows now (<see cref="Follow"/>), and over it lie the pad's own layers, such as a
/// question or a menu of a target. Only the top one takes presses and moves its focus. Which window is open is known to the interface's mode stack alone:
/// this class follows it and opens or closes none. No Godot, no clock.
/// </summary>
public sealed class PadStack : IPadLayers
{
    /// <summary>The most prompts a layer shows (docs/ui/console-interface/rules.md).</summary>
    public const int MostPrompts = 5;
    /// <summary>The prompt of the right stick (<see cref="IPadPage.StickWord"/>). It is no button, so a finger on it does nothing.</summary>
    public const string Stick = "stick";
    private const ControllerButtons Directions = ControllerButtons.DpadUp | ControllerButtons.DpadDown | ControllerButtons.DpadLeft | ControllerButtons.DpadRight;

    private static readonly PromptEntry MenuRow = PadLayer.Row(PadLayer.Menu, "Menu", ControllerButtons.Menu), PagesRow = PadLayer.Row("pages", "Pages", ControllerButtons.View);

    private readonly PadPages _pages;
    private readonly List<IPadPage> _own = [];
    private readonly Dictionary<string, PadFocus> _focus = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PadGrowth> _growth = new(StringComparer.Ordinal);
    private readonly PadActions _actions = new();
    private const ControllerButtons Aimed = ControllerButtons.A | ControllerButtons.X | ControllerButtons.Y | ControllerButtons.View;
    private (IPadPage? Page, string? Focus) _aimed;
    private readonly PadSteps _steps = new();
    private IPadPage _screen;
    private IPadPage? _question, _top;
    // What the pad held at the end of the last frame; null when that is not known.
    private PadFrame? _last;
    // The rule of two quick presses (see QuietAfterA): the seconds it still lasts, those since the last press of A that counted, what is held, and whether the last A came too early.
    private double _quiet, _sinceA = double.PositiveInfinity;
    private ControllerButtons _held;
    private bool _early;

    public PadStack(PadPages pages)
    {
        _pages = pages ?? throw new ArgumentNullException(nameof(pages));
        _screen = pages[PadLayer.World];
    }

    /// <summary>What the Menu button does on every layer that lets it through.</summary>
    public Action? Menu { get; init; }

    /// <summary>What the View button does in the world and in a round: it opens the pages. No prompt names it.</summary>
    public Action? OpenPages { get; init; }

    /// <summary>What the pad tells for some seconds beside the prompts of any layer; null when nothing.</summary>
    public Func<string?>? Notice { get; init; }

    /// <summary>The look the player chose and how its text is measured; null: the usual one.</summary>
    public Func<PadType>? Type { get; set; }

    /// <summary>Where the line of prompts is free from: the HUD stands at its left end.</summary>
    public double LineFrom { get; set; }

    /// <summary>How much higher than usual the line of prompts stands, over the strip of the HUD.</summary>
    public double LineRaise { get; set; }

    /// <summary>Where the prompts stand instead of that line (<see cref="IPadPage.LineRoom"/>); null: there.</summary>
    public PadBox? LineRoom => Top.LineRoom(PadPicture.PromptLine with { Y = PadPicture.PromptLine.Y - LineRaise });

    /// <summary>For so many seconds after an A that gave an order, or after which another layer or window came on top, a further press of A does nothing, on no layer and in no window of the
    /// original's below. A page whose A is meant to be pressed in quick succession says so (<see cref="IPadPage.Quick"/>). No option of the player changes it: Answers Wait is the talk's own time, and there the longer of the two
    /// counts for a second A.</summary>
    public const double QuietAfterA = .25;

    /// <summary>A pressed now, or held since such a press, comes too early after the last one.</summary>
    public bool RefusesA => _quiet > 0 || _early && (_held & ControllerButtons.A) != 0;

    /// <summary>The question the game asks now. It lies over every other layer until it has its answer.</summary>
    public IPadPage? Question => _question;

    public IPadPage Top => _question ?? (_own.Count > 0 ? _own[^1] : _screen);

    /// <summary>The id of the lowest layer: the screen the game shows.</summary>
    public string Screen => _screen.Layer.Id;

    /// <summary>The layers from the lowest up, as they are drawn.</summary>
    public IReadOnlyList<IPadPage> Layers => _question is null ? [_screen, .. _own] : [_screen, .. _own, _question];

    /// <summary>What a layer shows, with its text in the player's size. Everything that draws, focuses or touches asks this.</summary>
    public IReadOnlyList<PadElement> Elements(IPadPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        var elements = page.Elements();
        return Type?.Invoke() is not { Look.Text: > 1 } type ? elements : GrowthOf(page).Lay(page, elements, FocusOf(page).Current, type);
    }

    private PadGrowth GrowthOf(IPadPage page) => _growth.TryGetValue(page.Layer.Id, out var growth) ? growth : _growth[page.Layer.Id] = new();

    /// <summary>The element that has the focus on the top layer. Every layer keeps its own while others lie over it and after it closed.</summary>
    public string? Focus => FocusOf(Top).Current;

    /// <summary>The element that has the focus on one of the layers, as its page shows it now.</summary>
    public string? FocusOn(IPadPage page) { ArgumentNullException.ThrowIfNull(page); return Shown(page).Current; }

    /// <summary>A layer of the pad stops the world. A window of the game counts by itself.</summary>
    public bool StopsWorld => _screen.Layer.StopsWorld || _own.Any(page => page.Layer.StopsWorld) || _question is { Layer.StopsWorld: true };

    /// <summary>The screen on top is the original's and takes the presses itself.</summary>
    public bool LeavesInputToOriginal => Top.Layer.OriginalWindow;

    /// <summary>The values of the hero stand over the world now, also under a layer of the pad that leaves the world in view.</summary>
    public bool ShowsHud => _screen.Layer.ShowsHud && !_own.Any(page => page.Layer.CoversWorld);

    /// <summary>The pad draws the screen itself and leaves the world in view: neither is the screen under its layers one of the original's, nor does a layer cover the world. Nothing of the original's stands there.</summary>
    public bool OverWorld => !_screen.Layer.OriginalWindow && !Layers.Any(page => page.Layer.CoversWorld);

    /// <summary>The original's screen on top gets the presses except B, which the pad's own way back takes.</summary>
    public bool TakesBack => Top is PadOriginalPage { TakesBack: true };

    /// <summary>The element of a layer that had the focus when the layer was shown last. A page asks it while it is laid out, so it does not lay the page out again.</summary>
    public string? Held(string layer) => _focus.TryGetValue(layer, out var focus) ? focus.Current : null;

    /// <summary>Puts the focus of a layer on an element, at the latest when it is shown next.</summary>
    public void SetFocus(string layer, string id) { if (_focus.TryGetValue(layer, out var focus)) focus.Set(id); }

    /// <summary>What the game shows now: its screen and the question it asks over it. Another screen takes the pad's own layers of the last one away; a question
    /// leaves them, and always opens on its first focus.</summary>
    public void Follow(string screen, IPadPage? question = null)
    {
        if (Shows(screen, question)) return;
        if (_screen.Layer.Id != screen) { _own.Clear(); _screen = _pages[screen]; _growth.Remove(screen); }
        if (question is not null && !ReferenceEquals(_question, question) && question.Layer.FirstFocus is { } first) FocusOf(question).Set(first);
        if (question is not null && !ReferenceEquals(_question, question)) _growth.Remove(question.Layer.Id);
        _question = question;
        Drop();
    }

    private bool Shows(string screen, IPadPage? question) => _screen.Layer.Id == screen && ReferenceEquals(_question, question);

    /// <summary>Lays a layer of the pad over the others; the same one twice is one.</summary>
    public void Open(IPadPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (IsOpen(page.Layer.Id)) return;
        _own.Add(page);
        // A layer opens where its focus is, not where the last look at it had scrolled to.
        _growth.Remove(page.Layer.Id);
        Drop();
    }

    /// <summary>Takes a layer of the pad away, with those over it.</summary>
    public void Close(string id)
    {
        var at = _own.FindIndex(page => page.Layer.Id == id);
        if (at < 0) return;
        _own.RemoveRange(at, _own.Count - at);
        Drop();
    }

    public bool IsOpen(string id) => Layers.Any(page => page.Layer.Id == id);

    /// <summary>B: the top layer goes back by itself or is taken away.</summary>
    public void GoBack()
    {
        if (!Top.GoBack() && _question is null && _own.Count > 0) Close(_own[^1].Layer.Id);
    }

    public void SetFocus(string id) => FocusOf(Top).Set(id);

    /// <summary>
    /// One frame of the client, <paramref name="seconds"/> after the last. When the game shows another screen than before, the presses of the frame belong to the
    /// old one, whose window has had them: they start nothing on the new one.
    /// </summary>
    /// <param name="question">The question the game asks over the screen; null when it asks none.</param>
    /// <param name="changes">The pad after each change of its buttons since the last frame.</param>
    /// <param name="now">The pad now.</param>
    public void Play(string screen, IReadOnlyList<PadFrame> changes, PadFrame now, PadHoldMode holds, double seconds, IPadPage? question = null)
    {
        ArgumentNullException.ThrowIfNull(changes);
        if (!Shows(screen, question))
        {
            // What the original's window had is watched before the change it may have made.
            Watch(_last ?? now, seconds);
            foreach (var frame in changes) Watch(frame, 0);
            Watch(now, 0);
            Follow(screen, question);
            Forget();
        }
        else
        {
            // The time ran before the buttons changed, so a press is not older than its frame.
            if (_last is { } last) Step(last, holds, seconds);
            foreach (var frame in changes) Step(frame, holds, 0);
        }
        Step(now, holds, 0);
        _last = now;
    }

    /// <summary>The button on whose sign a finger lies that has to stay there (<see cref="PromptEntry.FingerHolds"/>): it counts as held.</summary>
    internal ControllerButtons Finger { get => _finger; set => (_finger, _fingerSeen, _tapped) = (value, false, ControllerButtons.None); }
    private ControllerButtons _finger, _tapped;
    private bool _fingerSeen;

    /// <summary>The finger is lifted where it lay. One that came and went between two frames is still one press.</summary>
    internal void LiftFinger() { var tapped = _fingerSeen ? ControllerButtons.None : _finger; Finger = ControllerButtons.None; _tapped = tapped; }

    /// <summary>Only the held action of the button can act now, and a finger on its sign has to hold it too.</summary>
    internal bool FingerHolds(ControllerButtons button, PadHoldMode holds) =>
        button != ControllerButtons.None && Acting(Top, Shown(Top).Current, holds).Any(entry => entry.Row.Button == button && entry is { Taps: false, Row.FingerHolds: true });

    /// <summary>One state of the pad in hand, <paramref name="seconds"/> after the last. A press acts once, on the layer that was on top when it began.</summary>
    public void Step(PadFrame frame, PadHoldMode holds, double seconds)
    {
        if ((_finger | _tapped) is var touched and not ControllerButtons.None) frame = frame with { Buttons = frame.Buttons | touched };
        (_fingerSeen, _tapped) = (true, ControllerButtons.None);
        Watch(frame, seconds);
        // It may take itself away, and what lies under it then has the frame.
        Top.Watch(frame, seconds);
        var page = Top;
        var focus = Shown(page);
        var rows = Acting(page, focus.Current, holds);
        // The rows of View and Menu come last, so a layer may use the buttons itself; one with nothing but a held action leaves them their press, which then waits for the release.
        var pressed = rows.ToList();
        if (OpenPages is not null && page.Layer.Id is PadLayer.World or PadPages.Turn) Shared(pressed, PagesRow);
        if (Menu is not null && page.Layer.MenuActs) Shared(pressed, MenuRow);
        // These buttons act on what has the focus: once it is elsewhere, what was held on the thing before is off.
        if (_aimed != (page, focus.Current)) { _aimed = (page, focus.Current); _actions.Miss(pressed.Select(entry => entry.Row).Where(row => (row.Button & Aimed) != 0)); }
        _actions.Update(pressed.Select(entry => entry.Row), frame, holds, seconds);
        _steps.See(frame);
        var started = from entry in rows from id in new[] { entry.Taps ? entry.Row.Id : null, entry.Row.HeldId } where id is not null && _actions.Started(id) select (id, entry.Row);
        foreach (var (action, row) in started.ToArray())
        {
            var a = row.Button == ControllerButtons.A;
            // A hold is meant, however early it began.
            if (a && _early && action == row.Id) continue;
            if (!a) _sinceA = double.PositiveInfinity;
            else if (!page.Quick(action, focus.Current)) _quiet = QuietAfterA;
            if (action == PadLayer.Back) GoBack();
            else page.Do(action, focus.Current);
            if (!ReferenceEquals(page, Top)) return;
        }
        if (_actions.Started(PadLayer.Menu)) { Menu?.Invoke(); return; }
        if (_actions.Started(PagesRow.Id)) { OpenPages?.Invoke(); return; }
        GrowthOf(page).Stick(frame.RightStick.Y, seconds);
        if (!page.Layer.StickMovesFocus) page.Stick(frame.LeftStick, seconds);
        var own = page.Layer.Rows.Entries.Aggregate(ControllerButtons.None, (all, row) => all | row.Button);
        if (_steps.Update(frame, Directions & ~own, page.Layer.StickMovesFocus, seconds, out var again) is var step and not PadDirection.None)
        {
            GrowthOf(page).ToFocus();
            if (!page.Move(step, again)) focus.Move(step, again);
        }
        Shown(page);
    }

    private static void Shared(List<(PromptEntry Row, bool Taps)> rows, PromptEntry row)
    {
        var at = rows.FindIndex(entry => entry.Row.SameInput(row));
        if (at < 0) rows.Add((row, true));
        else if (!rows[at].Taps) rows[at] = (row with { HeldId = rows[at].Row.HeldId, HeldText = rows[at].Row.HeldText, HeldAfter = rows[at].Row.HeldAfter }, true);
    }

    // The time of a hold on View or Menu runs on their own row.
    private double HeldOn(PromptEntry row) => Math.Max(_actions.HeldProgress(row.Id), row.Button switch { ControllerButtons.View => _actions.HeldProgress(PagesRow.Id), ControllerButtons.Menu => _actions.HeldProgress(MenuRow.Id), _ => 0 });

    /// <summary>A finger on the sign of a button: what the button does pressed and let go. Where only its held action can act, the finger gives that; nothing has to be held.</summary>
    /// <param name="again">The finger was in the same place a moment ago, so neither an order on A nor a second way back is meant (<see cref="PadTouch"/>).</param>
    /// <returns>Something was done.</returns>
    public bool Touch(ControllerButtons button, PromptTrigger trigger, PadHoldMode holds, bool again = false)
    {
        var page = Top;
        var focus = Shown(page).Current;
        foreach (var (row, taps) in Acting(page, focus, holds))
        {
            if (row.Button != button || row.Trigger != trigger) continue;
            // The finger held it down, or was lifted too early.
            if (!taps && row.FingerHolds) return false;
            var action = taps ? row.Id : row.HeldId!;
            // Many layers have the sign of B in the same place: a double tap leads back once.
            if (again && (action == PadLayer.Back || button == ControllerButtons.A && !page.Quick(action, focus))) return false;
            if (action == PadLayer.Back) GoBack(); else page.Do(action, focus);
            return true;
        }
        var step = button switch
        {
            ControllerButtons.DpadUp => PadDirection.Up, ControllerButtons.DpadDown => PadDirection.Down, ControllerButtons.DpadLeft => PadDirection.Left, ControllerButtons.DpadRight => PadDirection.Right, _ => PadDirection.None,
        };
        if (step != PadDirection.None) GrowthOf(page).ToFocus();
        return step != PadDirection.None && (page.Move(step, false) || FocusOf(page).Move(step));
    }

    /// <summary>A finger on an element with an action of its own (<see cref="PadTap.Action"/>).</summary>
    public bool Touch(string action, string element)
    {
        var page = Top;
        Shown(page);
        if (action == PadGrowth.More) return GrowthOf(page).Turn();
        if (!page.Can(action, element)) return false;
        page.Do(action, element);
        return true;
    }

    public double Filled(string row) => _actions.HeldProgress(row);

    /// <summary>A row that lasts while its button is held is on.</summary>
    public bool Active(string action) => _actions.Active(action);

    /// <summary>What was pressed until now starts nothing any more; the layers and their focus stay. For another device in hand.</summary>
    public void Changed() { Forget(); (_quiet, _sinceA, _held, _early) = (0, double.PositiveInfinity, ControllerButtons.None, false); }

    private void Forget() { _actions.Reset(); _steps.Reset(); _last = null; }

    private void Watch(PadFrame frame, double seconds)
    {
        _quiet = _quiet > seconds + 1e-9 ? _quiet - seconds : 0;
        _sinceA += seconds;
        var pressed = frame.Buttons & ~_held;
        _held = frame.Buttons;
        if ((pressed & ControllerButtons.A) != 0) { _early = _quiet > 0; if (!_early) _sinceA = 0; }
        else if (pressed != ControllerButtons.None) _sinceA = double.PositiveInfinity;
    }

    // The same for another layer, where the next press counts at once unless its page waits.
    private void Drop()
    {
        _actions.Drop(); _steps.Drop();
        if (ReferenceEquals(_top, Top)) return;
        _top = Top;
        // An A made it, perhaps in a window of the original's, which is seen some frames later.
        if (_sinceA < QuietAfterA) _quiet = QuietAfterA;
        _top.OnTop();
    }

    /// <summary>The prompts of the top layer, from the rows its buttons act by.</summary>
    public IReadOnlyList<PadPrompt> Prompts(GlyphFamily family, PadHoldMode holds = PadHoldMode.Hold)
    {
        var page = Top;
        var focus = Shown(page).Current;
        PadPrompt[] stick = page.StickWord is { } word ? [new(Stick, "RS", word)] : [];
        return [.. stick, .. Acting(page, focus, holds).Where(entry => !entry.Row.Quiet && !page.Layer.Unnamed.Contains(entry.Row.Id)).OrderBy(entry => Order(entry.Row)).Where((entry, at) => entry.Row.Leads || at < MostPrompts - stick.Length + page.Layer.Rows.Entries.Count(row => row.Leads))
            .Select(entry => entry.Row.HeldToggles && holds == PadHoldMode.Toggle ? new PadPrompt(entry.Row.Id, PromptStrip.PadInputLabel(family, entry.Row), entry.Row.HeldText!, Held: _actions.HeldProgress(entry.Row.Id))
                : new PadPrompt(entry.Row.Id, PromptStrip.PadInputLabel(family, entry.Row), entry.Taps ? page.Word(entry.Row, focus) : string.Empty,
                entry.Row.HeldId is null ? null : entry.Row.HeldText, HeldOn(entry.Row), entry.Row.Hold && holds == PadHoldMode.Hold))];
    }

    // Always the same order: A, X, Y, B, then the others as the layer names them.
    private static int Order(PromptEntry row) => row.Leads ? -1 : row.Button switch
    {
        ControllerButtons.A => 0, ControllerButtons.X => 1, ControllerButtons.Y => 2, ControllerButtons.B => 3, _ => 4
    };

    // The rows that can act now, one for each button. Taps is false when only the held action can. A row whose held action cannot act, or need not be held
    // (Toggle), is a plain one, which acts at the press; one with nothing but its held action lends that to the next plain row on the button.
    internal static List<(PromptEntry Row, bool Taps)> Acting(IPadPage page, string? focus, PadHoldMode holds)
    {
        var acting = new List<(PromptEntry Row, bool Taps)>();
        foreach (var row in page.Layer.Rows.Entries)
        {
            var held = (holds == PadHoldMode.Hold || row.HeldToggles) && row.HeldId is { } id && page.Can(id, focus);
            var taps = page.Can(row.Id, focus);
            if (!taps && !held) continue;
            var at = acting.FindIndex(entry => entry.Row.SameInput(row));
            if (at < 0) acting.Add((held ? row : row with { HeldId = null, HeldText = null }, taps));
            else if (!acting[at].Taps && taps && !row.Hold) acting[at] = (row with { HeldId = acting[at].Row.HeldId, HeldText = acting[at].Row.HeldText, HeldAfter = acting[at].Row.HeldAfter }, true);
        }
        return acting;
    }

    private PadFocus Shown(IPadPage page) { var focus = FocusOf(page); focus.Show(Elements(page)); return focus; }

    private PadFocus FocusOf(IPadPage page) => _focus.TryGetValue(page.Layer.Id, out var focus) ? focus : _focus[page.Layer.Id] = new(page.Layer.FirstFocus);
}
