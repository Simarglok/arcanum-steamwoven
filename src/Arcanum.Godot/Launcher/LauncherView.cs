using Arcanum.Presentation.Launcher;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>What the launcher shows now.</summary>
/// <param name="Tab">The page that is marked above.</param>
/// <param name="Work">An installation, which has the screen to itself.</param>
/// <param name="Said">What the last press did, until the focus moves.</param>
/// <param name="Sides">The signs at the ends of the row of pages; null with a mouse or a finger.</param>
/// <param name="Font">The sample of the page of the fonts.</param>
/// <param name="Leave">Where the button at the bottom right leads, which mouse and finger have on a page below another; empty without it.</param>
internal sealed record LauncherPicture(LauncherPageView Page, LauncherState State, LauncherPage Tab, LauncherWork? Work, LauncherFocus Focus, string Said, IReadOnlyList<LauncherPrompt> Prompts, LauncherSides? Sides, LauncherFontLook? Font, string Leave);

/// <summary>
/// The launcher's screen: the pages above, a list of lines at the left, at the right everything about the line in focus, at the bottom the name of the build and the prompts. It draws what the model gives, keeps a row as
/// long as its line stays, so a press is never lost to a change of the state, and tells which row was pressed or has the focus. The kit changes what its elements are drawn with, not where they stand. (ARC-UI-6744, ARC-UI-6420)
/// </summary>
public partial class LauncherView : Control
{
    private const float HeadHeight = 64, DragSlack = 24, SignLetter = 22;
    private static readonly StyleBoxEmpty Bare = new();
    private readonly HBoxContainer _pages = new() { Name = "Tabs", MouseFilter = MouseFilterEnum.Ignore }, _tabs = new() { Name = "TabRow", MouseFilter = MouseFilterEnum.Ignore };
    private readonly Label _title = new() { Name = "Title", HorizontalAlignment = HorizontalAlignment.Right, MouseFilter = MouseFilterEnum.Ignore }, _heading = Wrapped("Heading"),
        _detailsTitle = Wrapped("DetailsTitle"), _said = Wrapped("Said"), _help = Wrapped("Help"), _count = Wrapped("Count"), _remark = Wrapped("Remark"), _build = Wrapped("BuildInfo"),
        _whole = Wrapped("Whole"), _question = Wrapped("Question"), _where = Wrapped("Where");
    internal readonly ScrollContainer _list = Scroll("List"), _details = Scroll("Details");
    private readonly VBoxContainer _left = new() { Name = "Lines", SizeFlagsHorizontal = SizeFlags.ExpandFill }, _right = new() { Name = "Parts", SizeFlagsHorizontal = SizeFlags.ExpandFill },
        _facts = new() { Name = "Facts" }, _choices = new() { Name = "Choices" },
        _above = new() { Name = "Above", MouseFilter = MouseFilterEnum.Ignore }, _beside = new() { Name = "Beside", MouseFilter = MouseFilterEnum.Ignore };
    private readonly MarginContainer _leftMargins, _rightMargins, _choiceMargins;
    private readonly PanelContainer _panel = new() { Name = "DetailsPanel" };
    private readonly Panel _ground = new() { Name = "Ground", MouseFilter = MouseFilterEnum.Ignore };
    internal readonly LauncherAside _aside = new();
    internal readonly ProgressBar _progress = new() { Name = "Progress", MaxValue = 1, Step = .001, ShowPercentage = false };
    internal readonly HBoxContainer _prompts = new() { Name = "Prompts", MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.End };
    /// <summary>The way out of a page below another, for mouse and finger; the pad has B and the keys Esc.</summary>
    internal readonly LauncherRow _leave;
    private readonly Dictionary<Container, List<LauncherRow>> _rows = [];
    private LauncherLook _look = new(1, 1);
    private LauncherPicture? _shown;
    private (LauncherLook, string)? _promptsDrawn, _factsDrawn, _divided;
    private (LauncherLook, LauncherSides?)? _sidesDrawn;
    private (LauncherFocus, Rect2, Vector2)? _seen;
    private float _dragged;
    private ScrollContainer? _underFinger;

    /// <summary>A row was pressed, by whatever is in hand.</summary>
    internal event Action<LauncherFocus>? Pressed;
    /// <summary>A row has the focus now.</summary>
    internal event Action<LauncherFocus>? Focused;
    /// <summary>The button that leaves a page below another.</summary>
    internal event Action? LeavePressed;

