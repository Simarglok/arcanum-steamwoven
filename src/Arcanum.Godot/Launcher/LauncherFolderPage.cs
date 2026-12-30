using Arcanum.Presentation.Pad;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>The list of folders over the launcher's lines while a gamepad picks: a button for each row, as large as the 7 inch screen of a handheld needs, and Cancel under them for a finger.</summary>
public partial class LauncherFolderPage : PanelContainer
{
    /// <summary>The sizes at 1920x1080; the text never goes below the floor.</summary>
    private const int Text = 24, TitleText = 30, TextFloor = 18, RowHeight = 56, PageWidth = 1400, PageRows = 10, DragSlack = 24;
    private readonly Label _title, _where, _remark;
    private readonly ScrollContainer _scroll;
    private readonly VBoxContainer _rows = new() { Name = "FolderRows", SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private readonly Button _cancel;
    private LauncherFolderList? _list;
    private Action<string?>? _done;
    private float _scale, _dragged;
    private bool _fingerOnRows;
    private readonly Dictionary<string, StyleBox> _indented = [];

    public LauncherFolderPage() : this(new StyleBoxEmpty()) { }

    public LauncherFolderPage(StyleBox paper)
    {
        (Name, Theme, Visible, MouseFilter) = ("FolderPage", LauncherPanel.FilledFocusTheme(), false, MouseFilterEnum.Stop);
        AddThemeStyleboxOverride("panel", paper);
        Label Line(string name, Color colour) => new() { Name = name, Modulate = colour, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
        _title = Line("FolderTitle", new Color(.15f, .1f, .05f));
        _where = Line("FolderWhere", new Color(.1f, .1f, .1f));
        _remark = Line("FolderRemark", new Color(.45f, .1f, .05f));
        _scroll = new ScrollContainer { Name = "FolderScroll", FollowFocus = true, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = SizeFlags.ExpandFill };
        _scroll.AddChild(_rows);
        _cancel = LauncherPanel.MakeButton("FolderCancel", "Cancel", () => End(null));
        _cancel.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        var lines = new VBoxContainer();
        lines.AddThemeConstantOverride("separation", 8);
        foreach (var control in new Control[] { _title, _where, _scroll, _remark, _cancel }) lines.AddChild(control);
        AddChild(lines);
    }

    /// <summary>The list shown; null while the page is closed.</summary>
    internal LauncherFolderList? List => _list;

    /// <summary>The focus is on Cancel, not on a row.</summary>
    internal bool OnCancel => _list is not null && _cancel.HasFocus();
    /// <summary>The row with the focus; -1 without one.</summary>
    internal int RowInFocus => _list is not null && GetViewport().GuiGetFocusOwner() is { } focus && focus.GetParent() == _rows ? focus.GetIndex() : -1;

    /// <summary>Shows the list until the player picked a path or left it (null).</summary>
    internal void Open(LauncherFolderList list, Action<string?> done)
    {
        (_list, _done) = (list, done);
        Show();
        Fill();
    }

    /// <summary>A finger that moves over the rows moves the list: a button keeps the finger from the scroll box, and the engine scrolls by touch only on some systems.</summary>
    public override void _Input(InputEvent input)
    {
        if (_list is null) return;
        if (input is InputEventScreenDrag { Index: 0 } drag)
        {
            // The scroll bar moves by itself.
            if (!_fingerOnRows) return;
            _dragged += Math.Abs(drag.Relative.Y);
            if (_dragged > DragSlack * _scale) _scroll.ScrollVertical -= (int)Math.Round(drag.Relative.Y);
        }
        else if (input is InputEventScreenTouch { Pressed: true, Index: 0 } touch) (_dragged, _fingerOnRows) = (0, _scroll.GetGlobalRect().HasPoint(touch.Position) && _rows.GetGlobalRect().HasPoint(touch.Position));
        // The mouse's echo of a finger may come after its drag and must not count as a new press.
        else if (input is InputEventJoypadButton { Pressed: true } or InputEventKey { Pressed: true } || input is InputEventMouseButton { Pressed: true } mouse && mouse.Device != (int)InputEvent.DeviceIdEmulation) _dragged = 0;
    }

    /// <summary>One level up; from the top the page closes.</summary>
    internal void Back()
    {
        if (_list is not { } list) return;
        if (list.Back()) Fill(); else End(null);
    }

    /// <summary>A page of rows up or down, for the shoulder buttons.</summary>
    internal void Leap(int by)
    {
        if (_rows.GetChildCount() == 0) return;
        var at = GetViewport().GuiGetFocusOwner() is { } focus && focus.GetParent() == _rows ? focus.GetIndex() : _rows.GetChildCount() - 1;
        _rows.GetChild<Button>(Math.Clamp(at + by * PageRows, 0, _rows.GetChildCount() - 1)).GrabFocus();
    }

    /// <summary>Closes without an answer: the screen under it goes away.</summary>
    internal void Drop() { (_list, _done) = (null, null); Hide(); }

    /// <summary>Lies in the middle of the screen, with the margin of the launcher's lines around it.</summary>
    internal void Place(Vector2 screen, float margin, LauncherLook? television)
    {
        var scale = screen.Y / 1080;
        if (scale != _scale) { _scale = scale; Dress(); }
        var (side, top, foot) = television is { } look ? (look.Px(look.Edge), look.Px(look.Top), look.Px(look.Foot)) : (margin, margin, 3 * margin);
        Size = new(Math.Max(1, Math.Min(PageWidth * Math.Max(1, scale), screen.X - 2 * side)), Math.Max(1, screen.Y - top - foot));
        Position = new((screen.X - Size.X) / 2, top);
    }

    internal void HoldFocus()
    {
        if (GetViewport().GuiGetFocusOwner() is null) FocusRow();
    }

    private void Choose(int row)
    {
        if (_list is not { } list || row >= list.Rows.Count) return;
        if (list.Choose(row) is { } path) End(path); else Fill();
    }

    private void End(string? path)
    {
        var done = _done;
        Drop();
        done?.Invoke(path);
    }

    private void Fill()
    {
        var list = _list!;
        (_title.Text, _where.Text, _remark.Text) = (list.Title, list.Where, list.Remark);
        foreach (var child in _rows.GetChildren()) { _rows.RemoveChild(child); child.QueueFree(); }
        for (var at = 0; at < list.Rows.Count; at++)
        {
            var (row, index) = (list.Rows[at], at);
            var entry = row.Kind is LauncherFolderRowKind.Folder or LauncherFolderRowKind.File;
            // Deferred: the new list frees the button that was pressed. The finger that dragged the list opens nothing where it is lifted.
            var button = LauncherPanel.MakeButton("FolderRow" + at, row.Text, () => { if (_dragged <= DragSlack * _scale) Callable.From(() => Choose(index)).CallDeferred(); });
            (button.Alignment, button.ClipText, button.TextOverrunBehavior) = (HorizontalAlignment.Left, true, TextServer.OverrunBehavior.TrimEllipsis);
            // A name of the disk says what it is by its end: a folder has the stroke.
            if (entry && row.Kind == LauncherFolderRowKind.Folder && list.Folder is not null) button.Text += "/";
            _rows.AddChild(button);
            foreach (var state in new[] { "normal", "hover", "pressed" })
                button.AddThemeStyleboxOverride(state, Indented(button, state));
        }
        for (var at = 0; at < _rows.GetChildCount(); at++)
        {
            var button = _rows.GetChild<Button>(at);
            button.FocusNeighborTop = button.GetPathTo(at == 0 ? button : _rows.GetChild(at - 1));
            button.FocusNeighborBottom = button.GetPathTo(at + 1 < _rows.GetChildCount() ? _rows.GetChild(at + 1) : _cancel);
            button.FocusNeighborLeft = button.FocusNeighborRight = button.GetPathTo(button);
        }
        _cancel.FocusNeighborTop = _cancel.GetPathTo(_rows.GetChildCount() > 0 ? _rows.GetChild(_rows.GetChildCount() - 1) : _cancel);
        Dress();
        _scroll.ScrollVertical = 0;
        FocusRow();
        // The rows have their places only after the layout.
        Callable.From(() => { if (GetViewport()?.GuiGetFocusOwner() is { } focus && focus.GetParent() == _rows) _scroll.EnsureControlVisible(focus); }).CallDeferred();
    }

    // The engine's own look of a row, with the text clear of the frame of the focus.
    private StyleBox Indented(Button button, string state)
    {
        if (_indented.TryGetValue(state, out var known)) return known;
        var style = (StyleBox)button.GetThemeStylebox(state).Duplicate();
        style.ContentMarginLeft = 16;
        return _indented[state] = style;
    }

    private void FocusRow() => (_list is { } list && list.Focus < _rows.GetChildCount() ? _rows.GetChild<Button>(list.Focus) : _cancel).GrabFocus();

    private void Dress()
    {
        if (_scale <= 0) return;
        int Size(int points) => Math.Max(TextFloor, (int)Math.Round(points * _scale));
        foreach (var line in new[] { _where, _remark }) line.AddThemeFontSizeOverride("font_size", Size(Text));
        _title.AddThemeFontSizeOverride("font_size", Size(TitleText));
        foreach (var button in _rows.GetChildren().OfType<Button>().Append(_cancel))
        {
            button.AddThemeFontSizeOverride("font_size", Size(Text));
            button.CustomMinimumSize = new Vector2(button == _cancel ? 200 * _scale : 0, Math.Max(40, RowHeight * _scale));
        }
    }
}
