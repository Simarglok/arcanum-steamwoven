using Arcanum.Input;
using Arcanum.Session;
using Arcanum.Simulation.Hotkeys;

namespace Arcanum.Presentation.Pad;

/// <summary>What <see cref="PadPutPage"/> asks of the game and orders it.</summary>
public interface IPadPutPort : IPadLookPort
{
    /// <summary>The ten slots, as the world shows them.</summary>
    IReadOnlyList<PadSlot> Slots { get; }
    GlyphFamily Family { get; }
    string NameOf(HotkeyEntry entry);
    /// <summary>The slot the very same entry lies on; null when none.</summary>
    int? PlaceOf(HotkeyEntry entry);
    /// <summary>Why the game would refuse the entry on this slot.</summary>
    HotkeyRefusal Refusal(int place, HotkeyEntry entry);
    /// <summary>In the turn of another nothing is dragged to the bar but a thing of the bag, and nothing off it.</summary>
    /// <param name="entry">What would be laid on it; null: a slot is emptied.</param>
    bool Locked(HotkeyEntry? entry);
    /// <summary>Lays the entry on the slot. One that lies on another slot changes places with what is here.</summary>
    /// <returns>False when the game refused it.</returns>
    bool Put(int place, HotkeyEntry entry);
    /// <summary>Empties the slot; its thing goes back into the bag.</summary>
    bool Clear(int place);
    void Tell(string text);
    /// <summary>What is equal as long as the answers above are the same; null: they may change at any time.</summary>
    object? State => null;
}

/// <summary>
/// Puts a spell, a thing or a skill on one of the ten buttons: the slots as they lie under the thumb, the four near ones at the left, those with LT at the right. A lays it on the place in focus, or
/// the button itself is pressed, with LT held or tapped for the other six. The right stick pushed in empties the place in focus.
/// </summary>
public sealed class PadPutPage(IPadPutPort port, Func<IPadLayers> layers, Func<PadHoldMode> holds) : IPadPage
{
    public const string Id = "put on a button", Put = "put", Empty = "empty", Six = "six more", Title = "Put on a button";

    private const double Top = 250, Height = 520, HalfWidth = 840, SlotWidth = 276, SlotHeight = 96, SlotsTop = Top + 206, Text = 22, Head = 26;

    private double Left => Math.Max(64, port.Look.Side);
    // The two halves need all of the width beside the margin of a television.
    private double Side => port.Look.Television ? 8 : 24;
    private double Width => PadPicture.Width - 2 * Left;
    private double FarLeft => Left + Width - Side - HalfWidth;

    private static readonly PadSlotWhy Worn = new("take it off first", "What you wear cannot lie on a button. Take it off first."), Money = new("not possible", "Gold and ammunition cannot lie on a button."),
        Gone = new("not possible", "You do not have it."), Turn = new("not your turn", "Another one has the turn."), NoSlots = new("not possible", "There are no buttons to put it on here.");

    private HotkeyEntry _entry = HotkeyEntry.Empty;
    // The place that has the focus at the start, until the layer has it.
    private string? _begin;
    // The other six are meant; LT is down since it brought them, for how long, and whether a slot was used meanwhile.
    private bool _far, _down;
    private double _held;
    // The button that opened it is a slot too, and its quick presses are one: the seconds since it opened or since such a press that came too early.
    private ControllerButtons _opener;
    private double _open;

    public PadLayer Layer { get; } = new(Id,
    [
        PadLayer.Row(Put, "Put it here", ControllerButtons.A), PadLayer.Row(PadLayer.Back, "Back", ControllerButtons.B),
        .. PadSlots.Rows(0, PadSlots.All), PadLayer.Row(Six, "Six more", PromptTrigger.Left), PadLayer.Row(Empty, "Empty it", ControllerButtons.R3),
    ]) { StopsWorld = true };

    /// <summary>Why the entry can lie on no slot now; null when it can.</summary>
    public PadSlotWhy? Refusal(HotkeyEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (port.Slots.Count == 0) return NoSlots;
        if (port.Locked(entry)) return Turn;
        if (Enumerable.Range(0, PadSlots.All).Any(place => port.Refusal(place, entry) == HotkeyRefusal.None)) return null;
        return port.Refusal(0, entry) switch { HotkeyRefusal.Worn => Worn, HotkeyRefusal.GoldOrAmmunition => Money, HotkeyRefusal.NoHero => NoSlots, _ => Gone };
    }

