using Arcanum.Input;

namespace Arcanum.Presentation.Pad;

/// <summary>What the menu of a target asks of the running game and orders there.</summary>
public interface IPadTargetMenuPort : IPadLookPort
{
    /// <summary>What the hero has in front of him, or the player chose; null when there is nothing.</summary>
    PadWorldTarget? Target { get; }
    /// <summary>All that can be done with the target now.</summary>
    IReadOnlyList<PadTargetEntry> Entries { get; }
    /// <summary>The order would attack somebody who is no foe of the hero.</summary>
    bool AttacksNoFoe(PadTargetOrder order);
    /// <summary>Lays the question before this attack over the world, or takes it away (null).</summary>
    void Ask(PadTargetOrder? attack);
    /// <summary>Does it with the target, unless that cannot be done any more.</summary>
    void Press(PadTargetOrder order);
    /// <summary>The menu comes or goes. It opens on its first entry, whatever was chosen in it before.</summary>
    void OpenMenu(bool open);
    /// <summary>Puts the focus of the menu on an entry.</summary>
    void Focus(PadTargetOrder entry);
    /// <summary>What must stay in view: the hero, the texts over heads.</summary>
    IReadOnlyList<PadBox> KeepInView { get; }
    /// <summary>The part of the screen where the world shows.</summary>
    PadBox Free { get; }
    double Measure(string text, double size, bool heavy);
}

/// <summary>
/// The menu of a target, beside it in the world: what A does, what else can be done with it, and in grey with the reason what cannot. "Look closely" shows the text of the game's hover window in the same place; B leads back to the entries and then into the
/// world. An order closes the menu, and an attack on somebody who is no foe is asked first.
/// </summary>
public sealed class PadTargetMenuPage(IPadTargetMenuPort port) : IPadPage
{
    public const string Choose = "choose";

    // The rows stand so far from the edge that the frame of the focus, 8 around a row, is clear of the panel's own, and the last one (Below) also of its corners.
    private const double LeastWidth = 460, MostWidth = 760, Side = 24, Below = 36, TitleSize = 34, TitleTop = 20, TitleHeight = 48, RowsTop = 82, Between = 40, LineGap = 10;

    private readonly PadPlate _plate = new();
    private bool _looks;
    private int _tall;

    public PadLayer Layer { get; } = new("target menu", PadLayer.Row(Choose, "Choose", ControllerButtons.A), PadLayer.Row(PadLayer.Back, "Back", ControllerButtons.B)) { StopsWorld = true };

    /// <summary>The element of an entry.</summary>
    public static string IdOf(PadTargetOrder order) => order.ToString();

    public bool FitsText => true;

    // How much the title and so the rows under it are moved by larger text.
    private double Lower => TitleSize * (port.Look.Text - 1);

    public void OnTop() { _looks = false; _plate.Forget(); }

    public IReadOnlyList<PadElement> Elements()
    {
        if (port.Target is not { } target) return [];
        return _looks ? Look(target) : Entries(target);
    }

    private List<PadElement> Entries(PadWorldTarget target)
    {
        const double pitch = PadList.RowHeight + PadList.Gap;
        var entries = port.Entries;
        var width = entries.Select(entry => port.Measure(entry.Text, PadList.TextSize, true) + (entry.Detail.Length > 0 ? Between + port.Measure(entry.Detail, PadList.TextSize, true) : 0)).DefaultIfEmpty(0).Max();
        var box = Box(target, width + 2 * PadPicture.Padding, RowsTop + Lower + entries.Count * pitch - PadList.Gap + Below, entries.Count);
        var elements = Frame(target, box);
        for (var i = 0; i < entries.Count; i++)
            elements.Add(new(IdOf(entries[i].Order), PadElementKind.Entry, new(box.X + Side, box.Y + RowsTop + Lower + i * pitch, box.Width - 2 * Side, PadList.RowHeight), entries[i].Text, PadList.TextSize, "entries") { Detail = entries[i].Detail, Grey = entries[i].Grey });
        return elements;
    }

    private List<PadElement> Look(PadWorldTarget target)
    {
        double Wide(string text) => port.Measure(text, PadList.TextSize, false);
        var width = Inner(target.Lines.Select(line => Wide(line.Text) + Wide(line.Detail) + (line.Text.Length > 0 && line.Detail.Length > 0 ? Between : 0) + 2).DefaultIfEmpty(0).Max());
        // A line of one text is broken where it is too long; one with a value at its right end is not.
        var heights = target.Lines.Select(line => LineGap + (line.Detail.Length > 0 ? PadList.TextSize : PadPicture.TextHeight(line.Text, width, PadList.TextSize, false, port.Measure)) * port.Look.Text + 8).ToArray();
        var box = Box(target, width, RowsTop + Lower + heights.Sum() + Side, -1);
        var elements = Frame(target, box);
        var y = box.Y + RowsTop + Lower;
        for (var i = 0; i < heights.Length; y += heights[i++])
            elements.Add(new("line " + (i + 1), PadElementKind.Label, new(box.X + Side, y, box.Width - 2 * Side, heights[i]), target.Lines[i].Text, PadList.TextSize) { Detail = target.Lines[i].Detail, Role = "number" });
        return elements;
    }

    private double Inner(double wanted) => Math.Clamp(Math.Ceiling(wanted), LeastWidth * port.Look.Text, MostWidth * port.Look.Text);

    private PadBox Box(PadWorldTarget target, double inner, double height, int tall)
    {
        // Other entries, another size: the side is chosen anew.
        if (tall != _tall) { _tall = tall; _plate.Forget(); }
        var box = _plate.Place(Inner(inner) + 2 * Side, height, target.Body, [.. port.KeepInView, .. PadWorldPage.HudPlaces], port.Free);
        return box with { X = Math.Round(box.X), Y = Math.Round(box.Y) };
    }

    private List<PadElement> Frame(PadWorldTarget target, PadBox box) =>
    [
        new("box", PadElementKind.Panel, box),
        new("title", PadElementKind.Title, new(box.X + Side, box.Y + TitleTop, box.Width - 2 * Side, TitleHeight + Lower), target.Name.Length > 0 ? target.Name : "This one", TitleSize),
    ];

    private PadTargetEntry? At(string? focus) => _looks ? null : port.Entries.FirstOrDefault(entry => IdOf(entry.Order) == focus);

    public bool Can(string action, string? focus) => action == PadLayer.Back || At(focus) is { Grey: false };

    public void Do(string action, string? focus)
    {
        if (At(focus) is not { Grey: false } entry) return;
        if (entry.Order == PadTargetOrder.Look) { _looks = true; return; }
        if (port.AttacksNoFoe(entry.Order)) { port.Ask(entry.Order); return; }
        port.OpenMenu(false);
        port.Press(entry.Order);
    }

    public bool GoBack()
    {
        if (!_looks) port.OpenMenu(false);
        else { _looks = false; port.Focus(PadTargetOrder.Look); }
        return true;
    }
}
