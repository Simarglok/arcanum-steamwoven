using Arcanum.Input;

namespace Arcanum.Presentation.Pad;

/// <summary>One entry of a <see cref="PadShortListPage"/>: its row and what it does.</summary>
public sealed record PadShortListEntry(PadListRow Row, Action Do);

/// <summary>A short list over the page that asked: the menu of a thing, which hand. A press closes it and then does what the entry says; B closes it.</summary>
/// <param name="choices">The entries now; those that are gone leave the list.</param>
public sealed class PadShortListPage(string id, string title, Func<IReadOnlyList<PadShortListEntry>> choices, IPadLayers layers) : IPadPage
{
    public const string Choose = "choose";
    private const double Width = 900, Side = 40, TitleHeight = 60, Top = 100, Bottom = 32;
    private const int Most = 9;
    private PadList? _list;
    private int _shown;

    public PadLayer Layer { get; } = new(id, PadLayer.Row(Choose, "Choose", ControllerButtons.A), PadLayer.Row(PadLayer.Back, "Back", ControllerButtons.B)) { StopsWorld = true };

    public IReadOnlyList<PadElement> Elements()
    {
        var rows = choices().Select(choice => choice.Row).ToArray();
        var shown = Math.Clamp(rows.Length, 1, Most);
        var list = shown * (PadList.RowHeight + PadList.Gap) - PadList.Gap;
        var (x, y) = ((PadPicture.Width - Width) / 2, Math.Round((PadPicture.Height - Top - list - Bottom) / 2));
        if (_list is null || shown != _shown) (_list, _shown) = (new(id, new(x + Side, y + Top, Width - 2 * Side, list), "Nothing can be done now", () => layers.Held(id)), shown);
        return
        [
            new("box", PadElementKind.Panel, new(x, y, Width, Top + list + Bottom)),
            new("title", PadElementKind.Title, new(x + Side, y + 24, Width - 2 * Side, TitleHeight), title, 34) { Centred = true },
            .. _list.Elements(rows),
        ];
    }

    private PadShortListEntry? At(string? focus) => choices().FirstOrDefault(choice => choice.Row.Id == focus);

    public bool Can(string action, string? focus) => action == PadLayer.Back || At(focus) is { Row.Grey: false };

    public void Do(string action, string? focus)
    {
        if (At(focus) is not { } choice) return;
        layers.Close(id);
        choice.Do();
    }
}