    /// <summary>The slot an entry lies on; null when on none.</summary>
    public int? PlaceOf(HotkeyEntry entry) => port.PlaceOf(entry) is { } place && place < Math.Min(PadSlots.All, port.Slots.Count) ? place : null;

    /// <summary>An entry that lies on a button can be taken off it now.</summary>
    public bool Frees(HotkeyEntry entry) => PlaceOf(entry) is not null && !port.Locked(null);

    /// <summary>Takes an entry off its button.</summary>
    public void Free(HotkeyEntry entry)
    {
        if (!Frees(entry) || PlaceOf(entry) is not { } place) return;
        var name = port.NameOf(entry);
        port.Tell(port.Clear(place) ? $"{name} is off {PadSlots.NameOf(place, port.Family)}." : "Not possible now.");
    }

    /// <summary>The name of the button an entry lies on; null when on none.</summary>
    public string? ButtonOf(HotkeyEntry entry) => PlaceOf(entry) is { } place ? PadSlots.NameOf(place, port.Family) : null;

    /// <summary>Asks for the button of a spell, a thing or a skill, over the page that is open. What can lie on none is told instead.</summary>
    /// <param name="by">The button of the page that opens it.</param>
    public void Open(HotkeyEntry entry, ControllerButtons by = ControllerButtons.Y)
    {
        if (Refusal(entry) is { } why) { port.Tell(why.Told); return; }
        (_entry, _far, _down, _opener, _open) = (entry, false, false, by, 0);
        // Where it lies, else the one place the game leaves to its kind, else the first empty one.
        var empty = Enumerable.Range(0, PadSlots.All).Where(place => port.Slots[place].Empty).Select(place => (int?)place).FirstOrDefault();
        _begin = PadSlots.IdOf(port.PlaceOf(entry) ?? KindAt() ?? empty ?? 0);
        layers().Open(this);
    }

    private readonly Dictionary<string, int?> _kinds = new(StringComparer.Ordinal);
    private object? _kindsOf;

    /// <summary>The slot a thing of the same kind as this one of the bag lies on; null when none.</summary>
    public int? KindOn(string item)
    {
        if (port.Slots.Count == 0) return null;
        if (port.State is not { } state) return Find();
        if (!state.Equals(_kindsOf)) { _kindsOf = state; _kinds.Clear(); }
        if (!_kinds.TryGetValue(item, out var place)) _kinds[item] = place = Find();
        return place;

        int? Find()
        {
            var entry = HotkeyEntry.ForItem(item);
            // Every slot but that one refuses it.
            return port.Refusal(0, entry) != HotkeyRefusal.KindOnAnotherSlot && port.Refusal(1, entry) != HotkeyRefusal.KindOnAnotherSlot ? null
                : Enumerable.Range(0, PadSlots.All).Where(slot => port.Refusal(slot, entry) == HotkeyRefusal.None).Select(slot => (int?)slot).FirstOrDefault();
        }
    }

    /// <summary>Takes what lies on a slot off it, and tells it.</summary>
    public void Free(int place)
    {
        var name = port.Slots[place].Name;
        port.Tell(!port.Locked(null) && port.Clear(place) ? $"{name} is off {PadSlots.NameOf(place, port.Family)}." : "Not possible now.");
    }

    // The slot with another thing of the same kind: the only one the game would take this one on.
    private int? KindAt() => Enumerable.Range(0, PadSlots.All).Where(place => port.Refusal(place, _entry) == HotkeyRefusal.None).ToArray() is [var only] ? only : null;