    public LauncherView()
    {
        (Name, MouseFilter, TextureFilter) = ("View", MouseFilterEnum.Ignore, TextureFilterEnum.Linear);
        SetAnchorsPreset(LayoutPreset.FullRect);
        _tabs.Draw += DrawDividers;
        _left.AddChild(_heading);
        _list.AddChild(_leftMargins = LauncherLook.Margins(0, 0, _left));
        foreach (var part in new Control[] { _detailsTitle, _whole, _progress, _count, _remark, _said, _facts, _help, _choiceMargins = LauncherLook.Margins(0, 0, _choices) }) _right.AddChild(part);
        _details.AddChild(_rightMargins = LauncherLook.Margins(0, 0, _right));
        _leftMargins.SizeFlagsHorizontal = _rightMargins.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _details.SizeFlagsVertical = SizeFlags.ExpandFill;
        _beside.AddChild(_aside);
        _beside.AddChild(_details);
        _panel.AddChild(_beside);
        _above.AddChild(_question);
        _above.AddChild(_where);
        _pages.AddChild(_tabs);
        _leave = new LauncherRow(default, LauncherRowKind.Leave, _ => LeavePressed?.Invoke()) { Name = "Leave", Visible = false };
        foreach (var part in new Control[] { _ground, _pages, _title, _above, _list, _panel, _build, _prompts, _leave }) AddChild(part);
    }

