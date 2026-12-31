using Arcanum.Input;
using Arcanum.Simulation.Party;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>A companion of the hero as the page of the orders shows them.</summary>
/// <param name="Life">Null while the game does not know it yet.</param>
/// <param name="Deaf">They stand too far away to hear an order.</param>
public sealed record PadCompanion(string Entity, string Name, AreaLife? Life, bool Deaf = false);

/// <summary>One order of the page.</summary>
/// <param name="Item">The entry of the game's own menu of a follower; null is "follow", which only the key F6 has.</param>
/// <param name="Why">Why it cannot be given now; empty when it can.</param>
public sealed record PadCompanionOrder(FollowerMenuItem? Item, string Text, string Why = "")
{
    public string Id => Item?.ToString() ?? "Follow";

    /// <summary>The order of the keys F1 to F6 (0 to 5) that gives this one to everyone; null when none does.</summary>
    public int? Preset => Item switch { null => 5, <= FollowerMenuItem.BackOff and var item => (int)item, _ => null };

    /// <summary>A target is chosen first.</summary>
    public bool AsksTarget => Item is FollowerMenuItem.Walk or FollowerMenuItem.Attack;
}

/// <summary>What the game answers about the orders for one companion, or for everyone.</summary>
/// <param name="Everyone">The orders go to all.</param>
/// <param name="Words">The words of the game's own menu; an entry without one is not in it.</param>
public sealed record PadCompanionFacts(bool Everyone, AreaFollowerMenuTexts Words)
{
    /// <summary>Something holds every order back, such as another's turn; null when nothing does.</summary>
    public string? Held { get; init; }
    /// <summary>What holds every order back: one to everyone is a key F1 to F6, which another's turn refuses; one to a companion is an entry of the original's menu, which asks for no turn (R6892-1).</summary>
    /// <param name="keysOpen">The keys would order now.</param>
    /// <param name="rowsOpen">An entry of a follower's menu would act now.</param>
    public static string? HeldBy(bool everyone, bool anotherHasTheTurn, bool keysOpen, bool rowsOpen) =>
        everyone && anotherHasTheTurn ? PadTargetWords.NotYourTurn.Text : (everyone ? keysOpen : rowsOpen) ? null : "not now";
    /// <summary>The order would reach somebody.</summary>
    public bool Hears { get; init; }
    /// <summary>The rules of this game have the order "follow" for everyone, and whether it would reach somebody: those who wait hear it too.</summary>
    public bool? FollowHears { get; init; }
    /// <summary>The hero is dead or unconscious, so no target can be chosen.</summary>
    public bool HeroDown { get; init; }
    /// <summary>A spell holds the mind of this one, who does not wait then.</summary>
    public bool MindHeld { get; init; }
    /// <summary>The belongings of this one can be opened.</summary>
    public bool Opens { get; init; }

    /// <summary>The orders in the sequence of the game's menu, those that cannot be given with the reason.</summary>
    public IReadOnlyList<PadCompanionOrder> Orders()
    {
        var orders = new List<PadCompanionOrder>();
        foreach (var item in Words.Rows)
        {
            orders.Add(new(item, Words.Text(item)!, Why(item)));
            if (item == FollowerMenuItem.BackOff) Follow();
        }
        return orders;

        void Follow() { if (Everyone && FollowHears is { } hears) orders.Add(new(null, "Follow", Held ?? (hears ? string.Empty : NobodyHears))); }
    }

    private const string NobodyHears = "nobody hears you";

    private string Why(FollowerMenuItem item) => item switch
    {
        FollowerMenuItem.Wait or FollowerMenuItem.Inventory or FollowerMenuItem.CharacterSheet when Everyone => "choose one",
        _ when Held is { } held => held,
        FollowerMenuItem.CharacterSheet => string.Empty,
        FollowerMenuItem.Inventory => Opens ? string.Empty : "not with this one",
        FollowerMenuItem.Walk or FollowerMenuItem.Attack when HeroDown => "you are down",
        FollowerMenuItem.Wait when MindHeld => "held by a spell",
        _ => Hears ? string.Empty : Everyone ? NobodyHears : PadCompanionsPage.TooFar,
    };
}

/// <summary>What the page of the companions asks of the game and orders there.</summary>
public interface IPadCompanionsPort
{
    /// <summary>Those who follow the hero, in the sequence of the game, also the summoned ones.</summary>
    IReadOnlyList<PadCompanion> Companions { get; }
    /// <summary>How many wait nearby who would come with the order "follow".</summary>
    int Waiting { get; }
    /// <param name="who">One companion; null: everyone.</param>
    PadCompanionFacts Facts(string? who);
    /// <summary>Gives the order, or opens the choice of its target or the window.</summary>
    void Order(PadCompanionOrder order, string? who);
    /// <summary>Says something beside the prompts for some seconds.</summary>
    void Tell(string text);
}

