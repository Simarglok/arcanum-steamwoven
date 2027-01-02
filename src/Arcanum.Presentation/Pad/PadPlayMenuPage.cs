using Arcanum.Input;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>
/// The game menu in play: its lines, and beside the three that save or load a panel with what the line leads to and the last save. The lines, their order and the focus are those of the game's own
/// menu. The world stands shaded behind it; where a window of the original's would stand there, the ground of a page does.
/// </summary>
public sealed class PadPlayMenuPage(IPadMenuPort game, Func<IPadLayers> layers) : IPadPage
{
    public const string Choose = PadMenuPage.Choose;
    private const string Line = "line ";
    private const double Left = 96, Top = 190, Wide = 560, Side = 30, RowsTop = 92, RowHeight = 60, Step = 68, Least = 530, Beside = Left + Wide + 40, FadeSeconds = .16;

    private static PadLayer Made(bool covers) => new(PadPages.PlayMenu, PadLayer.Row(Choose, "Choose", ControllerButtons.A), PadLayer.Row(PadLayer.Back, "Back", ControllerButtons.B)) { StopsWorld = true, CoversWorld = covers };
    private readonly PadLayer _over = Made(false), _covers = Made(true);
    public PadLayer Layer => game.Menu is not null && game.WindowBehind ? _covers : _over;

    private readonly PadModelFocus _focus = new(layers, PadPages.PlayMenu, () => game.Menu is { Focus: >= 0 } menu && menu.Focus < menu.Shown.Count ? Id(menu.Shown[menu.Focus]) : null, id => Put(game, id));
    // The line whose panel stands there or goes, whether it stands, and since when.
    private (AreaMenuRole Role, bool Stands, double Since) _panel;

    private static string Id(AreaMenuButton button) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Line}{button.Message}");

    private static bool Put(IPadMenuPort game, string id)
    {
        if (game.Menu is not { } menu || Array.FindIndex([.. menu.Shown], button => Id(button) == id) is var at && at < 0) return false;
        game.Run(() => { menu.FocusOn(at); return AreaMenuCommand.Nothing; });
        return true;
    }

    private AreaMainMenu? Open => game.Menu is { QuitPending: false } menu ? menu : null;

    /// <summary>What the line leads to; null for one that says enough by its name.</summary>
    private static string? Tells(AreaMenuRole role) => role switch
    {
        AreaMenuRole.QuickSave => "Saves at once, in one step.", AreaMenuRole.SaveGame => "A new save, or over an old one.", AreaMenuRole.LoadGame => "What was not saved is lost.", _ => null,
    };

    public IReadOnlyList<PadElement> Elements()
    {
        if (game.Menu is not { } menu) return [];
        var lines = menu.Shown;
        var high = Math.Max(RowsTop + lines.Count * Step - (Step - RowHeight) + 32, lines.Any(line => Tells(line.Role) is not null) ? Least : 0);
        List<PadElement> elements =
        [
            new("box", PadElementKind.Panel, new(Left, Top, Wide, high)),
            new("title", PadElementKind.Title, new(Left + Side, Top + 20, Wide - 2 * Side, 50), "Menu", 34),
            .. lines.Select((line, i) => new PadElement(Id(line), PadElementKind.Entry, new(Left + Side, Top + RowsTop + i * Step, Wide - 2 * Side, RowHeight), menu.Texts.Text(line.Message), 26, "lines")),
        ];
        if (menu.Notice is { Length: > 0 } notice) elements.Add(new("notice", PadElementKind.Label, new(Left, Top + high + 20, PadPicture.Width - 2 * Left, 76), notice, PadSaveWords.TextSize) { Ink = PadPicture.Red });
        if (menu.Focus >= 0 && menu.Focus < lines.Count) elements.AddRange(Panel(lines[menu.Focus].Role, menu, high));
        return elements;
    }

    // The panel comes and goes with the line in focus; the one that goes still tells what it told.
    private IEnumerable<PadElement> Panel(AreaMenuRole now, AreaMainMenu menu, double high)
    {
        var stands = Tells(now) is not null;
        if (stands != _panel.Stands) _panel = (stands ? now : _panel.Role, stands, game.Seconds); else if (stands) _panel.Role = now;
        var gone = game.Moves ? Math.Clamp((game.Seconds - _panel.Since) / FadeSeconds, 0, 1) : 1;
        var strength = stands ? gone : 1 - gone;
        if (strength <= 0 || Tells(_panel.Role) is not { } says || menu.Shown.FirstOrDefault(line => line.Role == _panel.Role) is not { } told) return [];
        var (x, width, text) = (Beside + Side, PadPicture.Width - Left - Beside - 2 * Side, PadSaveWords.TextSize);
        List<PadElement> elements =
        [
            new("side", PadElementKind.Panel, new(Beside, Top, PadPicture.Width - Left - Beside, high)),
            new("side title", PadElementKind.Title, new(x, Top + 20, width, 50), menu.Texts.Text(told.Message), 34),
            new("says", PadElementKind.Label, new(x, Top + 74, width, PadSaveWords.Line), says, text) { Ink = PadPicture.Dim },
        ];
        if (game.LastSave is { } last)
        {
            var picture = PadSaveWords.Picture(last, x, Top + 126, 190);
            var at = picture.Box.Right + Side;
            elements.Add(picture);
            elements.Add(new("last", PadElementKind.Label, new(at, Top + 126, x + width - at, PadSaveWords.Line), "The last save", text) { Ink = PadPicture.Dim });
            elements.Add(new("last name", PadElementKind.Reading, new(at, Top + 166, x + width - at, 140), AreaSaveList.Title(last), text) { Strong = true });
            elements.AddRange(PadSaveWords.Facts(last, x, Top + 336, width));
        }
        else elements.Add(new("last", PadElementKind.Label, new(x, Top + 126, width, PadSaveWords.Line), "There is no save yet.", text));
        return strength >= 1 ? elements : elements.Select(element => element with { Strength = strength });
    }

    public object? Window => game.Menu?.Window;
    public void OnTop() => _focus.Sync();
    public void Watch(PadFrame frame, double seconds) => _focus.Sync();
    public bool Can(string action, string? focus) => Open is not null;
    public void Do(string action, string? focus) { if (Open is { } menu) { _focus.Sync(); game.Run(menu.Confirm); } }

    public bool Move(PadDirection direction, bool again)
    {
        if (Open is { } menu && direction is PadDirection.Up or PadDirection.Down) game.Run(() => { menu.Move(direction == PadDirection.Up ? -1 : 1, round: !again); return AreaMenuCommand.Nothing; });
        _focus.Sync();
        return true;
    }

    public bool GoBack() { if (Open is { } menu) game.Run(menu.GoBack, cancels: true); return true; }
}
