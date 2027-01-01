using Arcanum.Input;

namespace Arcanum.Presentation.Pad;

/// <summary>
/// A finger on the pad's interface. It finds what lies under it among the prompts, the elements of the top layer and those that stand beside it, all in the places they are drawn, and does what the pad would: an element
/// takes the focus and A, a sign is its button, and a place where nothing stands is the page's own (<see cref="IPadPage.Touch"/>). Nothing happens before the finger is lifted, except on a sign it has to hold (<see cref="PromptEntry.FingerHolds"/>), and one that slid off, a second one beside it, or a
/// layer that came meanwhile takes the touch back. No Godot, no clock.
/// </summary>
/// <param name="beside">What stands on the screen besides the top layer, such as the HUD over the world.</param>
public sealed class PadTouch(PadStack layers, PadMeasure measure, Func<IReadOnlyList<PadElement>>? beside = null)
{
    /// <summary>The least a target measures for a finger on each side, in units of 1920 × 1080; what is drawn smaller is taken as larger (docs/ui/console-interface/rules.md, Touch).</summary>
    public const double Least = 48;

    // What a finger is on: a tap that is known, or neither for a place nothing takes. Text: what stood there, so that a word which changed under the finger is not pressed.
    private sealed record Spot(PadTap? Tap, PadBox Box, string Id, string Text)
    {
        public bool Covered { get; init; }
    }

    private readonly record struct Touched(IPadPage Page, Spot Spot, double X, double Y, bool Again)
    {
        /// <summary>The window of the page the finger came down on.</summary>
        public object? Window { get; init; }

        /// <summary>The act a moment ago was on another page, or another window of it: this finger is the end of its double tap.</summary>
        public bool Elsewhere { get; init; }
    }

    private readonly HashSet<int> _down = [];
    private readonly Queue<Touched> _lifted = new();
    private (int Finger, Touched Touch)? _held;
    // The element that got the focus in the last frame and gets A in this one: a page follows its focus with the frame, and the player sees what he chose.
    private (IPadPage Page, string Id, Touched Touch)? _next;
    private (IPadPage Page, object? Window, double X, double Y, double At)? _last;
    private double _now;

    /// <summary>The original's picture stands in the place of the page on top, and a finger beside the prompts is a click there.</summary>
    public static bool OnOriginal(IPadPage page) { ArgumentNullException.ThrowIfNull(page); return page.Layer.OriginalWindow || page.Layer.Id is PadPages.Menu or PadPages.Saves; }

    /// <summary>A finger came down on a place, in units of 1920 × 1080.</summary>
    public void Down(int finger, double x, double y, GlyphFamily family, PadHoldMode holds, double now)
    {
        _down.Add(finger);
        // Two fingers mean nothing here, neither the first nor the second.
        if (_down.Count > 1) { LetGo(); return; }
        var again = _last is { } last && now - last.At < PadStack.QuietAfterA && Math.Abs(x - last.X) < Least && Math.Abs(y - last.Y) < Least;
        var window = layers.Top.Window;
        _held = (finger, new(layers.Top, Find(x, y, family, holds), x, y, again) { Window = window, Elsewhere = again && !(ReferenceEquals(_last!.Value.Page, layers.Top) && Equals(_last.Value.Window, window)) });
        if (_held.Value.Touch.Spot.Tap is { Element: null, Action: null } sign && layers.FingerHolds(sign.Button, holds)) layers.Finger = sign.Button;
    }

    public void Move(int finger, double x, double y)
    {
        if (_held is { } held && held.Finger == finger && !Holds(held.Touch.Spot.Box, x, y)) LetGo();
    }

    /// <summary>The finger is lifted. What it touched is done with the next <see cref="Play"/>.</summary>
    /// <param name="cancelled">The system took the finger away.</param>
    public void Up(int finger, double x, double y, bool cancelled = false)
    {
        Move(finger, x, y);
        _down.Remove(finger);
        if (_held is not { } held || held.Finger != finger) return;
        if (cancelled) LetGo(); else { _held = null; layers.LiftFinger(); }
        if (!cancelled) _lifted.Enqueue(held.Touch with { X = x, Y = y });
    }

    private void LetGo() => (_held, layers.Finger) = (null, ControllerButtons.None);

    /// <summary>Nothing touched until now is done any more.</summary>
    public void Forget() { LetGo(); _down.Clear(); _lifted.Clear(); (_next, _last) = (null, null); }