    private static Label Wrapped(string name) => new() { Name = name, AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private static ScrollContainer Scroll(string name) => new() { Name = name, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = false };

    /// <summary>Every row that can have the focus now.</summary>
    internal IEnumerable<LauncherRow> Rows => _rows.Values.SelectMany(rows => rows).Where(row => row._button.FocusMode != FocusModeEnum.None && row.IsVisibleInTree());
    internal LauncherRow? Row(LauncherFocus key) => _rows.Values.SelectMany(rows => rows).FirstOrDefault(row => row.Key == key && row._button.FocusMode != FocusModeEnum.None && row.IsVisibleInTree());

    internal Rect2 PromptsArea => _prompts.GetGlobalRect();

    /// <summary>Lays everything out for a window of this size.</summary>
    internal void Place(LauncherLook look, Vector2 size)
    {
        _look = look;
        (_ground.Position, _ground.Size) = (Vector2.Zero, size);
        var (edge, headTop, headHeight, foot) = (look.Px(look.Edge), look.Px(look.Top), look.Px(HeadHeight), look.Px(look.Foot));
        // The tabs are as high as their text needs.
        var top = headTop + Math.Max(headHeight, look.Font(LauncherLook.Label) * 1.4f + look.Px(20)) + look.Px(14);
        var (height, half) = (Math.Max(1, size.Y - top - foot), (size.X - 2 * edge - look.Px(28)) / 2);
        void At(Control part, float x, float y, float width, float tall) => (part.Position, part.Size) = (new Vector2(x, y), new Vector2(width, tall));
        At(_pages, edge, headTop, _pages.GetCombinedMinimumSize().X, 0);
        At(_title, size.X / 2, headTop, size.X / 2 - edge, top - headTop - look.Px(14));
        _title.VerticalAlignment = VerticalAlignment.Center;
        // What a list of folders is asked for stays above it.
        var above = 0f;
        if (_above.Visible) { At(_above, edge, top, half, 0); above = _above.GetCombinedMinimumSize().Y + look.Px(14); }
        // The list reaches a little over the edge of the other parts, where the frame of the focus stands.
        At(_list, edge - look.Px(LauncherLook.Pad), top + above - look.Px(LauncherLook.Pad), half + 2 * look.Px(LauncherLook.Pad), Math.Max(1, height - above) + look.Px(LauncherLook.Pad));
        At(_panel, edge + half + look.Px(28), top, half, height - look.Px(4));
        var leave = _leave.Visible ? _leave.GetCombinedMinimumSize() : Vector2.Zero;
        var wanted = Math.Max(_prompts.GetCombinedMinimumSize().X, leave.X);
        At(_prompts, size.X - edge - wanted, size.Y - foot, wanted, look.Px(look.Strip));
        At(_leave, size.X - edge - leave.X, size.Y - foot + Math.Max(0, look.Px(look.Strip) - leave.Y) / 2, leave.X, leave.Y);
        At(_build, edge, size.Y - foot, Math.Max(1, size.X - 2 * edge - wanted - look.Px(28)), look.Px(look.Strip));
    }

    internal void Show(LauncherPicture picture)
    {
        _shown = picture;
        _ground.AddThemeStyleboxOverride("panel", _look.Part("page") ?? Bare);
        var (page, state, work, focus) = (picture.Page, picture.State, picture.Work, picture.Focus);
        Fill(_tabs, LauncherModel.Tabs.Select(tab => (new LauncherFocus(LauncherSpot.Tab, (int)tab), LauncherRowKind.Tab, new LauncherRowText(LauncherModel.NameOf(tab), Marked: tab == picture.Tab, Off: work is not null), false)));
        foreach (var tab in _rows[_tabs]) (tab._button.Disabled, tab._button.FocusMode) = (work is not null, work is null ? FocusModeEnum.All : FocusModeEnum.None);
        DrawSides(picture.Sides);
        var below = !LauncherModel.Tabs.Contains(page.Page);
        _look.Dress(_title, LauncherLook.Prompt, LauncherLook.Dim, ink: below ? "heading" : null);
        _build.VerticalAlignment = VerticalAlignment.Center;
        _title.Text = below ? LauncherModel.NameOf(page.Page) : LauncherModel.Title;
        _look.Dress(_build, LauncherLook.Build / _look.Text, LauncherLook.Dim); // no matter for reading at a distance, so it leaves its place to the prompts
        _build.Text = state.Build.Text;
        DrawPrompts(picture.Prompts);

        _leave.Visible = picture.Leave.Length > 0;
        _leave.Set(_look, new(picture.Leave));
        _aside.Show(_look, work is null ? page : new(LauncherPage.Play, ""), work is null ? picture.Font : null);
        DrawList(page, state, work, focus);
        DrawDetails(picture);
        Link(page, focus);
    }

    private void DrawList(LauncherPageView page, LauncherState state, LauncherWork? work, LauncherFocus focus)
    {
        _look.Dress(_heading, LauncherLook.Heading, LauncherLook.Light, true, "title");
        _heading.Text = page.Page == LauncherPage.Play && work is null ? page.Heading : "";
        _heading.Visible = _heading.Text.Length > 0;
        _above.Visible = page.Page == LauncherPage.Folders && work is null;
        if (_above.Visible)
        {
            (_question.Text, _where.Text) = (page.Title, LauncherRow.Breaking(page.Heading));
            _look.Dress(_question, LauncherLook.Title, LauncherLook.Light, true, "title");
            _look.Dress(_where, LauncherLook.Label, LauncherLook.Dim);
        }
        var lines = new List<(LauncherFocus, LauncherRowKind, LauncherRowText, bool)>();
        void Add(LauncherFocus key, LauncherRowKind kind, LauncherRowText text) => lines.Add((key, kind, text, false));
        if (work is not null)
        {
            for (var step = 0; step < work.Steps.Count; step++) Add(new(LauncherSpot.Cancel, -1 - step), LauncherRowKind.Step, new(work.Steps[step], step < work.At ? "done" : step == work.At ? "now" : "", Marked: step == work.At, Off: step > work.At, ValueWraps: false));
            if (work.PlayStays && state.Screen.CanPlay) Add(new(LauncherSpot.Play), LauncherRowKind.Play, new("Play"));
            Add(new(LauncherSpot.Cancel), LauncherRowKind.Line, new("Cancel", Off: !work.CanStop));
        }
        else if (page.Page == LauncherPage.Play)
        {
            if (page.CanPlay) Add(new(LauncherSpot.Play), LauncherRowKind.Play, new("Play"));
            for (var at = 0; at < page.Sentences.Count; at++)
                Add(new(LauncherSpot.Sentence, at), LauncherRowKind.Line, new(page.Sentences[at].Text, page.Sentences[at].Action?.Text ?? "", After: page.Sentences[at].Action is not null, ValueWraps: false));
            Add(new(LauncherSpot.Quit), LauncherRowKind.Line, new("Quit"));
        }
        else foreach (var line in page.Lines)
        {
            var key = new LauncherFocus(LauncherSpot.Line, Line: line.Key);
            var values = focus == key && line.Choices.Count > 0;
            Add(key, LauncherRowKind.Line, new(line.Name, line.Refused.Length > 0 ? line.Refused.TrimEnd('.') : line.Value, focus.Line == line.Key && focus.Spot is LauncherSpot.Line or LauncherSpot.Choice or LauncherSpot.Action && focus.Line == line.Key,
                line.Refused.Length > 0, line.Problem, values && line.Step(-1) is not null, values ? line.Step(1) is not null : (line.Opens is not null || line.Leads) && line.Refused.Length == 0));
        }
        Fill(_left, lines);
        _left.AddThemeConstantOverride("separation", (int)_look.Px(LauncherLook.Gap));
        LauncherLook.Margins(_leftMargins, _look.Px(LauncherLook.Pad), _look.Px(LauncherLook.Pad));
        _look.Dress(_list);
    }

    private void DrawDetails(LauncherPicture picture)
    {
        var (page, state, work, focus) = (picture.Page, picture.State, picture.Work, picture.Focus);
        var flat = _look.Box(LauncherLook.Plate, LauncherLook.Border);
        _panel.AddThemeStyleboxOverride("panel", _look.Part("panel", margin: flat.BorderWidthTop + _look.Frame) ?? flat);
        _look.Dress(_details);
        LauncherLook.Margins(_rightMargins, _look.Px(34) - _look.Frame, _look.Px(28) - _look.Frame);
        LauncherLook.Margins(_choiceMargins, _look.Px(4), _look.Px(8));
        _right.AddThemeConstantOverride("separation", (int)_look.Px(20));
        void Say(Label label, string text, float size, Color colour, bool heavy = false, string? ink = null) { (label.Text, label.Visible) = (LauncherRow.Breaking(text), text.Length > 0); _look.Dress(label, size, colour, heavy, ink); }
        Say(_detailsTitle, work?.Title ?? LauncherModel.TitleOf(page, focus), LauncherLook.Title, LauncherLook.Light, true, "title");
        Say(_whole, work is null && focus.Spot is LauncherSpot.Line or LauncherSpot.Choice or LauncherSpot.Action ? page.Line(focus.Line)?.Whole ?? "" : "", LauncherLook.Label, LauncherLook.Light);
        _progress.Visible = work is not null;
        (_progress.Value, _progress.Indeterminate) = (work?.Share ?? 0, work is { Share: null });
        _progress.CustomMinimumSize = new Vector2(0, _look.Px(36));
        _progress.AddThemeStyleboxOverride("background", _look.Box(LauncherLook.Dark, LauncherLook.Dim));
        _progress.AddThemeStyleboxOverride("fill", _look.Box(LauncherLook.Dim, LauncherLook.Dim));
        Say(_count, work?.Count ?? "", LauncherLook.Label, LauncherLook.Light);
        Say(_remark, work?.Remark ?? "", LauncherLook.Help, LauncherLook.Light);
        Say(_said, picture.Said, LauncherLook.Label, page.SaidProblem ? LauncherLook.Red : LauncherLook.Light);
        var facts = work is null && focus.Spot == LauncherSpot.Play;
        DrawFacts(facts ? page.Facts : []);
        var help = LauncherModel.Help(page, state, focus);
        Say(_help, work is not null ? $"{work.Word}\n{help}".TrimEnd() : facts ? "" : picture.Said.Length > 0 && focus.Spot != LauncherSpot.Choice ? "" : help, LauncherLook.Help, LauncherLook.Light);

        var choices = new List<(LauncherFocus, LauncherRowKind, LauncherRowText, bool)>();
        if (work is null && focus.Spot is LauncherSpot.Line or LauncherSpot.Choice or LauncherSpot.Action && page.Line(focus.Line) is { } line)
        {
            for (var at = 0; at < line.Choices.Count; at++)
                choices.Add((new(LauncherSpot.Choice, at, line.Key), LauncherRowKind.Choice, new(line.Choices[at].Name, Marked: at == line.Chosen, Off: line.Refused.Length > 0 || line.Choices[at].Refused.Length > 0), true));
            for (var at = 0; at < line.Actions.Count; at++)
                choices.Add((new(LauncherSpot.Action, at, line.Key), LauncherRowKind.Choice, new(line.Actions[at].Text, Off: line.Refused.Length > 0), false));
            Fill(_choices, choices);
            foreach (var row in _rows[_choices]) (row._button.Disabled, row._button.FocusMode) = (line.Refused.Length > 0, line.Refused.Length > 0 ? FocusModeEnum.None : FocusModeEnum.All);
        }
        else Fill(_choices, choices);
        _choices.AddThemeConstantOverride("separation", (int)_look.Px(LauncherLook.Gap));
        _choiceMargins.Visible = choices.Count > 0;
    }

    /// <summary>What a start takes, as a plain table; nothing in it has the focus.</summary>
    private void DrawFacts(IReadOnlyList<LauncherFact> facts)
    {
        _facts.Visible = facts.Count > 0;
        var drawn = (_look, string.Join('\n', facts));
        if (_factsDrawn == drawn) return;
        _factsDrawn = drawn;
        foreach (var old in _facts.ChildList()) { _facts.RemoveChild(old); old.QueueFree(); }
        _facts.AddThemeConstantOverride("separation", (int)_look.Px(12));
        foreach (var fact in facts)
        {
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", (int)_look.Px(24));
            var (name, value) = (Wrapped("Name"), Wrapped("Value"));
            (name.Text, value.Text, value.HorizontalAlignment, name.SizeFlagsStretchRatio, value.SizeFlagsStretchRatio) = (fact.Name, LauncherRow.Breaking(fact.Value), HorizontalAlignment.Right, 1, 2);
            _look.Dress(name, LauncherLook.Label, LauncherLook.Dim);
            _look.Dress(value, LauncherLook.Label, LauncherLook.Light);
            row.AddChild(name); row.AddChild(value);
            _facts.AddChild(row);
            var rule = new Panel { Name = "Rule", CustomMinimumSize = new Vector2(0, Math.Max(1, _look.Px(2))), MouseFilter = MouseFilterEnum.Ignore };
            rule.AddThemeStyleboxOverride("panel", _look.Part("rule") ?? _look.Box(LauncherLook.Border, LauncherLook.Border, 0));
            _facts.AddChild(rule);
        }
    }

    private void DrawPrompts(IReadOnlyList<LauncherPrompt> prompts)
    {
        var drawn = (_look, string.Join('\n', prompts.Select(prompt => string.Join(' ', prompt.Signs) + "|" + prompt.Text)));
        if (_promptsDrawn == drawn) return;
        _promptsDrawn = drawn;
        foreach (var old in _prompts.ChildList()) { _prompts.RemoveChild(old); old.QueueFree(); }
        _prompts.AddThemeConstantOverride("separation", (int)(_look.Parts is null ? _look.Px(10) : _look.Px(12) * _look.Grown(LauncherPartSize.Prompt)));
        if (_look.Part("prompt", size: LauncherPartSize.Prompt) is { } pill)
        {
            foreach (var prompt in prompts) _prompts.AddChild(Pill(prompt, pill));
            return;
        }
        foreach (var prompt in prompts)
        {
            if (_prompts.GetChildCount() > 0) _prompts.AddChild(new Control { CustomMinimumSize = new Vector2(_look.Px(14), 0), MouseFilter = MouseFilterEnum.Ignore });
            foreach (var sign in prompt.Signs) _prompts.AddChild(Sign(sign, LauncherPartSize.Prompt));
            var text = new Label { Name = "Word", Text = prompt.Text, VerticalAlignment = VerticalAlignment.Center, SizeFlagsVertical = SizeFlags.Fill, MouseFilter = MouseFilterEnum.Ignore };
            _look.Dress(text, LauncherLook.Prompt, LauncherLook.Light);
            _prompts.AddChild(text);
        }
    }

    /// <summary>A prompt on a plate of its own, which holds its signs and its word and grows with them.</summary>
    private PanelContainer Pill(LauncherPrompt prompt, StyleBox box)
    {
        float Part(float units) => _look.Px(units) * _look.Grown(LauncherPartSize.Prompt);
        var (pill, parts) = (new PanelContainer { Name = "Prompt", CustomMinimumSize = new Vector2(0, _look.Tall(48, 60, LauncherPartSize.Prompt)), SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore }, new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore });
        pill.AddThemeStyleboxOverride("panel", box);
        parts.AddThemeConstantOverride("separation", (int)Part(4));
        foreach (var sign in prompt.Signs) parts.AddChild(Sign(sign, LauncherPartSize.Prompt));
        var text = new Label { Name = "Word", Text = prompt.Text, VerticalAlignment = VerticalAlignment.Center, SizeFlagsVertical = SizeFlags.Fill, MouseFilter = MouseFilterEnum.Ignore };
        _look.Dress(text, LauncherLook.Prompt, LauncherLook.Light);
        var word = LauncherLook.Margins(0, 0, text);
        (float Left, float Right) room = (Part(5), Part(18));
        word.AddThemeConstantOverride("margin_left", (int)room.Left);
        word.AddThemeConstantOverride("margin_right", (int)room.Right);
        parts.AddChild(word);
        var inside = LauncherLook.Margins(0, 0, parts);
        inside.AddThemeConstantOverride("margin_left", (int)Part(4));
        pill.AddChild(inside);
        return pill;
    }

