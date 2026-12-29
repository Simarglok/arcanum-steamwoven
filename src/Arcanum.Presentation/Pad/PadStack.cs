using Arcanum.Input;

namespace Arcanum.Presentation.Pad;

/// <summary>One prompt: the sign of its button, its word, and for a row with a held action that word and how far the hold is, 0 to 1.</summary>
/// <param name="Lasts">The action lasts while the button is held.</param>
public sealed record PadPrompt(string Id, string Sign, string Text, string? HeldText = null, double Held = 0, bool Lasts = false);

/// <summary>
/// The layers of the pad. The lowest is the page of the screen the game shows now (<see cref="Follow"/>), and over it lie the pad's own layers, such as a
/// question or a menu of a target. Only the top one takes presses and moves its focus. Which window is open is known to the interface's mode stack alone:
/// this class follows it and opens or closes none. No Godot, no clock.
/// </summary>
public sealed class PadStack
{
    /// <summary>The most prompts a layer shows (docs/ui/console-interface/rules.md).</summary>
    public const int MostPrompts = 5;
    private const ControllerButtons Directions = ControllerButtons.DpadUp | ControllerButtons.DpadDown | ControllerButtons.DpadLeft | ControllerButtons.DpadRight;

    private readonly PadPages _pages;
    private readonly List<IPadPage> _own = [];
    private readonly Dictionary<string, PadFocus> _focus = new(StringComparer.Ordinal);
    private readonly PadActions _actions = new();
    private readonly PadSteps _steps = new();
    private IPadPage _screen;

    public PadStack(PadPages pages)
    {
        _pages = pages ?? throw new ArgumentNullException(nameof(pages));
        _screen = pages[PadLayer.World];
    }

    public IPadPage Top => _own.Count > 0 ? _own[^1] : _screen;

    /// <summary>The layers from the lowest up, as they are drawn.</summary>
    public IReadOnlyList<IPadPage> Layers => [_screen, .. _own];

    /// <summary>The element that has the focus on the top layer. Every layer keeps its own while others lie over it and after it closed.</summary>
    public string? Focus => FocusOf(Top).Current;

    /// <summary>A layer of the pad stops the world. A window of the game counts by itself.</summary>
    public bool StopsWorld => _screen.Layer.StopsWorld || _own.Any(page => page.Layer.StopsWorld);

    /// <summary>The screen on top is the original's and takes the presses itself.</summary>
    public bool LeavesInputToOriginal => Top.Layer.OriginalWindow;

    /// <summary>The original's screen on top gets the presses except B, which the pad's own way back takes.</summary>
    public bool TakesBack => Top is PadOriginalPage { TakesBack: true };

    /// <summary>The screen the game shows now. Another one takes the pad's own layers of the last one away.</summary>
    public void Follow(string screen)
    {
        if (_screen.Layer.Id == screen) return;
        _own.Clear();
        _screen = _pages[screen];
        Drop();
    }

    /// <summary>Lays a layer of the pad over the others; the same one twice is one.</summary>
    public void Open(IPadPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (Layers.Any(open => open.Layer.Id == page.Layer.Id)) return;
        _own.Add(page);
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

    /// <summary>B: the top layer goes back by itself or is taken away.</summary>
    public void GoBack()
    {
        if (!Top.GoBack() && _own.Count > 0) Close(_own[^1].Layer.Id);
    }

    public void SetFocus(string id) => FocusOf(Top).Set(id);

    /// <summary>One frame of the pad in hand, <paramref name="seconds"/> after the last. A press acts once, on the layer that was on top when it began.</summary>
    public void Step(PadFrame frame, PadHoldMode holds, double seconds)
    {
        var page = Top;
        var focus = Shown(page);
        var rows = Acting(page, focus.Current);
        _actions.Update(rows, frame, holds, seconds);
        foreach (var action in rows.SelectMany(row => new[] { row.Id, row.HeldId }).OfType<string>().Where(_actions.Started).ToArray())
        {
            if (action == PadLayer.Back) GoBack();
            else page.Do(action, focus.Current);
            if (!ReferenceEquals(page, Top)) return;
        }
        var own = page.Layer.Rows.Entries.Aggregate(ControllerButtons.None, (all, row) => all | row.Button);
        if (_steps.Update(frame, Directions & ~own, page.Layer.StickMovesFocus, seconds, out var again) is var step and not PadDirection.None) focus.Move(step, again);
        Shown(page);
    }

    /// <summary>A row that lasts while its button is held is on.</summary>
    public bool Active(string action) => _actions.Active(action);

    /// <summary>What was pressed until now starts nothing any more; the layers and their focus stay. For another device in hand.</summary>
    public void Changed() { _actions.Reset(); _steps.Reset(); }

    // The same for another layer, where the next press counts at once.
    private void Drop() { _actions.Drop(); _steps.Drop(); }

    /// <summary>The prompts of the top layer, from the rows its buttons act by.</summary>
    public IReadOnlyList<PadPrompt> Prompts(GlyphFamily family, PadHoldMode holds = PadHoldMode.Hold)
    {
        var page = Top;
        var focus = Shown(page).Current;
        var taken = new List<PromptEntry>();
        foreach (var row in Acting(page, focus)) if (!taken.Any(row.SameInput)) taken.Add(row);
        return taken.OrderBy(Order).Take(MostPrompts)
            .Select(row => new PadPrompt(row.Id, PromptStrip.PadInputLabel(family, row), page.Word(row, focus),
                row.HeldId is null || holds == PadHoldMode.Toggle ? null : row.HeldText, _actions.HeldProgress(row.Id), row.Hold && holds == PadHoldMode.Hold)).ToArray();
    }

    // Always the same order: A, X, Y, B, then the others as the layer names them.
    private static int Order(PromptEntry row) => row.Button switch
    {
        ControllerButtons.A => 0, ControllerButtons.X => 1, ControllerButtons.Y => 2, ControllerButtons.B => 3, _ => 4
    };

    // The rows that can act now; a held action that cannot leaves its row a plain one, which acts at the press.
    private static PromptEntry[] Acting(IPadPage page, string? focus) => page.Layer.Rows.Entries
        .Select(row => row.HeldId is { } held && !page.Can(held, focus) ? row with { HeldId = null, HeldText = null } : row)
        .Where(row => row.HeldId is not null || page.Can(row.Id, focus)).ToArray();

    private PadFocus Shown(IPadPage page) { var focus = FocusOf(page); focus.Show(page.Elements()); return focus; }

    private PadFocus FocusOf(IPadPage page) => _focus.TryGetValue(page.Layer.Id, out var focus) ? focus : _focus[page.Layer.Id] = new(page.Layer.FirstFocus);
}
