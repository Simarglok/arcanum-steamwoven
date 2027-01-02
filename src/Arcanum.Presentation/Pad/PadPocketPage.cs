using Arcanum.Input;
using Arcanum.Session;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Skills;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>What the page of a picked pocket asks of the game besides what the exchange screen does. What came of an attempt the port tells itself: it is made some time after the order.</summary>
public interface IPadPocketPort : IPadExchangePort
{
    /// <summary>An attempt was ordered and is not made yet: the hero walks up or tries.</summary>
    bool Trying { get; }
    /// <summary>The chance of an attempt on this thing now, and to be noticed at it, or why it cannot be made; null where the rules tell nothing ahead.</summary>
    SessionActionChance? Chance(string item, PickPocketDirection direction);
    /// <summary>What one attempt costs in a turn-based round; null outside of one.</summary>
    int? Points { get; }
}

/// <summary>
/// The pocket of a living person: the exchange screen, one attempt at a time. A asks before each attempt, with the chance for this thing and the one to be noticed, and the harmless answer in focus. Taking and planting are
/// the two sides. An attempt that starts closes the window and the page with it; until it is made nothing else is ordered. The layer itself never stops the world: the pause of an open window does.
/// </summary>
public sealed class PadPocketPage(IPadPocketPort pocket, PadPageFrame frame, Func<IPadLayers> layers) : PadExchangePage(pocket, frame, companions: false, layers, OwnLayer())
{
    public const string Chance = "chance", Noticed = "noticed", Ask = "ask pocket";

    private const double LineHeight = 36, ScaleHeight = 54;

    private static PadLayer OwnLayer() => new(PadPages.Of(InterfaceMode.Steal),
        [
            PadLayer.Row(Main, "Try to take", ControllerButtons.A), PadLayer.Row(More, "More", ControllerButtons.X), PadLayer.Row(PadLayer.Back, "Back", ControllerButtons.B),
            PadLayer.Row(Theirs, "Their side", PromptTrigger.Left), PadLayer.Row(Mine, "Your side", PromptTrigger.Right), HeldMore,
        ])
    {
        Unnamed = [Theirs, Mine],
    };

    private static PickPocketDirection Way(bool mine) => mine ? PickPocketDirection.Plant : PickPocketDirection.Steal;

    protected override string MoveWord(bool mine) => mine ? "Try to plant" : "Try to take";
    protected override string Nothing => "Nothing to take";
    // A stolen thing goes into the bag, wherever it is let go.
    protected override bool WearsAtOnce => false;
    protected override bool ReadsPapers => false;
    protected override (string Title, string Theirs, string Mine) Names(AreaInventoryView view) => ("Pick a pocket", "What can be taken", "What you can plant");

    public override bool Can(string action, string? focus) => action switch
    {
        Main => !pocket.Trying && base.Can(action, focus),
        // Of their things there is nothing to do but what A does.
        More => !pocket.Trying && IsMine(focus) && base.Can(action, focus),
        _ => base.Can(action, focus),
    };

    // The bag shows no chance at its things, so only the one in focus is asked for: a count over all rolls is not cheap, and while he walks up each change of the game asks anew.
    private bool Asks(string item, bool mine) => !mine || Layers.Held(Layer.Id) is var focus && IsMine(focus) && pocket.View is { } view && ThingAt(view, focus) == item;

    protected override string? WhyNot(string item, bool mine) => Asks(item, mine) && pocket.Chance(item, Way(mine)) is { Cannot: not GameSessionFailure.None } ? "cannot go" : base.WhyNot(item, mine);

    protected override string DetailOf(AreaInventoryView view, AreaInventoryLine line, string? refused)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (refused is not null || pocket.Chance(line.Entity, PickPocketDirection.Steal) is not { Chance: { } chance }) return base.DetailOf(view, line, refused);
        // Only a number is short enough to stand beside the word that he wears it.
        var brief = chance.Word == ActionChanceWord.SureWithFate ? "sure" : PadChance.Of(chance);
        return view.BodyDoll.Any(slot => slot.Entity == line.Entity) ? "worn, " + brief : brief;
    }

    protected override IEnumerable<PadElement> Terms(AreaInventoryView view, string item, bool mine, PadBox room)
    {
        if (pocket.Chance(item, Way(mine)) is not { Chance: { } chance } told) yield break;
        var scales = new List<(string Id, string Word, ActionChance Chance, PadColour Colour)> { (Chance, "It works", chance, PadPicture.Green) };
        if (told.Noticed is { } noticed) scales.Add((Noticed, "You are noticed", noticed, PadPicture.Red));
        var top = room.Bottom - scales.Count * ScaleHeight - 6;
        foreach (var (id, word, of, colour) in scales)
        {
            yield return new(id, PadElementKind.Label, new(room.X, top, room.Width, LineHeight), word, Text) { Detail = PadChance.Of(of), Role = PadThingPanel.Figure };
            yield return new(id + " scale", PadElementKind.Gauge, new(room.X, top + LineHeight, room.Width, 10)) { Part = PartOf(of), Colour = colour };
            top += ScaleHeight;
        }
    }

    // A word without a number fills the scale or leaves it empty.
    private static double PartOf(ActionChance chance) => chance.Word switch { ActionChanceWord.Percent => Math.Clamp((chance.Percent ?? 0) / 100d, 0, 1), ActionChanceWord.TooHard or ActionChanceWord.Never => 0, _ => 1 };

    protected override (string Words, bool Good) Answers(string item, bool mine, AreaExchangeForecast? forecast)
    {
        if (pocket.Trying) return ("You are trying it", true);
        if (pocket.Chance(item, Way(mine)) is { Cannot: not GameSessionFailure.None }) return ("It cannot change hands", false);
        return mine && forecast is { Goes: true } ? ("There is room for it there", true) : base.Answers(item, mine, forecast);
    }

    protected override void Move(AreaInventoryView before, string item, bool mine)
    {
        var name = NameOf(before, item);
        var type = pocket.TypeOf(item);
        var units = (mine ? before.Pc : before.Loot).FirstOrDefault(line => line.Entity == item)?.Units ?? 0;
        var kind = type == SessionItemType.Gold || item == SessionHeroGrid.GoldEntity ? PickPocketItemKind.Gold : type == SessionItemType.Ammo ? PickPocketItemKind.Ammunition : PickPocketItemKind.Item;
        if (item == SessionHeroGrid.GoldEntity) units = before.Gold;
        var question = new PadQuestion($"{MoveWord(mine)}: {name}?", PadPocketWords.Question(pocket.Chance(item, Way(mine)), kind, units, pocket.Points), "Try it", "Better not");
        var page = new PadQuestionPage(Ask, firstLoses: true, () => question, answer =>
        {
            Layers.Close("question " + Ask);
            if (answer) pocket.Order(mine ? PadExchangeOrder.Plant : PadExchangeOrder.Take, item, (_, _) => string.Empty);
        });
        Layers.Open(page);
        Layers.SetFocus(page.Layer.Id, PadQuestionPage.Second);
    }
}