    /// <summary>Once a frame, after the pad: does what the lifted fingers touched, on the layer they touched it on.</summary>
    /// <param name="click">A click on the original's picture under a page that has none of its own.</param>
    public void Play(GlyphFamily family, PadHoldMode holds, double now, Action<double, double>? click = null)
    {
        _now = now;
        if (_next is { } next)
        {
            _next = null;
            if (ReferenceEquals(next.Page, layers.Top) && layers.Focus == next.Id && layers.Touch(ControllerButtons.A, PromptTrigger.None, holds, next.Touch.Again)) Acted(next.Touch);
        }
        while (_next is null && _lifted.TryDequeue(out var touch))
        {
            if (!ReferenceEquals(touch.Page, layers.Top)) continue;
            var spot = touch.Spot;
            if (spot.Tap is null)
            {
                if (spot.Covered) continue;
                if (OnOriginal(touch.Page))
                {
                    // Quick clicks in one window all count, as on the arrows of an option.
                    if (touch.Elsewhere) continue;
                    click?.Invoke(touch.X, touch.Y);
                    Acted(touch);
                }
                else if (!touch.Again && touch.Page.Touch(touch.X, touch.Y) == PadTouched.Did) Acted(touch);
                continue;
            }
            // Its place may have changed, but it must be there still and say the same.
            if (!Spots(family, holds).Any(now => now.Id == spot.Id && now.Text == spot.Text && now.Tap == spot.Tap)) continue;
            Do(touch, spot.Tap, holds);
        }
    }

    private void Do(Touched touch, PadTap tap, PadHoldMode holds)
    {
        if (tap.Element is { } element)
        {
            layers.SetFocus(element);
            _next = (touch.Page, element, touch);
            return;
        }
        if (tap.Action is { } action)
        {
            if (layers.Touch(action, touch.Spot.Id)) Acted(touch);
            return;
        }
        for (var i = 0; i < tap.Times && ReferenceEquals(layers.Top, touch.Page); i++)
            if (layers.Touch(tap.Button, tap.Trigger, holds, touch.Again)) Acted(touch);
    }

    private void Acted(Touched touch) => _last = (touch.Page, touch.Window, touch.X, touch.Y, _now);

    private static bool Holds(PadBox box, double x, double y) => x >= box.X && x < box.Right && y >= box.Y && y < box.Bottom;

    private static PadBox Finger(PadBox box)
    {
        var (width, height) = (Math.Max(Least, box.Width), Math.Max(Least, box.Height));
        return new(box.CentreX - width / 2, box.CentreY - height / 2, width, height);
    }

    // What is drawn at the place comes first, then the nearest of what a finger may take for it.
    private Spot Find(double x, double y, GlyphFamily family, PadHoldMode holds)
    {
        Spot? over = null, near = null;
        foreach (var spot in Spots(family, holds))
        {
            // The last one is drawn over the others.
            if (Holds(spot.Box, x, y)) { if (spot.Tap is not null || over?.Tap is null) over = spot; }
            else if (spot.Tap is not null && Holds(Finger(spot.Box), x, y) && (near is null || Away(spot.Box) < Away(near.Box))) near = spot;
        }
        var found = over?.Tap is not null ? over : near ?? over;
        return found is null ? new(null, Finger(new(x, y, 0, 0)), string.Empty, string.Empty) : found with { Box = Finger(found.Box) };

        double Away(PadBox box) => Math.Max(Math.Max(box.X - x, x - box.Right), Math.Max(box.Y - y, y - box.Bottom));
    }

    private IEnumerable<Spot> Spots(GlyphFamily family, PadHoldMode holds)
    {
        var page = layers.Top;
        if (page.Layer.OriginalWindow) yield break;
        foreach (var element in beside?.Invoke() ?? []) if (Of(element, false) is { } spot) yield return spot;
        var elements = layers.Elements(page);
        // The focus settles by what is shown, so the prompts are those of the picture.
        foreach (var element in elements) if (!element.Hidden && Of(element, element.TakesFocus) is { } spot) yield return spot;
        foreach (var (prompt, box, words) in PadPicture.Pills(layers.Prompts(family, holds), measure, layers.Type?.Invoke().Look, layers.LineFrom, layers.LineRaise))
            if (page.Layer.Rows.Entries.FirstOrDefault(row => row.Id == prompt.Id) is { } row) yield return new(new(Button: row.Button, Trigger: row.Trigger), box, "prompt " + prompt.Id, words);
    }

    private static Spot? Of(PadElement element, bool takesFocus)
    {
        var tap = element.Tap ?? (takesFocus ? new(element.Id) : element.Button != ControllerButtons.None || element.Trigger != PromptTrigger.None ? new(Button: element.Button, Trigger: element.Trigger) : null);
        // A mark on the ground or on the map covers nothing: the finger means the place under it.
        if (tap is null && element.Kind is PadElementKind.Ring or PadElementKind.Ground or PadElementKind.Reach or PadElementKind.Land or PadElementKind.Line or PadElementKind.Spot or PadElementKind.Cursor) return null;
        return new(tap, element.Box, element.Id, element.Text) { Covered = tap is null };
    }
}
