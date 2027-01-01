using Arcanum.Input;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Hotkeys;

namespace Arcanum.Presentation.Pad;

/// <summary>Why a slot cannot act now: a word or two for the slot itself, and the whole for the one who presses it all the same.</summary>
public sealed record PadSlotWhy(string Short, string Told);

/// <summary>One of the ten slots, or one of the two last actions, as the pad shows it.</summary>
/// <param name="Name">The name of the spell, the thing or the skill; empty when nothing lies there.</param>
/// <param name="Note">How many are left or what it costs.</param>
/// <param name="Why">Null when it can act now.</param>
/// <param name="Picture">The name of its picture, by which the canvas finds it.</param>
public sealed record PadSlot(string Name, string Note = "", PadSlotWhy? Why = null, string Picture = "")
{
    public static PadSlot Nothing { get; } = new(string.Empty);
    public bool Empty => Name.Length == 0;
}

/// <summary>What <see cref="PadSlots.Of"/> asks of the running game about an entry of the hotkey bar.</summary>
public interface IPadSlotGame
{
    (bool Dead, bool Unconscious) HeroDown { get; }
    bool AnotherHasTheTurn { get; }
    /// <summary>The points of the hero's turn cover the cost; true without a round.</summary>
    bool HasPoints(int cost);
    string SpellName(int spell);
    /// <summary>The fatigue a cast costs; null for a spell of no college.</summary>
    int? SpellCost(int spell);
    /// <summary>The cast would be refused for its cost.</summary>
    bool TooDear(int spell);
    string ItemName(string item);
    /// <summary>What a press on the slot would do with the thing; null when it is not known.</summary>
    HotkeyItemAction? ItemAction(string item);
    /// <summary>The points a throw takes.</summary>
    int ThrowCost { get; }
    string SkillName(SkillBarButton skill);
    /// <summary>The name of the picture of a filled entry, by which the canvas finds it.</summary>
    string PictureOf(HotkeyEntry entry);
    bool Prowls { get; }
}

/// <summary>What the pages of the pad ask about the slots and order there.</summary>
public interface IPadSlotsPort : IPadLookPort
{
    /// <summary>The ten entries of the hotkey bar in the order of the keys 1 to 0, then the two last actions; empty without a hero.</summary>
    IReadOnlyList<PadSlot> Slots { get; }
    /// <summary>The four near ones stand in view, as the player chose.</summary>
    bool NearShown { get; }
    /// <summary>The empty ones of them stand in view too, by <see cref="PadEmptySlotsClock"/>.</summary>
    bool EmptyShown { get; }
    /// <summary>A near slot without anything on it was pressed: the empty ones come into view.</summary>
    void ShowEmpty();
    /// <summary>The slot that opened the choice of a target which is open now; null when none did.</summary>
    int? Own { get; }
    bool HasNames { get; }
    GlyphFamily Family { get; }

    double Measure(string text, double size, bool heavy);
    /// <summary>Does what the key of the entry does.</summary>
    void Use(int place);
    /// <summary>Says something beside the prompts for some seconds.</summary>
    void Tell(string text);
    void OpenNames();
    /// <summary>Somebody can be given an order.</summary>
    bool HasCompanions { get; }
    void OpenCompanions();
}

/// <summary>The ten slots of the game under the thumbs: slots 1 to 4 lie on X, Y, RB and RT, 5 to 10 on X, Y, RB, RT, A and B with LT, and the two last actions on the D-pad with LT.</summary>
public static class PadSlots
{
    public const int Near = 4, All = HotkeyRules.Entries, WithLast = All + HotkeyRules.RecentActions;

    /// <summary>What an empty slot answers.</summary>
    public static string HowToFill(GlyphFamily family) => $"Empty. Fill it in the bag or on the page of spells with {ControllerGlyphs.Label(family, ControllerButtons.Y)}, or on the page Character with {ControllerGlyphs.Label(family, ControllerButtons.X)}.";
    /// <summary>The game remembers here what was chosen from the list of the spells or of the skills, and not what a slot did.</summary>
    public const string NothingYet = "Nothing was chosen from the lists of spells and skills yet.";

    internal const double X = 984;
    private const double Low = 934, Column = 282, Wide = 276, LastX = 96, LastLow = 752, Text = 22, Head = 48, Gap = 12;

    /// <summary>The buttons in the order of the slots, with their places under the thumb; the first four are also those of the slots 1 to 4.</summary>
    private static readonly (ControllerButtons Button, PromptTrigger Trigger, double X, double Y)[] Thumb =
    [
        (ControllerButtons.X, PromptTrigger.None, X, 104), (ControllerButtons.Y, PromptTrigger.None, X + Column, 28), (ControllerButtons.RB, PromptTrigger.None, X, 0), (ControllerButtons.None, PromptTrigger.Right, X + 2 * Column, 0),
        (ControllerButtons.A, PromptTrigger.None, X + Column, 180), (ControllerButtons.B, PromptTrigger.None, X + 2 * Column, 104),
        (ControllerButtons.DpadLeft, PromptTrigger.None, LastX, 0), (ControllerButtons.DpadRight, PromptTrigger.None, LastX + Column, 0),
    ];