    public IReadOnlyList<PadElement> Elements()
    {
        // The thing went away meanwhile.
        if (port.Slots.Count == 0 || Refusal(_entry) is not null) { layers().Close(Id); return []; }
        if (_begin is { } begin) { if (layers().Held(Id) == begin) _begin = null; else layers().SetFocus(Id, begin); }
        var lies = port.PlaceOf(_entry);
        var note = lies is { } at ? $"It lies on {PadSlots.NameOf(at, port.Family)} now and changes places with what lies on the button you choose."
            : KindAt() is { } kind ? $"One of its kind lies on {PadSlots.NameOf(kind, port.Family)} already, and a kind has one button only."
            : _entry.Kind == HotkeyKind.Item ? "The thing leaves the bag for its button. What lay there comes back into the bag." : "What lay there makes room for it.";
        return
        [
            new("box", PadElementKind.Panel, new(Left, Top, Width, Height)),
            new("title", PadElementKind.Title, new(Left + Side, Top + 20, Width - 2 * Side, 56), $"{Title}: {port.NameOf(_entry)}", 34) { Centred = true },
            new("note", PadElementKind.Label, new(Left + Side, Top + 82, Width - 2 * Side, 40), note, 24) { Centred = true },
            new("near", PadElementKind.Label, new(Left + Side, SlotsTop - 62, HalfWidth, 48), "Straight on the button", Head) { Marked = !_far, Ink = _far ? PadPicture.Dim : null },
            new("far", PadElementKind.Label, new(FarLeft, SlotsTop - 62, HalfWidth, 48), !_far ? "and one of these" : _down && holds() == PadHoldMode.Hold ? "held: one of these" : "one of these now", Head) { Trigger = PromptTrigger.Left, Marked = _far, Ink = _far ? null : PadPicture.Dim },
            .. Enumerable.Range(0, PadSlots.All).Select(place => Slot(place, place == lies)),
        ];
    }

    private PadElement Slot(int place, bool lies)
    {
        var (at, slot) = (PadSlots.ThumbOf(place), port.Slots[place]);
        return new(PadSlots.IdOf(place), PadElementKind.Entry, new((place < PadSlots.Near ? Left + Side : FarLeft) + at.X, SlotsTop + at.Y, SlotWidth, SlotHeight), slot.Empty ? $"Empty\nslot {place + 1}" : $"{slot.Name}\n{slot.Note}", Text)
            { Button = at.Button, Trigger = at.Trigger, Marked = lies, Picture = slot.Picture, SignOnPicture = true };
    }

    public void Watch(PadFrame frame, double seconds)
    {
        _open += seconds;
        if (!_down) return;
        if (frame.LeftTrigger >= PadActions.TriggerRelease) { _held += seconds; return; }
        _down = false;
        if (holds() == PadHoldMode.Hold && _held >= PadSlotsPage.Tap) _far = false;
    }

    public bool Can(string action, string? focus) => action switch
    {
        Six => true,
        Put or PadLayer.Back => !_far,
        Empty => !_far && Filled(focus) is not null && !port.Locked(null),
        _ => PadSlots.PlaceOf(action) is { } place && place >= PadSlots.Near == _far,
    };

    private int? Filled(string? focus) => focus is not null && PadSlots.PlaceOf(focus) is { } place && place < port.Slots.Count && !port.Slots[place].Empty ? place : null;

    public string Word(PromptEntry row, string? focus) => row.Id switch
    {
        Put when focus is not null && PadSlots.PlaceOf(focus) is { } place && place == port.PlaceOf(_entry) => "Leave it here", Six when _far => "Back to the four", _ => row.Text
    };

    public bool Move(PadDirection direction, bool again) { _begin = null; return false; }

    public void Do(string action, string? focus)
    {
        switch (action)
        {
            case Six: (_far, _down, _held) = (!_far, !_far, 0); break;
            case Empty when Filled(focus) is { } place: Free(place); break;
            case Put when focus is not null && PadSlots.PlaceOf(focus) is { } place: Lay(place); break;
            default:
                if (PadSlots.PlaceOf(action) is not { } pressed) break;
                if (_open < PadStack.QuietAfterA - 1e-9 && PadSlots.ThumbOf(pressed).Button == _opener) _open = 0; else Lay(pressed);
                break;
        }
    }

    // A refusal leaves the choice of a button open.
    private void Lay(int place)
    {
        var (name, button) = (port.NameOf(_entry), PadSlots.NameOf(place, port.Family));
        if (port.Refusal(place, _entry) == HotkeyRefusal.KindOnAnotherSlot && KindAt() is { } kind)
        {
            port.Tell($"One of its kind lies on {PadSlots.NameOf(kind, port.Family)} already. Empty that button first.");
            return;
        }
        if (port.Locked(_entry) || !port.Put(place, _entry)) { port.Tell(Refusal(_entry)?.Told ?? "Not possible now."); return; }
        layers().Close(Id);
        port.Tell($"{name} is on {button}.");
    }
}