/// <summary>
/// The companions over the world, which stands still: at the left who, "Everyone" first, at the right what. Left and right choose who, up and down the order, A gives it and closes the page; an order that
/// needs a target opens the choice of it. Who may be ordered what, and who hears it, is the game's.
/// </summary>
public sealed class PadCompanionsPage(IPadCompanionsPort port, Func<IPadLayers> layers) : IPadPage
{
    public const string Id = "companions", Give = "give", Before = "one before", After = "one after", Everyone = "Everyone", TooFar = "too far to hear", Gone = "no longer with you", NobodyFollows = "nobody follows you";

    /// <summary>The most rows of people in sight; the others are scrolled to.</summary>
    public const int Most = 7;

    private const double X = 96, Y = 120, Side = 24, Head = 72, PeopleWidth = 620, OrdersWidth = 420, Between = 28, Text = 24, Small = 22;
    private const double RowHeight = 84, RowPitch = 92, OrderPitch = PadList.RowHeight + PadList.Gap;

    private string? _who;
    private int _top;
    // The chosen one as last seen and the place in the row, which stay on the page when this one is gone.
    private (PadCompanion One, int Place)? _seen;
    // "Everyone" was chosen while somebody followed.
    private bool _hadSome;

    public PadLayer Layer { get; } = new(Id, PadLayer.Row(Give, "Give the order", ControllerButtons.A), PadLayer.Row(PadLayer.Back, "Back", ControllerButtons.B),
        PadLayer.Row(Before, "Who", ControllerButtons.DpadLeft) with { Quiet = true }, PadLayer.Row(After, "Who", ControllerButtons.DpadRight)) { StopsWorld = true };

    /// <summary>The page is about to open.</summary>
    /// <param name="who">Whom the orders are for at first; null: everyone.</param>
    public void Begin(string? who) { _top = 0; Choose(who); }

    private void Choose(string? who) { (_who, _seen, _hadSome) = (who, null, port.Companions.Count > 0); People(); }

    /// <summary>The element that has the focus when the page opens: an order that sends nobody away.</summary>
    public static string First => FollowerMenuItem.StayClose.ToString();

    /// <summary>Whom the orders are for; null: everyone. One who died or left stays chosen, and nothing can be ordered until the player chooses another: an order never goes to somebody who was not meant.</summary>
    public string? Who => _who;

    // Why nothing can be ordered any more to those who were chosen; null while they are there.
    private string? Lost => _who is null ? _hadSome && port.Companions.Count == 0 ? NobodyFollows : null : port.Companions.Any(one => one.Entity == _who) ? null : Gone;

    // The companions, and the chosen one who is gone at the old place.
    private IReadOnlyList<PadCompanion> People()
    {
        var people = port.Companions;
        if (_who is null) return people;
        for (var i = 0; i < people.Count; i++) if (people[i].Entity == _who) { _seen = (people[i], i); return people; }
        var (one, place) = _seen ?? (new PadCompanion(_who, "Somebody", null), people.Count);
        var all = people.ToList();
        all.Insert(Math.Min(place, all.Count), one with { Life = null, Deaf = false });
        return all;
    }

    private IReadOnlyList<PadCompanionOrder> Orders() =>
        Lost is { } why ? [.. (port.Facts(null) with { Everyone = _who is null }).Orders().Select(order => order with { Why = why })] : port.Facts(_who).Orders();