    // A plate has room for two lines of the name; the lowest plates keep their lower edge in every size of the text.
    private static double Higher(PadLook look) => Math.Ceiling(24 + PadPicture.HeightOf(2, Text * look.Text) + Text * look.Text);
    private static double Highest(PadLook look) => Low - 2 * Higher(look) - Gap - look.Raise;
    private static (double X, double Y) At(int place, PadLook look)
    {
        var (at, high) = (Thumb[place < Near ? place : place - Near], Higher(look));
        return (at.X, place >= All ? Last(look) : Highest(look) + (at.Y < 104 ? at.Y : high + (at.Y == 104 ? Gap : 28 + Gap)));
    }
    // The last actions stand side by side, so that the right one keeps away from the hero, over the values and the companions, which grow too.
    private static double Last(PadLook look) => LastLow - 6 * Text * (look.Text - 1) - 2 * Higher(look) - 6 - look.Raise;

    /// <summary>The action of a row for a slot, or for a last action.</summary>
    public static string IdOf(int place) => place < All ? $"slot {place + 1}" : $"last {place - All + 1}";

    /// <summary>The rows of the slots from one place to another, which no prompt names: the sign stands at the slot.</summary>
    internal static IEnumerable<PromptEntry> Rows(int from, int to) => Enumerable.Range(from, to - from).Select(place => Thumb[place < Near ? place : place - Near] is var at && at.Trigger != PromptTrigger.None
        ? PadLayer.Row(IdOf(place), "Slot", at.Trigger) with { Quiet = true } : PadLayer.Row(IdOf(place), "Slot", at.Button) with { Quiet = true });

    /// <summary>The button of a slot, as its sign and with its place from the corner of its group: the four near ones, and the same ones with LT and two more.</summary>
    internal static (ControllerButtons Button, PromptTrigger Trigger, double X, double Y) ThumbOf(int place) => Thumb[place < Near ? place : place - Near] is var at ? at with { X = at.X - X } : default;

    /// <summary>The button of a slot in words: "X", "LT and RB".</summary>
    public static string NameOf(int place, GlyphFamily family)
    {
        var at = ThumbOf(place);
        var sign = PromptStrip.PadInputLabel(family, new("slot", PromptContext.Modal, string.Empty, at.Button, at.Trigger));
        return place < Near ? sign : $"{ControllerGlyphs.Trigger(family, false)} and {sign}";
    }

    /// <summary>The place an action of <see cref="Rows"/> is for; null for another action.</summary>
    internal static int? PlaceOf(string action)
    {
        for (var place = 0; place < WithLast; place++) if (IdOf(place) == action) return place;
        return null;
    }

    /// <summary>The slot is pressed. An empty one says how it is filled.</summary>
    internal static void Press(IPadSlotsPort port, int place)
    {
        if (place >= port.Slots.Count) return;
        if (!port.Slots[place].Empty) { port.Use(place); return; }
        port.Tell(place < All ? HowToFill(port.Family) : NothingYet);
        if (place < Near) port.ShowEmpty();
    }

    /// <summary>The slot 1 to 4, and the way to the others over them. While the empty ones are out of view the filled ones keep their places, and the way stays when it leads to something.</summary>
    public static IReadOnlyList<PadElement> NearElements(IPadSlotsPort port)
    {
        ArgumentNullException.ThrowIfNull(port);
        if (port.Slots.Count == 0) return [];
        var (elements, more) = (new List<PadElement>(), false);
        for (var place = Near; place < All; place++) more |= !port.Slots[place].Empty;
        for (var place = 0; place < Near; place++) Add(!port.Slots[place].Empty, Element(port, place));
        Add(more, HeadElements(port, "Six more"));
        return elements;

        void Add(bool filled, IEnumerable<PadElement> parts)
        {
            if (filled) elements.AddRange(parts); else if (port.EmptyShown) elements.AddRange(parts.Select(part => part with { Fades = true }));
        }
    }

    /// <summary>What LT brings: the slots 5 to 10 in the same places and the two last actions at the left.</summary>
    /// <param name="head">What LT does now.</param>
    internal static IReadOnlyList<PadElement> FarElements(IPadSlotsPort port, string head)
    {
        if (port.Slots.Count == 0) return [];
        var elements = Enumerable.Range(Near, WithLast - Near).SelectMany(place => Element(port, place)).Concat(HeadElements(port, head)).ToList();
        if (port.HasNames) elements.AddRange(Plate(port, "names", LastX + Column / 2, Last(port.Look) - Higher(port.Look) - 6, ControllerButtons.DpadUp, PromptTrigger.None, "Nearby", "names", false));
        if (port.HasCompanions) elements.AddRange(Plate(port, PadSlotsPage.Companions, LastX + Column / 2, Last(port.Look) + Higher(port.Look) + 6, ControllerButtons.DpadDown, PromptTrigger.None, "Companions", "orders", false));
        return elements;
    }

