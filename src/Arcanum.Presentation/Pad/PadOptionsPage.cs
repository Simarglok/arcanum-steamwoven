using System.Globalization;
using Arcanum.Input;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>
/// The options, wherever they were opened from: the pages of the game's window as tabs, each line with all its values in sight, and beside them what the line in focus does. Values, pages and the focus are
/// those of the game's own window. Left and right change the line in focus, and so does A, which goes on to the next value.
/// </summary>
public sealed class PadOptionsPage(IPadMenuPort game, Func<IPadLayers> layers, PadMeasure measure) : IPadPage
{
    public const string Choose = PadMenuPage.Choose, PageBefore = "page before", PageAfter = "page after", Done = "done";
    private const string Option = "option ", Tab = "options page ";
    private const double Left = 96, Top = 184, Wide = 1180, RowHeight = 60, Step = 72, Beside = 1310, BesideWide = 514, Side = 30;

    public PadLayer Layer { get; } = new(PadPages.Options, PadLayer.Row(Choose, "Next value", ControllerButtons.A), PadLayer.Row(PadLayer.Back, "Back", ControllerButtons.B),
        PadLayer.Row(PageBefore, "Previous page", ControllerButtons.LB), PadLayer.Row(PageAfter, "Next page", ControllerButtons.RB)) { CoversWorld = true, StopsWorld = true, Unnamed = [PageBefore, PageAfter] };

    private readonly PadModelFocus _focus = new(layers, PadPages.Options, () => Focused(game.Menu), id => Put(game, id));

    private static AreaMainMenu? Shown(IPadMenuPort game) => game.Menu is { Window: AreaMenuWindow.Options } menu ? menu : null;
    private AreaMainMenu? Open => Shown(game) is { QuitPending: false } menu ? menu : null;

    private static string Id(AreaOptionControl control) => Option + control.Option;
    // The names of the pages are tabs here, so of the window's buttons only the last one is a line.
    private static string? Focused(AreaMainMenu? menu) => menu is null or { OptionsFocus: < 0 } ? null : menu.OptionsFocus < menu.Controls.Count ? Id(menu.Controls[menu.OptionsFocus]) : Done;
    private static int Last(AreaMainMenu menu) => menu.Controls.Count + menu.Shown.Count - 1;

    private static bool Put(IPadMenuPort game, string id)
    {
        if (Shown(game) is not { } menu) return false;
        var at = id == Done ? Last(menu) : Array.FindIndex([.. menu.Controls], control => Id(control) == id);
        if (at < 0) return false;
        game.Run(() => { menu.FocusOn(at); return AreaMenuCommand.Nothing; });
        return true;
    }

    private static AreaMenuButton[] Pages(AreaMainMenu menu) => [.. menu.Shown.Where(button => button.Role == AreaMenuRole.OptionsPage)];

    public IReadOnlyList<PadElement> Elements()
    {
        if (Shown(game) is not { Options: { } values } menu) return [];
        var (controls, pages, texts) = (menu.Controls, Pages(menu), menu.OptionsTexts);
        List<PadElement> elements =
        [
            new("title", PadElementKind.Title, new(Left, 54, PadPicture.Width - 2 * Left, 46), "Options", 34) { Centred = true },
            .. PadPageFrame.Strip("page", new(Left, 106, PadPicture.Width - 2 * Left, 56), [.. pages.Select(page => menu.Texts.Text(page.Message))], Math.Max(0, Array.FindIndex(pages, page => page.Page == menu.Page)),
                ControllerButtons.LB, ControllerButtons.RB, PromptTrigger.None, PromptTrigger.None, measure),
        ];
        for (var i = 0; i < controls.Count; i++)
        {
            var (control, value) = (controls[i], values.Value(controls[i].Option) ?? 0);
            elements.Add(new(Id(control), PadElementKind.Entry, new(Left, Top + i * Step, Wide, RowHeight), texts.Label(control), PadSaveWords.TextSize, "options")
            {
                Values = control.Kind == AreaOptionKind.Slider ? new([string.Create(CultureInfo.InvariantCulture, $"{value} of {control.Max}")], 0) { Part = (double)value / control.Max }
                    : new([.. Enumerable.Range(0, control.Limit + 1).Select(at => texts.Value(control, at))], value),
            });
        }
        elements.Add(new(Done, PadElementKind.Entry, new(Left, 872, 300, 64), menu.Texts.Text(menu.Shown[^1].Message), 26, "options") { Centred = true });
        var held = menu.OptionsFocus >= 0 && menu.OptionsFocus < controls.Count ? controls[menu.OptionsFocus] : null;
        var told = menu.Told;
        if (held is not null)
        {
            var (x, width) = (Beside + Side, BesideWide - 2 * Side);
            elements.Add(new("side", PadElementKind.Panel, new(Beside, Top, BesideWide, 276)));
            elements.Add(new("side title", PadElementKind.Title, new(x, Top + 18, width, 50), texts.Label(held), 34));
            elements.Add(new("says", PadElementKind.Reading, new(x, Top + 76, width, 180), PadOptionWords.Of(held.Option), PadSaveWords.TextSize) { Ink = PadPicture.Dim });
        }
        if (told is not null) elements.Add(new("told", PadElementKind.Label, new(Left + 330, 872, PadPicture.Width - 2 * Left - 330, 64), told, PadSaveWords.TextSize));
        return elements;
    }

    public object? Window => game.Menu?.Window;
    public void OnTop() => _focus.Sync();
    public void Watch(PadFrame frame, double seconds) => _focus.Sync();
    public bool Can(string action, string? focus) => Open is { } menu && (action != Choose || focus == Done || At(menu) is not { Kind: AreaOptionKind.Slider } control || menu.Options?.Value(control.Option) < control.Limit);
    public string Word(PromptEntry row, string? focus) => row.Id == Choose && focus == Done ? "Choose" : row.Text;

    private static AreaOptionControl? At(AreaMainMenu menu) => menu.OptionsFocus >= 0 && menu.OptionsFocus < menu.Controls.Count ? menu.Controls[menu.OptionsFocus] : null;

    public void Do(string action, string? focus)
    {
        if (Open is not { } menu) return;
        _focus.Sync();
        if (focus == Done && action == Choose) Put(game, Done);
        game.Run(() => action switch { PageBefore => menu.TurnPage(-1), PageAfter => menu.TurnPage(1), _ => menu.Confirm() });
        _focus.Sync();
    }

    public bool Move(PadDirection direction, bool again)
    {
        if (Open is not { } menu) return true;
        var by = direction is PadDirection.Up or PadDirection.Left ? -1 : 1;
        if (direction is PadDirection.Left or PadDirection.Right)
        {
            // Held, only a slider goes on; a choice of a few words would only flicker.
            if (At(menu) is { } control && (!again || control.Kind == AreaOptionKind.Slider)) game.Run(() => menu.Change(menu.OptionsFocus, by));
            return true;
        }
        var (now, count) = (Math.Clamp(menu.OptionsFocus, 0, menu.Controls.Count), menu.Controls.Count + 1);
        var to = now + by;
        if (to < 0 || to >= count) { if (again) return true; to = (to + count) % count; }
        game.Run(() => { menu.FocusOn(to == menu.Controls.Count ? Last(menu) : to); return AreaMenuCommand.Nothing; });
        _focus.Sync();
        return true;
    }

    public bool GoBack() { if (Open is { } menu) game.Run(menu.GoBack, cancels: true); return true; }
}