    public IReadOnlyList<PadElement> Elements()
    {
        var (people, who, orders, gone) = (People(), Who, Orders(), Lost is not null);
        var (shown, chosen) = (Math.Min(Most, people.Count + 1), 0);
        for (var i = 0; i < people.Count; i++) if (people[i].Entity == who) chosen = i + 1;
        _top = Math.Clamp(_top, Math.Max(0, chosen - shown + 1), Math.Min(chosen, people.Count + 1 - shown));
        var rows = Math.Max(shown * RowPitch - (RowPitch - RowHeight), orders.Count * OrderPitch - PadList.Gap);
        var elements = new List<PadElement>
        {
            new("box", PadElementKind.Panel, new(X, Y, Side + PeopleWidth + Between + OrdersWidth + Side, Head + rows + Side)),
            new("title", PadElementKind.Title, new(X + Side, Y + 12, PeopleWidth, 48), "Companions", 34),
        };
        for (var i = _top; i < _top + shown; i++)
        {
            var row = new PadBox(X + Side, Y + Head + (i - _top) * RowPitch, PeopleWidth, RowHeight);
            elements.Add(new("who " + i, PadElementKind.Entry, row)
            { TakesFocus = false, Marked = i == chosen, Tap = i == chosen ? null : new(Button: i < chosen ? ControllerButtons.DpadLeft : ControllerButtons.DpadRight, Times: Math.Abs(i - chosen)) });
            if (i == 0) Person(row, i, Everyone, string.Empty, Count(port.Companions)); else Person(row, i, people[i - 1].Name, gone && people[i - 1].Entity == who ? Gone : State(people[i - 1]), string.Empty, people[i - 1].Life);
        }
        if (people.Count + 1 > shown)
        {
            var track = new PadBox(X + Side + PeopleWidth + 8, Y + Head, 8, shown * RowPitch - (RowPitch - RowHeight));
            elements.Add(new("who scroll", PadElementKind.Scroll, track) { Thumb = track with { Y = track.Y + track.Height * _top / (people.Count + 1), Height = track.Height * shown / (people.Count + 1) } });
        }
        for (var i = 0; i < orders.Count; i++)
            elements.Add(new(orders[i].Id, PadElementKind.Entry, new(X + Side + PeopleWidth + Between, Y + Head + i * OrderPitch, OrdersWidth, PadList.RowHeight), orders[i].Text, Text, "orders") { Detail = orders[i].Why, Grey = orders[i].Why.Length > 0 });
        return elements;

        void Person(PadBox row, int i, string name, string state, string below, AreaLife? life = null)
        {
            var (x, width) = (row.X + PadPicture.Padding, row.Width - 2 * PadPicture.Padding);
            elements.Add(new($"who {i} name", PadElementKind.Label, new(x, row.Y + 6, width, 30), name, Text) { Detail = state, Marked = i == chosen });
            if (below.Length > 0) elements.Add(new($"who {i} count", PadElementKind.Label, new(x, row.Y + 42, width, 28), below, Small) { Ink = PadPicture.Dim });
            if (life is not { } shown) return;
            var half = (width - 24) / 2;
            Value("health", "Health", x, shown.Health, shown.MaxHealth, shown.Poisoned ? PadHud.Poison : PadHud.Health);
            Value("fatigue", "Fatigue", x + half + 24, shown.Fatigue, shown.MaxFatigue, PadHud.Fatigue);

            void Value(string id, string word, double at, int now, int most, PadColour colour)
            {
                elements.Add(new($"who {i} {id}", PadElementKind.Label, new(at, row.Y + 38, half, 26), word, Small) { Detail = $"{now} of {most}" });
                elements.Add(new($"who {i} {id} column", PadElementKind.Gauge, new(at, row.Y + 67, half, 9)) { Part = most <= 0 ? 0 : Math.Clamp((double)now / most, 0, 1), Colour = colour });
            }
        }
    }

    private string Count(IReadOnlyList<PadCompanion> people)
    {
        var deaf = people.Count(one => one.Deaf);
        return (people.Count == 1 ? "1 companion" : $"{people.Count} companions") + (deaf > 0 ? $", {deaf} {TooFar}" : string.Empty)
            + (port.Waiting is > 0 and var waiting ? waiting == 1 ? ", 1 waits nearby" : $", {waiting} wait nearby" : string.Empty);
    }

    private static string State(PadCompanion one) => string.Join(", ", new[]
    {
        one.Life is { } life ? life.Health <= 0 || life.Fatigue <= 0 ? "down" : life.Poisoned ? "poisoned" : string.Empty : string.Empty, one.Deaf ? TooFar : string.Empty,
    }.Where(word => word.Length > 0));

    private PadCompanionOrder? At(string? focus) => Orders().FirstOrDefault(order => order.Id == focus);

    public bool Can(string action, string? focus) => action switch
    {
        PadLayer.Back => true,
        Give => At(focus) is { Why: "" },
        _ => People().Count > 0,
    };

    public string Word(PromptEntry row, string? focus)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.Id == Give && focus is nameof(FollowerMenuItem.Inventory) or nameof(FollowerMenuItem.CharacterSheet) ? "Open" : row.Text;
    }

    public void Do(string action, string? focus)
    {
        if (action is Before or After) { Turn(action == After ? 1 : -1); return; }
        if (At(focus) is not { Why: "" } order) return;
        var (who, name) = (Who, port.Companions.FirstOrDefault(one => one.Entity == Who)?.Name ?? Everyone);
        layers().Close(Id);
        port.Order(order, who);
        // What waits for its target or opens a window tells enough.
        if (!order.AsksTarget && order.Item is not (FollowerMenuItem.Inventory or FollowerMenuItem.CharacterSheet)) port.Tell($"{name}: {order.Text}");
    }

    // The stick; the D-pad has its rows.
    public bool Move(PadDirection direction, bool again)
    {
        if (direction is not (PadDirection.Left or PadDirection.Right)) return false;
        Turn(direction == PadDirection.Right ? 1 : -1);
        return true;
    }

    private void Turn(int by)
    {
        string?[] all = [null, .. People().Select(one => one.Entity)];
        Choose(all[(Array.IndexOf(all, _who) + by + all.Length) % all.Length]);
    }
}