    // Over the first slot; larger, that would be close to the hero in the middle, so it stands over the last one.
    private static IEnumerable<PadElement> HeadElements(IPadSlotsPort port, string text)
    {
        var width = Math.Ceiling(PadPicture.PlateWidth(text, Text, PromptTrigger.Left, port.Family, port.Measure));
        return [new("slots", PadElementKind.Label, new(port.Look.Text == 1 ? X : X + 2 * Column + Wide - width, Highest(port.Look) - 4 - Head, width, Head), text, Text) { Trigger = PromptTrigger.Left }];
    }

    private static IEnumerable<PadElement> Element(IPadSlotsPort port, int place)
    {
        var (slot, at) = (port.Slots[place], Thumb[place < Near ? place : place - Near]);
        var (x, y) = At(place, port.Look);
        var note = slot.Why?.Short ?? (slot.Empty ? place < All ? $"slot {place + 1}" : string.Empty : slot.Note);
        return Plate(port, IdOf(place), x, y, at.Button, at.Trigger, slot.Empty ? place < All ? "Empty" : "Nothing yet" : slot.Name, note, slot.Empty || slot.Why is not null, slot.Picture);
    }

    // The picture at the left with the sign on it, or the sign alone (null: nothing lies there that has a picture), the name over the note.
    private static IEnumerable<PadElement> Plate(IPadSlotsPort port, string id, double x, double y, ControllerButtons button, PromptTrigger trigger, string name, string note, bool grey, string? picture = null)
    {
        var (high, size) = (Higher(port.Look), Text * port.Look.Text);
        var from = picture is null ? 6 + PadPicture.SignWidth(button, trigger, port.Family, port.Measure) + 8 : PadPicture.SlotText;
        // The whole plate is the button for a finger.
        var tap = new PadTap(Button: button, Trigger: trigger);
        yield return new(id, PadElementKind.Panel, new(x, y, Wide, high)) { Grey = grey, Tap = tap };
        yield return new(id + " sign", PadElementKind.Label, picture is null ? new(x + 6, y, from - 14, high) : new(x, y, from, high)) { Button = button, Trigger = trigger, Grey = grey, Tap = tap, Picture = picture, SignOnPicture = picture is not null };
        // The name in one line or two and the note under it stand in the middle as one text.
        var wide = Wide - from - 6;
        var (lines, alone) = (PadPicture.Lines(name, wide, Text, false, 2, port.Measure).Count, note.Length == 0);
        var top = y + (high - PadPicture.HeightOf(alone ? lines : lines + 1, size)) / 2;
        yield return new(id + " name", PadElementKind.Label, new(x + from, top - PadPicture.Margin - .25, wide, PadPicture.HeightOf(lines, size) + 2 * PadPicture.Margin + .5), name, Text) { Grey = grey, Tap = tap };
        if (!alone) yield return new(id + " note", PadElementKind.Label, new(x + from, top + lines * size * PadPicture.LinePitch - 3, wide, size + 6), note, Text) { Ink = PadPicture.Dim, Grey = grey, Tap = tap };
    }

    private static readonly PadSlotWhy Dead = new("dead", "The hero is dead."), Unconscious = new("unconscious", "The hero is unconscious."), NotYourTurn = new("not your turn", "Another one has the turn."),
        FewPoints = new("few points", "Too few points are left in this turn."), Tired = new("too tired", "Not enough strength for it."), NoUse = new("no use here", "It cannot be used from a slot.");

