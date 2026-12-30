using System.Globalization;
using Arcanum.Input;
using Arcanum.Simulation.Items;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>What the page of a townsperson's service asks of the game and orders it.</summary>
public interface IPadServicePort : IPadThingsPort
{
    /// <summary>The hero's things with the price of the service for each, and what the townsperson said last; null while no service is open.</summary>
    AreaItemServiceView? Service { get; }
    /// <summary>The focus came to a thing, or to none: the townsperson names the price once.</summary>
    void Rest(string? item);
    /// <summary>The service is done to the thing and paid.</summary>
    void Order(string item);
    void Leave();
}

/// <summary>
/// Identifying and repairing by a townsperson: at the left what the hero carries with the price of the service in each row, at the right the thing in focus and the townsperson's own line. A has it done and pays at
/// once, as a click does. Which thing needs it, the price and the words are the game's.
/// </summary>
/// <param name="kind">Each service has its own screen of the game.</param>
public sealed class PadServicePage(IPadServicePort service, ItemServiceKind kind, Func<IPadLayers> layers) : IPadPage
{
    public const string Main = "main", Answer = "answer", Said = "said", Price = "price";

    private const string Item = "item ";
    private const double Left = 96, ListWidth = 800, Text = 24, Terms = 262;
    private static readonly PadBox Box = new(Left, PadPageFrame.Top, ListWidth, 732), Panel = new(Left + ListWidth + 40, PadPageFrame.Top, 888, 732);

    private readonly PadThingPanel _panel = new(service);
    private PadList? _list;

    public PadLayer Layer { get; } = new(PadPages.Of(kind == ItemServiceKind.Identify ? InterfaceMode.InventoryKind5 : InterfaceMode.InventoryKind6),
        PadLayer.Row(Main, kind == ItemServiceKind.Identify ? "Identify" : "Repair", ControllerButtons.A), PadLayer.Row(PadLayer.Back, "Back", ControllerButtons.B))
    {
        CoversWorld = true, StopsWorld = true,
    };

    private static AreaItemServiceLine? LineAt(AreaItemServiceView view, string? focus) => view.Items.FirstOrDefault(line => Item + line.Entity == focus);

    private static bool Goes(AreaItemServiceView view, AreaItemServiceLine line) => line.Quote.Quoted && line.Quote.Price <= view.HeroGold;

    public bool Can(string action, string? focus) => action != Main || service.Service is { } view && LineAt(view, focus) is { } line && Goes(view, line);

    public void Do(string action, string? focus) { if (service.Service is { } view && LineAt(view, focus) is { } line) service.Order(line.Entity); }

    public bool GoBack()
    {
        service.LookAway();
        service.Leave();
        return true;
    }

    public IReadOnlyList<PadElement> Elements()
    {
        if (service.View is not { } bag || service.Service is not { } view) return [];
        _list ??= new("items", Box, "You carry nothing", () => layers().Held(Layer.Id));
        var worn = bag.Doll.Select(slot => slot.Entity).OfType<string>().ToHashSet(StringComparer.Ordinal);
        // The first thing has the focus before the layer has shown one.
        var open = LineAt(view, layers().Held(Layer.Id)) ?? view.Items.FirstOrDefault();
        service.Rest(open?.Entity);
        view = service.Service ?? view;
        var elements = new List<PadElement>
        {
            new("title", PadElementKind.Title, new(Left, 54, ListWidth + 40 + Panel.Width, 56), kind == ItemServiceKind.Identify ? "Have a thing identified" : "Have a thing repaired", 34) { Centred = true },
            new("side", PadElementKind.Label, new(Left, PadPageFrame.PartsTop, ListWidth, 56), "What you carry, and the price", Text),
            new("who", PadElementKind.Label, new(Panel.X, PadPageFrame.PartsTop, Panel.Width, 56), view.Npc, Text),
            new("panel", PadElementKind.Panel, Panel),
        };
        elements.InsertRange(0, _list.Elements([.. view.Items.Select(line => new PadListRow(Item + line.Entity, _panel.NameOf(bag, line.Entity) + (worn.Contains(line.Entity) ? ", worn" : string.Empty))
        {
            Picture = line.Entity, Grey = !Goes(view, line), Detail = line.Quote.Quoted ? Number(line.Quote.Price) : Why(line.Quote.Status),
        })]));
        var (x, width) = (Panel.X + 24, Panel.Width - 48);
        elements.AddRange(_panel.Carried(bag, ratings: false).Take(4).Select((row, i) => new PadElement($"carried {i}", PadElementKind.Label, new(x, Panel.Bottom - 104 + i * 24, width, 26), row, PadThingPanel.Small)));
        if (open is null) { service.LookAway(); return elements; }
        elements.AddRange(_panel.Details(bag, open.Entity, [], Panel with { Height = Panel.Height - Terms }, 120));
        var top = Panel.Bottom - Terms;
        elements.Add(new(Price, PadElementKind.Label, new(x, top, width, 38), open.Quote.Quoted ? "Price " + Number(open.Quote.Price) : string.Empty, 28) { Marked = true });
        elements.Add(new(Said, PadElementKind.Reading, new(x, top + 40, width, 80), view.Message, Text));
        if (open.Quote.Quoted && !Goes(view, open)) elements.Add(new(Answer, PadElementKind.Label, new(x, top + 122, width, 34), $"You have only {Number(view.HeroGold)} coins", Text) { Marked = true, Ink = PadPicture.Red });
        return elements;
    }

    private static string Why(ItemServiceStatus status) => status switch
    {
        ItemServiceStatus.AlreadyIdentified => "known already", ItemServiceStatus.NothingToRepair => "whole", _ => "only by a master",
    };

    private static string Number(int number) => number.ToString(CultureInfo.InvariantCulture);
}
