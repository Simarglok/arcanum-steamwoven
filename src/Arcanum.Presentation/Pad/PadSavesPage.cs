using System.Globalization;
using Arcanum.Input;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>The saves, to save or to load: the list, and beside it the picture and the facts of the chosen one. The rows and the choice are those of the game's own window.</summary>
public sealed class PadSavesPage : IPadPage
{
    public const string Choose = "choose", Delete = "delete", Name = "name";
    private const string New = "new save", Save = "save ";
    private const int OneLine = 40;
    private const double Left = 96, Top = 140, Wide = 800, High = 800, Beside = 936, Side = 30;

    private readonly IPadMenuPort _game;
    private readonly PadSaveName _name;
    private readonly PadModelFocus _focus;
    private readonly PadList _list;

    public PadSavesPage(IPadMenuPort game, PadSaveName name, Func<IPadLayers> layers)
    {
        (_game, _name) = (game, name);
        _focus = new(layers, PadPages.Saves, () => game.Saves is { Selected: >= 0 } saves ? Id(saves, saves.Selected) : null, Put);
        _list = new("saves", new(Left, Top, Wide, High), "There is no save yet.", () => layers().Held(PadPages.Saves));
    }

    public PadLayer Layer { get; } = new(PadPages.Saves, PadLayer.Row(Choose, "Load", ControllerButtons.A), PadLayer.Row(Delete, "Delete", ControllerButtons.X),
        PadLayer.Row(Name, "Type a name", ControllerButtons.Y), PadLayer.Row(PadLayer.Back, "Back", ControllerButtons.B)) { CoversWorld = true, StopsWorld = true };

    private AreaSaveList? Open => _game.Saves is { Prompt: AreaSavePrompt.None } saves ? saves : null;

    private static string Id(AreaSaveList saves, int row) => saves.Mode == AreaSaveListMode.Save ? row == 0 ? New : Save + saves.Entries[row - 1].Name : Save + saves.Entries[row].Name;

    private bool Put(string id)
    {
        if (Open is not { } saves || Enumerable.Range(0, saves.RowCount).FirstOrDefault(row => Id(saves, row) == id, -1) is var at && at < 0) return false;
        if (at != saves.Selected) _game.Run(() => { saves.Select(at); return AreaSaveCommand.Nothing; });
        return true;
    }

    public IReadOnlyList<PadElement> Elements()
    {
        if (_game.Saves is not { } saves) return [];
        var saving = saves.Mode == AreaSaveListMode.Save;
        var typed = string.IsNullOrWhiteSpace(saves.Description) ? null : saves.Description;
        var rows = Enumerable.Range(0, saves.RowCount).Select(row => saving && row == 0 ? new PadListRow(New, typed ?? "New save") : new(Id(saves, row), AreaSaveList.Title(saves.Entries[saving ? row - 1 : row]))).ToArray();
        List<PadElement> elements =
        [
            new("title", PadElementKind.Title, new(Left, 60, 900, 48), saving ? "Save Game" : "Load Game", 34),
            new("count", PadElementKind.Label, new(1224, 60, 600, 48), TextSize: PadSaveWords.TextSize) { Detail = string.Create(CultureInfo.InvariantCulture, $"{saves.Entries.Count} {(saves.Entries.Count == 1 ? "save" : "saves")}"), Ink = PadPicture.Dim },
            .. _list.Elements(rows),
        ];
        var (x, width) = (Beside + Side, PadPicture.Width - Left - Beside - 2 * Side);
        List<PadElement> panel = [];
        if (saves.SelectedEntry is { } entry)
        {
            var picture = PadSaveWords.Picture(entry, x, Top + Side, 400);
            panel.Add(picture with { Box = picture.Box with { X = x + Math.Round((width - picture.Box.Width) / 2) } });
            // A short name takes one line, and the facts follow it at once.
            var (title, high) = (AreaSaveList.Title(entry), 52d);
            if (title.Length > OneLine) high = 92;
            panel.Add(new("name", PadElementKind.Title, new(x, Top + 444, width, high), title, 34));
            panel.AddRange(PadSaveWords.Facts(entry, x, Top + 444 + high + 12, width));
        }
        else if (saves.Selected == 0 && saving)
        {
            panel.Add(new("name", PadElementKind.Title, new(x, Top + 20, width, 92), typed ?? "New save", 34));
            panel.Add(new("says", PadElementKind.Reading, new(x, Top + 124, width, 2 * PadSaveWords.Line), typed is null ? "Without a name it is listed by its number." : "A new save under this name.", PadSaveWords.TextSize) { Ink = PadPicture.Dim });
            if (_game.Now is { } now) panel.AddRange(PadSaveWords.Facts(now, x, Top + 206, width));
        }
        if (_game.SavesTell is { Length: > 0 } tells) panel.Add(new("tells", PadElementKind.Reading, new(x, Top + High - 76, width, 60), tells, PadSaveWords.TextSize) { Ink = PadPicture.Red });
        if (panel.Count > 0) elements.AddRange([new("side", PadElementKind.Panel, new(Beside, Top, PadPicture.Width - Left - Beside, High)), .. panel]);
        return elements;
    }

    public void OnTop() => _focus.Sync();
    public void Watch(PadFrame frame, double seconds) { if (Open is not null) _focus.Sync(); }

    public bool Can(string action, string? focus) => Open is { } saves && action switch { Choose => saves.Selected >= 0, Delete => saves.SelectedEntry is not null, Name => _name.CanBegin, _ => true };

    public string Word(PromptEntry row, string? focus) => row.Id == Choose && Open is { Mode: AreaSaveListMode.Save } ? "Save" : row.Text;

    public void Do(string action, string? focus)
    {
        if (Open is not { } saves) return;
        _focus.Sync();
        if (action == Name) _name.Begin(); else _game.Run(action == Delete ? saves.RequestDelete : saves.Confirm);
    }

    public bool Move(PadDirection direction, bool again)
    {
        if (Open is { } saves && direction is PadDirection.Up or PadDirection.Down) _game.Run(() => { saves.Move(direction == PadDirection.Up ? -1 : 1); return AreaSaveCommand.Nothing; });
        _focus.Sync();
        return true;
    }

    public bool GoBack() { if (Open is not null) _game.LeaveSaves(); return true; }
}