    /// <summary>An entry of the hotkey bar as the pad shows it.</summary>
    /// <param name="count">How many of the thing the hero has.</param>
    /// <param name="asksTurn">The press waits for the hero's turn, as the keys 1 to 0 do; the last action does not, as the key A.</param>
    public static PadSlot Of(HotkeyEntry entry, int? count, bool asksTurn, IPadSlotGame game)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(game);
        if (entry.IsEmpty) return PadSlot.Nothing;
        var why = game.HeroDown switch { (true, _) => Dead, (_, true) => Unconscious, _ => asksTurn && game.AnotherHasTheTurn ? NotYourTurn : null };
        var picture = game.PictureOf(entry);
        switch (entry.Kind)
        {
            case HotkeyKind.Spell:
                why ??= !game.HasPoints(TurnBasedRules.CastSpellCost) ? FewPoints : game.TooDear(entry.Index) ? Tired : null;
                return new(game.SpellName(entry.Index), game.SpellCost(entry.Index) is { } cost ? $"{cost} fatigue" : "spell", why, picture);
            case HotkeyKind.ItemSpell:
                return new(game.SpellName(entry.Index), game.ItemName(entry.Item!), why ?? (game.HasPoints(TurnBasedRules.CastSpellCost) ? null : FewPoints), picture);
            case HotkeyKind.Skill:
                return new(game.SkillName((SkillBarButton)entry.Index), entry.Index == (int)SkillBarButton.Prowling && game.Prowls ? "on" : "skill", why, picture);
            default:
                var action = game.ItemAction(entry.Item!);
                why ??= action is null or HotkeyItemAction.Nothing ? NoUse : action switch { HotkeyItemAction.Use => !game.HasPoints(TurnBasedRules.UseItemCost), HotkeyItemAction.Hold => !game.HasPoints(game.ThrowCost), _ => false } ? FewPoints : null;
                return new(game.ItemName(entry.Item!), action == HotkeyItemAction.Wear && count is null or 1 ? "to wear" : $"{count ?? 1} left", why, picture);
        }
    }
}

/// <summary>
/// The six other slots and the two last actions, over the world, which goes on: the left stick still walks. LT held shows them until it is let go; a tap keeps them for one use, and a second tap closes them. With
/// <see cref="PadHoldMode.Toggle"/> every press of LT counts as a tap.
/// </summary>
public sealed class PadSlotsPage(IPadSlotsPort port, Func<IPadLayers> layers, Func<PadHoldMode> holds) : IPadPage
{
    public const string Id = "slots", Close = "close", Names = "names", Companions = "companions";
    /// <summary>LT let go before so many seconds is a tap.</summary>
    public const double Tap = .3;

    // LT is down since it opened the layer, for how long, and whether something was used meanwhile.
    private bool _down, _used;
    private double _held;

    public PadLayer Layer { get; } = new(Id, [.. PadSlots.Rows(PadSlots.Near, PadSlots.WithLast), PadLayer.Row(Names, "Nearby", ControllerButtons.DpadUp) with { Quiet = true }, PadLayer.Row(Companions, "Companions", ControllerButtons.DpadDown) with { Quiet = true }, PadLayer.Row(Close, "Close", PromptTrigger.Left) with { Quiet = true },
        PadLayer.Row(PadLayer.Back, "Close", ControllerButtons.B) with { Quiet = true }]) { StickMovesFocus = false };

    /// <summary>The layer lies over the world.</summary>
    public bool IsOpen => layers().IsOpen(Id);

    /// <summary>LT was pressed in the world.</summary>
    public void Open()
    {
        if (port.Slots.Count == 0) return;
        (_down, _used, _held) = (true, false, 0);
        layers().Open(this);
    }

    /// <summary>A slot of the world, 1 to 4, or one of the others while a choice of a target is open.</summary>
    internal void Press(int place) => Press(place, null, false);

    // Known before the press, which may bring the choice at once. A press that leaves the choice of another slot open changes nothing for that one.
    private void Press(int place, int? plain, bool held)
    {
        var before = (Plain, Held);
        (Plain, Held) = (plain, held);
        PadSlots.Press(port, place);
        if (port.Own is { } own && own != place) (Plain, Held) = before;
    }

    /// <summary>The slot that was pressed last without a need to hold LT: its button alone confirms its choice.</summary>
    internal int? Plain { get; private set; }

    /// <summary>LT was held when the slot was pressed that was pressed last.</summary>
    internal bool Held { get; private set; }

    internal bool HasSlots => port.Slots.Count > 0;
    internal int? Own => port.Own;

    /// <summary>The slots 1 to 4 where they stand in view.</summary>
    public IReadOnlyList<PadElement> Near => port.NearShown ? PadSlots.NearElements(port) : [];

    public bool FitsText => true;

    public IReadOnlyList<PadElement> Elements() => PadSlots.FarElements(port, _down ? "Open while held" : "Again closes");

    public void Watch(PadFrame frame, double seconds)
    {
        if (!_down) return;
        if (frame.LeftTrigger >= PadActions.TriggerRelease) { _held += seconds; return; }
        _down = false;
        if (_used || holds() == PadHoldMode.Hold && _held >= Tap) layers().Close(Id);
    }

    public bool Can(string action, string? focus) => action switch { Names => port.HasNames, Companions => port.HasCompanions, _ => true };

    public void Do(string action, string? focus)
    {
        _used = true;
        var held = _down;
        if (!_down || action is Names or Companions) layers().Close(Id);
        if (action == Names) port.OpenNames();
        else if (action == Companions) port.OpenCompanions();
        else if (PadSlots.PlaceOf(action) is { } place) Press(place, held && holds() == PadHoldMode.Hold ? null : place, held);
    }
}