    /// <summary>A button of the pad or a key, on its disc of the kit.</summary>
    private PanelContainer Sign(string text, StyleBox disc, LauncherPartSize size)
    {
        float Part(float units) => _look.Px(units) * _look.Grown(size);
        var (one, letter) = (text.Length <= 1, new Label { Name = "Letter", Text = text, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore });
        _look.Dress(letter, SignLetter * _look.Grown(size) / _look.Text, LauncherLook.Dark, true, "sign"); // as large as its disc has room for
        var high = _look.Tall(40, 48, size);
        var plate = new PanelContainer { CustomMinimumSize = new Vector2(one ? high : Part(56), high), SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
        plate.AddThemeStyleboxOverride("panel", disc);
        // The middle of a capital stands in the middle of the disc; a room on one side alone moves it by the half of it.
        var (room, lower) = (LauncherLook.Margins(one ? 0 : Part(10), 0, letter), _look.Lower(SignLetter * _look.Grown(size) / _look.Text, high));
        room.AddThemeConstantOverride(lower > 0 ? "margin_top" : "margin_bottom", 2 * Math.Abs(lower));
        plate.AddChild(room);
        return plate;
    }

    /// <summary>A button of the pad or a key, in its frame.</summary>
    private PanelContainer Sign(string text, LauncherPartSize size)
    {
        if (_look.Part("sign", size: size) is { } disc) return Sign(text, disc, size);
        var letter = new Label { Text = text, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
        _look.Dress(letter, LauncherLook.Prompt, LauncherLook.Light, true);
        var side = _look.Font(LauncherLook.Prompt) * 1.5f;
        var plate = new PanelContainer { CustomMinimumSize = new Vector2(side, side), SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
        plate.AddThemeStyleboxOverride("panel", _look.Box(Colors.Transparent, LauncherLook.Light, 3, 12));
        plate.AddChild(LauncherLook.Margins(_look.Px(8), 0, letter));
        return plate;
    }

    /// <summary>The signs at the two ends of the pages. One that leads nowhere keeps its place, so the pages do not move while they are turned.</summary>
    private void DrawSides(LauncherSides? sides)
    {
        foreach (var row in new[] { _pages, _tabs }) row.AddThemeConstantOverride("separation", (int)_look.Px(8));
        if (_sidesDrawn == (_look, sides)) return;
        _sidesDrawn = (_look, sides);
        foreach (var old in _pages.ChildList().Where(old => old != _tabs)) { _pages.RemoveChild(old); old.QueueFree(); }
        if (sides is null) return;
        foreach (var (name, text, leads, first) in new[] { ("Before", sides.Before, sides.Back, true), ("After", sides.After, sides.On, false) })
        {
            var sign = Sign(text, LauncherPartSize.Side);
            (sign.Name, sign.Modulate) = (name, leads ? Colors.White : Colors.Transparent);
            _pages.AddChild(sign);
            if (first) _pages.MoveChild(sign, 0);
        }
    }

    /// <summary>A line between two pages beside each other, where neither is chosen or in focus.</summary>
    private void DrawDividers()
    {
        if (_look.Part("divider") is not { } divider || !_rows.TryGetValue(_tabs, out var tabs)) return;
        foreach (var (one, other) in tabs.Zip(tabs.Skip(1)))
            if (!one.Text.Marked && !other.Text.Marked && !one.Focused && !other.Focused)
                _tabs.DrawStyleBox(divider, new Rect2((one.Position.X + one.Size.X + other.Position.X - _look.Px(9)) / 2, one.Position.Y + _look.Px(12), _look.Px(9), one.Size.Y - _look.Px(24)));
    }

    /// <summary>The rows of a box as they are now. A row stays the same control as long as its key stays.</summary>
    private void Fill(Container box, IEnumerable<(LauncherFocus Key, LauncherRowKind Kind, LauncherRowText Text, bool Dotted)> wanted)
    {
        if (!_rows.TryGetValue(box, out var had)) _rows[box] = had = [];
        var known = had.ToDictionary(row => row.Key);
        var now = new List<LauncherRow>();
        foreach (var (key, kind, text, dotted) in wanted)
        {
            if (!known.TryGetValue(key, out var row)) box.AddChild(row = new LauncherRow(key, kind, Press, at => Focused?.Invoke(at)) { Name = $"{key.Spot}{(key.Line.Id is var id && key.Spot is LauncherSpot.Line or LauncherSpot.Choice or LauncherSpot.Action ? id.ToString() + key.Line.Number + "_" : "")}{key.At}", Dotted = dotted });
            row.Set(_look, text);
            now.Add(row);
        }
        foreach (var gone in had.Except(now)) { box.RemoveChild(gone); gone.QueueFree(); }
        var first = box.GetChildCount() - now.Count; // what stands before the rows, as the heading does
        for (var at = 0; at < now.Count; at++) if (now[at].GetIndex() != first + at) box.MoveChild(now[at], first + at);
        _rows[box] = now;
    }

    private void Press(LauncherFocus key)
    {
        if (_dragged > _look.Px(DragSlack)) return; // the finger that moved the list opens nothing where it is lifted
        Pressed?.Invoke(key);
    }

    /// <summary>Where the arrows and the cross lead: along the tabs, down into the list, along it, and from a line whose value they do not change to its presses at the right; left leads back.</summary>
    private void Link(LauncherPageView page, LauncherFocus focus)
    {
        var tabs = _rows[_tabs];
        var lines = _rows[_left].Where(row => row._button.FocusMode != FocusModeEnum.None).ToArray();
        var choices = _rows[_choices].Where(row => row._button.FocusMode != FocusModeEnum.None).ToArray();
        static void To(LauncherRow from, Side side, LauncherRow? to) => from._button.SetFocusNeighbor(side, from._button.GetPathTo((to ?? from)._button));
        var tab = tabs.Find(row => row.Text.Marked && row._button.FocusMode != FocusModeEnum.None);
        var current = lines.FirstOrDefault(row => row.Key.Spot == LauncherSpot.Line && row.Key.Line == focus.Line);
        LinkTabs(lines.FirstOrDefault()?._button);
        for (var at = 0; at < lines.Length; at++)
        {
            To(lines[at], Side.Top, at > 0 ? lines[at - 1] : tab); To(lines[at], Side.Bottom, at + 1 < lines.Length ? lines[at + 1] : null);
            To(lines[at], Side.Left, null); To(lines[at], Side.Right, lines[at] == current ? choices.FirstOrDefault() : null);
        }
        for (var at = 0; at < choices.Length; at++)
        {
            To(choices[at], Side.Top, at > 0 ? choices[at - 1] : null); To(choices[at], Side.Bottom, at + 1 < choices.Length ? choices[at + 1] : null);
            To(choices[at], Side.Left, current); To(choices[at], Side.Right, null);
        }
    }

    private void LinkTabs(Control? under)
    {
        var tabs = _rows[_tabs].ConvertAll(row => row._button);
        for (var at = 0; at < tabs.Count; at++)
            foreach (var (side, to) in new (Side, Control)[] { (Side.Left, tabs[Math.Max(0, at - 1)]), (Side.Right, tabs[Math.Min(tabs.Count - 1, at + 1)]), (Side.Top, tabs[at]), (Side.Bottom, under ?? tabs[at]) })
                tabs[at].SetFocusNeighbor(side, tabs[at].GetPathTo(to));
    }

    /// <summary>The focus goes to the row above or below; a held direction does not leave the list for the pages.</summary>
    internal void Step(Side side)
    {
        if (GetViewport().GuiGetFocusOwner() is Button from && from.FindValidFocusNeighbor(side) is Button to && to.GetParent() is LauncherRow row && (row.Key.Spot == LauncherSpot.Tab) == (((LauncherRow)from.GetParent()).Key.Spot == LauncherSpot.Tab)) to.GrabFocus();
    }

    /// <summary>In every frame: the row in focus is whole in view, once after each change of it, of the rows or of the window, so the player's own scrolling stays.</summary>
    internal void KeepInSight()
    {
        _aside.Follow();
        var divided = (_look, string.Join(' ', _rows.GetValueOrDefault(_tabs, []).Select(tab => $"{tab.Position.X} {tab.Size.X} {tab.Size.Y} {tab.Text.Marked || tab.Focused}")));
        if (_divided != divided) { _divided = divided; _tabs.QueueRedraw(); }
        if (_shown is null || Row(_shown.Focus) is not { Focused: true } row) return;
        var scroll = _rows[_choices].Contains(row) ? _details : _rows[_left].Contains(row) ? _list : null;
        if (scroll is null) return;
        var inside = new Rect2(row.GetGlobalRect().Position - scroll.GlobalPosition + new Vector2(0, scroll.ScrollVertical), row.Size);
        if (_seen == (row.Key, inside, scroll.Size)) return;
        var room = _look.Px(LauncherLook.Pad);
        if (_seen?.Item1 is { Spot: not LauncherSpot.Choice and not LauncherSpot.Action } && scroll == _details) _details.ScrollVertical = 0;
        _seen = (row.Key, inside, scroll.Size);
        // The first line shows what stands above it too.
        if (scroll == _list && row == _rows[_left].Find(line => line._button.FocusMode != FocusModeEnum.None)) { scroll.ScrollVertical = 0; if (inside.End.Y + room <= scroll.Size.Y) return; }
        if (inside.Position.Y - room < scroll.ScrollVertical) scroll.ScrollVertical = (int)Math.Floor(inside.Position.Y - room);
        else if (inside.End.Y + room > scroll.ScrollVertical + scroll.Size.Y) scroll.ScrollVertical = (int)Math.Min(Math.Ceiling(inside.End.Y + room - scroll.Size.Y), Math.Floor(inside.Position.Y)); // the room below never cuts the top of a line as high as the list
    }

    /// <summary>Details longer than their place are read with the right stick; the focus stays where it is.</summary>
    /// <param name="by">How far the stick is pushed, down as 1, times the seconds.</param>
    internal void Read(double by)
    {
        _reads += by * _look.Px(900);
        var whole = (int)_reads;
        _reads -= whole;
        _details.ScrollVertical += whole;
    }
    private double _reads;

    /// <summary>Another folder: its list begins at the top, or at the row that has the focus.</summary>
    internal void ListFromTop() => (_list.ScrollVertical, _seen) = (0, null);

    /// <summary>The details of another line begin at their top.</summary>
    internal void DetailsFromTop() => _details.ScrollVertical = 0;

    /// <summary>A finger that moves over a list moves it: the engine scrolls by touch only on some systems.</summary>
    public override void _Input(InputEvent input)
    {
        if (!IsVisibleInTree()) return;
        if (input is InputEventScreenDrag { Index: 0 } drag)
        {
            _dragged += Math.Abs(drag.Relative.Y);
            if (_underFinger is { } scroll && _dragged > _look.Px(DragSlack)) scroll.ScrollVertical -= (int)Math.Round(drag.Relative.Y);
        }
        else if (input is InputEventScreenTouch { Pressed: true, Index: 0 } touch)
        {
            _dragged = 0;
            // Only a row keeps the finger from the list; the bar and the free places move it by themselves.
            var row = Rows.FirstOrDefault(row => row.GetGlobalRect().HasPoint(touch.Position));
            _underFinger = row is null || _rows[_tabs].Contains(row) ? null : _rows[_choices].Contains(row) ? _details : _list;
        }
        // The mouse's echo of a finger may come after its drag and is no new press.
        else if (input is InputEventJoypadButton { Pressed: true } or InputEventKey { Pressed: true } || input is InputEventMouseButton { Pressed: true } mouse && mouse.Device != (int)InputEvent.DeviceIdEmulation) _dragged = 0;
    }
}
