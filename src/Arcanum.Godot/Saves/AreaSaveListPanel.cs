using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-010 save and load window: the save list of <see cref="AreaSaveList"/> as a scrolled list (the auto slot first, then newest
/// first), the selected save's details and preview, a description field (save mode), and Save/Load, Delete and Close buttons; a
/// question (overwrite, delete) shows Yes and No. The app owns the state and rebuilds the window after every change.
/// ARC-UI-062: with the game's art (<see cref="SetArt"/>) the window is drawn in the original's look (<see cref="AreaSaveListArtView"/>)
/// and the description is typed into the new-save row; ARC-UI-3503: the bottom strip's middle box is the original's message window with
/// the buttons' hints; PROJECT: a refusal's notice is written there too (a question is the original's dialog box). ARC-UI-067: the selected save's info
/// display over the preview (its texts, its portrait from <see cref="PortraitSource"/>).
/// </summary>
public partial class AreaSaveListPanel : CanvasLayer
{
    private PanelContainer _panel = null!;
    private Label _header = null!;
    internal ItemList _rows = null!;
    private LineEdit _description = null!;
    private Label _detail = null!;
    internal TextureRect _preview = null!;
    internal Label _notice = null!;
    private Button _confirm = null!;
    private Button _delete = null!;
    private Button _close = null!;
    private HBoxContainer _question = null!;
    private Label _hint = null!;
    // ARC-UI-2968: in the original's look the notice and the Yes/No question are drawn with the original's text font (art 229) and the
    // original's dialog box, on the plate (children of the art view, so on its scale); the Labels and Buttons above only hold the state
    // (and are the diagnostic window's). ARC-UI-3503: the box is the original's bottom message window, which shows a button's hint
    // (MW32); the selected save's details show in the preview, as the original's.
    internal AreaArtParagraph _noticeArt = null!;
    internal MenuMessageWindow _message = null!;
    internal AreaMessageLogView _messageView => _message._view;
    internal AreaDialogBoxView _dialog = null!;
    private AreaTextFonts? _fonts;
    private static readonly (byte R, byte G, byte B) NoticeColour = (255, 153, 102);
    // ARC-UI-4926: the text starts TextInset px below the frame's top edge, and the fallback Yes/No row ends RowInset px above its bottom edge.
    private const int TextInset = 9, RowInset = 14;
    private const int BoxLeft = 208, BoxTop = AreaSaveListArtLayout.BottomStripTop + 49 + TextInset, BoxWidth = 384, BoxHeight = AreaSaveListArtLayout.ScreenHeight - BoxTop - 3;
    private HBoxContainer _buttons = null!;
    private Control _body = null!;
    private Control _contents = null!;
    internal AreaSaveListArtView _art = null!;
    internal SteamwovenColumnSidesView _sides = null!;
    private StyleBoxFlat _panelStyle = null!;
    private string _newSaveLabel = AreaSaveListArtContent.ProjectNewSaveLabel;
    private IReadOnlyDictionary<int, string> _storyTexts = new Dictionary<int, string>();
    private bool _binding;
    private bool _artLook;
    private (string Name, DateTime Saved)? _previewOf;
    /// <summary>ARC-UI-5598 (ledger ALP16): whether a held scroll track pages back past the pointer (the Original rules), read at each repeat.</summary>
    public Func<bool>? HeldListPressRepeats { get; set; }
    public event Action<int>? RowRequested;
    public event Action<int>? RowActivated;
    public event Action? ConfirmRequested;
    public event Action? DeleteRequested;
    public event Action<bool>? AnswerRequested;
    public event Action? CloseRequested;
    public event Action<string>? DescriptionChanged;
    /// <summary>ARC-UI-062: an art button's interface sound (GB7).</summary>
    public event Action<int>? SoundRequested;
    public bool IsOpen => Visible;
    /// <summary>ARC-UI-067: a portrait id's small image (null when it does not read).</summary>
    public Func<int, Texture2D?>? PortraitSource { get; set; }
    /// <summary>True while the window shows the original's look.</summary>
    public bool ArtMode => IsOpen && _art.Visible;
    /// <summary>What the message window tells now, such as why a save failed; null when nothing. The hint at a button under the mouse is none.</summary>
    internal string? Tells => _message.Log.Shown is { Kind: not AreaMessageKind.Hover } told ? told.Title : null;
    /// <summary>The list in the original's picture, and whether its message window tells something; null without that picture.</summary>
    internal (Control Picture, bool Tells)? StripScreen => ArtMode ? (_art, _message.Log.Shown is not null || _noticeArt.LineCount > 0) : null;
    /// <summary>True while the description field has the keyboard (typed keys go to it, not to the list).</summary>
    public bool TypingDescription => IsOpen && _description.Visible && _description.HasFocus();
    internal void EmitRowActivatedForSelfTest(int row) => RowActivated?.Invoke(row);
    internal void EmitCloseRequestedForSelfTest() => CloseRequested?.Invoke();

    public override void _Ready()
    {
        Layer = 4;
        _panel = new PanelContainer { Name = "AreaSaveList", MouseFilter = Control.MouseFilterEnum.Stop };
        _panelStyle = new StyleBoxFlat
        {
            BgColor = new Color(232 / 255f, 222 / 255f, 196 / 255f, .97f),
            ContentMarginLeft = 16, ContentMarginRight = 16, ContentMarginTop = 12, ContentMarginBottom = 12,
        };
        _panel.AddThemeStyleboxOverride("panel", _panelStyle);
        // ARC-UI-2891: with the column option the list's 800 × 600 screen fills the window's height and the rest is black.
        _sides = new SteamwovenColumnSidesView();
        AddChild(_sides);
        _art = new AreaSaveListArtView();
        _art.HeldListPressRepeats = () => HeldListPressRepeats?.Invoke() == true;
        _art.RowPicked += row => RowRequested?.Invoke(row);
        _art.ButtonPressed += button =>
        {
            switch (button)
            {
                case AreaSaveListArtButton.Confirm: ConfirmRequested?.Invoke(); break;
                case AreaSaveListArtButton.Delete: DeleteRequested?.Invoke(); break;
                default: CloseRequested?.Invoke(); break;
            }
        };
        _art.SoundRequested += id => SoundRequested?.Invoke(id);
        _art.HintChanged += message => HintRequested?.Invoke(message);
        // ARC-UI-3503 (MW33): the bottom message window at the strip's origin of the 800 × 600 screen, as the creation windows' (ARC-UI-3120).
        _message = new MenuMessageWindow { Name = "SaveListMessageHost", KitFrame = () => _art._kit.Active };
        _noticeArt = new AreaArtParagraph { Name = "SaveNoticeArt", Position = new(BoxLeft, BoxTop), WrapWidth = BoxWidth, Room = BoxHeight };
        _dialog = new AreaDialogBoxView();
        _dialog.AnswerRequested += yes => AnswerRequested?.Invoke(yes);
        _art.AddChild(_message); _art.AddChild(_noticeArt); _art.AddChild(_dialog);
        AddChild(_art);
        AddChild(_panel);
        var contents = new VBoxContainer(); _panel.AddChild(contents);
        _contents = contents;
        _header = new Label { Modulate = new Color(.2f, .12f, .05f) };
        var body = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _body = body;
        _rows = new ItemList
        {
            Name = "Saves", SelectMode = ItemList.SelectModeEnum.Single, FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(360, 300),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        _rows.ItemSelected += index => { if (!_binding) RowRequested?.Invoke((int)index); };
        _rows.ItemActivated += index => { if (!_binding) RowActivated?.Invoke((int)index); };
        var side = new VBoxContainer { CustomMinimumSize = new Vector2(220, 0) };
        _preview = new TextureRect { Name = "Preview", ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(200, 150) };
        _detail = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, Modulate = new Color(.1f, .1f, .1f), CustomMinimumSize = new Vector2(220, 0) };
        side.AddChild(_preview); side.AddChild(_detail);
        body.AddChild(_rows); body.AddChild(side);
        _description = new LineEdit { Name = "Description", PlaceholderText = "description (empty: the slot name)", MaxLength = AreaSaveList.DescriptionLength, FocusMode = Control.FocusModeEnum.All };
        _description.TextChanged += text => { if (!_binding) DescriptionChanged?.Invoke(text); };
        var buttons = new HBoxContainer();
        _buttons = buttons;
        _confirm = new Button { Name = "Confirm", FocusMode = Control.FocusModeEnum.None };
        _confirm.Pressed += () => ConfirmRequested?.Invoke();
        _delete = new Button { Name = "Delete", Text = "Delete", FocusMode = Control.FocusModeEnum.None };
        _delete.Pressed += () => DeleteRequested?.Invoke();
        _close = new Button { Name = "Close", Text = "Close", FocusMode = Control.FocusModeEnum.None };
        _close.Pressed += () => CloseRequested?.Invoke();
        foreach (var button in new[] { _confirm, _delete, _close }) buttons.AddChild(button);
        _question = new HBoxContainer();
        var yes = new Button { Name = "Yes", Text = "Yes", FocusMode = Control.FocusModeEnum.None };
        yes.Pressed += () => AnswerRequested?.Invoke(true);
        var no = new Button { Name = "No", Text = "No", FocusMode = Control.FocusModeEnum.None };
        no.Pressed += () => AnswerRequested?.Invoke(false);
        _question.AddChild(yes); _question.AddChild(no);
        _notice = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, Modulate = new Color(.45f, .1f, .05f) };
        _hint = new Label
        {
            Modulate = new Color(.3f, .3f, .3f), AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Text = "Up/Down select, Return saves or loads, Delete or Backspace deletes a selected save (asks first), Escape closes; the description " +
                "is typed on the new-save row | PROJECT window over the original's " +
                "save list rules (auto-save first, newest first, auto-save not deletable); original art and layout NOT_VERIFIED",
        };
        foreach (var control in new Control[] { _header, body, _description, buttons, _question, _notice, _hint }) contents.AddChild(control);
        GetViewport().SizeChanged += ResizePanel;
        ResizePanel(); Hide();
    }

    /// <summary>ARC-UI-3503: the pointer came over a button or the toggle (its hint's number) or left it (null).</summary>
    public event Action<int?>? HintRequested;

    /// <summary>A failed load or save (5001, 5003; ledger MW33): the window, its list and its selection stay and the message window tells it, over a hint. The sound to
    /// play, or null when the attempt <paramref name="posted"/> the message to the game's own log already, which played it (it does not when the viewer itself refused).</summary>
    public int? ShowFailure(AreaSaveList list, byte[]? preview, AreaMessageEntry told, bool posted, long now)
    {
        Render(list, preview);
        var sound = _message.Post(told, now);
        return posted ? null : sound;
    }

    /// <summary>The pointer is over a button with this hint, or over none (null): the message window's one rule. A question written without the
    /// dialog box art gives way to the hint until the pointer leaves (<see cref="ShowArtTexts"/>).</summary>
    public void PointAt(AreaMainMenuTexts texts, int? hint, long now)
    {
        _message.Point(texts, hint, now);
        _noticeArt.Visible = _message.Log.Shown is null;
    }

    /// <summary>ARC-UI-3503 (MW34): true when the window opens with no game behind it, so its lens is black.</summary>
    public void SetLensBlack(bool black) => _art.LensBlack = black;

    /// <summary>ARC-UI-3510 (MW34): the picture of the world around the hero for the lens (null: none).</summary>
    public void SetLensView(Texture2D? view) => _art.LensView = view;

    /// <summary>ARC-UI-3503: the message window's background and icon art.</summary>
    public void SetMessageArt(IReadOnlyDictionary<int, Texture2D[]> art) => _message.SetArt(art);

    public void Open(AreaSaveList list, byte[]? preview)
    {
        _message.Reset(); _noticeArt.Visible = true;
        Show();
        _binding = true; _description.Text = list.Description; _binding = false;
        Render(list, preview);
        if (list.Mode == AreaSaveListMode.Load) GetViewport().GuiReleaseFocus();
    }

    /// <summary>ARC-UI-062: the save window's art (frames by number), its font and the new-save row's label; ARC-UI-067: the info
    /// display's texts, the date's order and the story texts.</summary>
    public void SetArt(IReadOnlyDictionary<int, Texture2D[]> art, AreaArtFontFace font, string newSaveLabel, AreaSaveInfoMessages messages,
        AreaSaveDateOrder dateOrder, IReadOnlyDictionary<int, string> storyTexts, AreaArtFontFace? title = null)
    {
        _art.SetArt(art, font, messages, dateOrder);
        _fonts = new AreaTextFonts(title ?? font, font);
        _noticeArt.SetFonts(_fonts); _message.SetFonts(_fonts);
        _newSaveLabel = newSaveLabel ?? throw new ArgumentNullException(nameof(newSaveLabel));
        _storyTexts = storyTexts ?? throw new ArgumentNullException(nameof(storyTexts));
    }

    /// <summary>The pad shows this question by a layer of its own: the box here is not seen.</summary>
    internal bool QuestionStandsBack { set => _dialog.Modulate = value ? Colors.Transparent : Colors.White; }

    /// <summary>ARC-UI-2968: the original's dialog box art for the overwrite and delete questions; without it the question is a line of the box and the keys answer.</summary>
    public void SetDialogArt(AreaDialogBoxArt art) => _dialog.SetArt(art);

    /// <summary>ARC-UI-3137 (smoke): the Yes/No row's screen rectangle when shown, the panel's, the bottom and top edges of the question text drawn in the box.</summary>
    internal (Rect2? Row, Rect2 Panel, float TextBottom, float TextTop) QuestionLayoutForSelfTest() =>
        (_question.IsVisibleInTree() ? _question.GetGlobalRect() : null, _panel.GetGlobalRect(), _noticeArt.GetGlobalRect().Position.Y + _noticeArt.Size.Y, _noticeArt.GetGlobalRect().Position.Y);

    /// <summary>ARC-UI-3137: a module switch whose game folder has no dialog art drops the previous module's art.</summary>
    public void ClearDialogArt() => _dialog.ClearArt();

    public void CloseView()
    {
        Hide(); _preview.Texture = null; _previewOf = null; _art.CloseView(); _sides.Clear(); _dialog.Close();
        _message.Reset();
        GetViewport().GuiReleaseFocus();
    }

    /// <summary>The window for the list's state; <paramref name="preview"/> is the selected save's PNG (null: none).</summary>
    public void Render(AreaSaveList list, byte[]? preview)
    {
        ArgumentNullException.ThrowIfNull(list);
        _binding = true;
        var rows = list.Rows();
        _rows.Clear();
        foreach (var row in rows) _rows.AddItem(row.Title);
        if (list.Selected >= 0 && list.Selected < rows.Count) { _rows.Select(list.Selected); _rows.EnsureCurrentIsVisible(); }
        else _rows.DeselectAll();
        _binding = false;
        var save = list.Mode == AreaSaveListMode.Save;
        _header.Text = (save ? "Save game" : "Load game") + $" | {list.Entries.Count} save{(list.Entries.Count == 1 ? "" : "s")}";
        _description.Visible = save;
        // Typed with the pad: the keyboard goes on behind it.
        if (_description.Text != list.Description) { _binding = true; _description.Text = list.Description; _description.CaretColumn = list.Description.Length; _binding = false; }
        // The field has the keyboard on the new-save row only (an overwrite keeps the listed save's description), so on a listed
        // save Delete and Backspace delete.
        _description.Editable = save && list.Selected == 0;
        if (save && list.Selected == 0 && list.Prompt == AreaSavePrompt.None) _description.GrabFocus();
        else if (_description.HasFocus()) _description.ReleaseFocus();
        _confirm.Text = save ? "Save" : "Load";
        var entry = list.SelectedEntry;
        _detail.Text = entry is null ? save ? "A new numbered save of the game as it is now." : "" : AreaSaveList.Detail(entry);
        _delete.Disabled = entry is null;
        var asking = list.Prompt != AreaSavePrompt.None;
        // ARC-UI-3137: without the dialog art the question has no buttons of its own, so the Yes/No row answers it for the mouse.
        _question.Visible = asking && (!_art.ArtSet || !_dialog.HasArt);
        _confirm.Disabled = list.Prompt != AreaSavePrompt.None || (!save && entry is null);
        _notice.Text = list.Notice ?? "";
        ShowPreview(entry is null ? null : (entry.Name, entry.SavedAtUtc), preview);
        SetLook(_art.ArtSet);
        if (_art.ArtSet)
        {
            // The rows show the descriptions only, as the original's (the slot name's description part, 0x543040); the new-save row
            // shows the typed description, or "New" (5055) before any is typed (0x543BAB).
            var info = entry is null ? null : AreaSaveListArtLayout.Info(entry, _storyTexts);
            _art.Render(list.Mode, [.. rows.Select(row => row.Entry is { } listed ? listed.DisplayDescription : NewSaveRow(list.Description))],
                list.Selected, _preview.Texture, list.Prompt != AreaSavePrompt.None, info,
                info is { Portrait: > 0 } ? PortraitSource?.Invoke(info.Portrait) : null, unread: entry is not null && info is null);
            ShowArtTexts(asking);
        }
        else { _dialog.Close(); _noticeArt.SetText("", NoticeColour); }
        ResizePanel();
    }

    /// <summary>The question in the original's font: the dialog box, or without its art a text that takes the box from the hint under the pointer.</summary>
    private void ShowArtTexts(bool asking)
    {
        var notice = _notice.Text;
        var boxed = asking && _dialog.HasArt;
        if (boxed) _dialog.Show(notice, AreaDialogBoxKind.YesNo, AreaDialogBoxLayout.QuitPoint); else _dialog.Close();
        _noticeArt.SetText(boxed ? "" : notice, NoticeColour);
        if (!boxed && notice.Length > 0)
        {
            _message.Blank();
            _noticeArt.Visible = true;
        }
    }

    private void ShowPreview((string, DateTime)? of, byte[]? png)
    {
        if (Equals(of, _previewOf)) return;
        _previewOf = of; _preview.Texture = null;
        if (png is null) return;
        var image = new Image();
        if (image.LoadPngFromBuffer(png) == Error.Ok && !image.IsEmpty()) _preview.Texture = ImageTexture.CreateFromImage(image);
    }

    /// <summary>The new-save row's text: the typed description, or the label before any (only spaces count as none, as the save's
    /// own rule).</summary>
    public string NewSaveRow(string description) => string.IsNullOrWhiteSpace(description) ? _newSaveLabel : description;

    /// <summary>ARC-UI-062: the art is dropped (the diagnostic window shows again).</summary>
    public void ClearArt() { _art.ClearArt(); SetLook(false); }

    /// <summary>The diagnostic window, or the original's look with the panel shrunk to the bottom strip's middle box (PROJECT).</summary>
    private void SetLook(bool art)
    {
        // ARC-UI-2968: the diagnostic look (no art) is Godot's default font, so it is developer-only (AreaFallbackLook): transparent in a player's run, its state and keys unchanged.
        _panel.Modulate = art || AreaFallbackLook.Allowed ? Colors.White : new Color(1, 1, 1, 0);
        if (_artLook == art) return;
        _artLook = art;
        if (!art) _art.CloseView();
        foreach (var control in new Control[] { _header, _body, _buttons, _hint }) control.Visible = !art;
        _panelStyle.BgColor = art ? new Color(0, 0, 0, 0) : new Color(232 / 255f, 222 / 255f, 196 / 255f, .97f);
        (_panelStyle.ContentMarginLeft, _panelStyle.ContentMarginRight, _panelStyle.ContentMarginTop, _panelStyle.ContentMarginBottom) = art ? (14, 14, 6, RowInset) : (16, 16, 12, 12);
        _panel.ClipContents = art;
        _contents.MouseFilter = art ? Control.MouseFilterEnum.Ignore : Control.MouseFilterEnum.Pass;
        _notice.Visible = !art;
        _notice.Modulate = new Color(.45f, .1f, .05f);
        // The field keeps the keyboard in the original's look but is not seen: its text is drawn in the new-save row.
        _description.Modulate = art ? new Color(1, 1, 1, 0) : Colors.White;
        // ARC-UI-3137: the unseen field takes the free height so the Yes/No row (shown when the dialog art is missing) sits at the panel's foot, under the question text.
        _description.SizeFlagsVertical = art ? Control.SizeFlags.ExpandFill : Control.SizeFlags.ShrinkBegin;
        _description.MouseFilter = art ? Control.MouseFilterEnum.Ignore : Control.MouseFilterEnum.Stop;
        if (art) _description.AddThemeFontSizeOverride("font_size", 1); // ui-text-scale: hidden (a transparent keyboard field, not read text)
        else _description.RemoveThemeFontSizeOverride("font_size");
        // The box lets the pointer through to the art outside its Yes/No buttons.
        _panel.MouseFilter = art ? Control.MouseFilterEnum.Ignore : Control.MouseFilterEnum.Stop;
    }

    private void ResizePanel()
    {
        if (_panel is null) return;
        if (_art.Visible)
        {
            _art.Place();
            if (AreaGameBarPanel.ColumnMenuPlan(GetViewport().GetVisibleRect().Size) is { } column) _sides.Present(column);
            else _sides.Clear();
            _panel.Position = _art.Position + new Vector2(200, AreaSaveListArtLayout.BottomStripTop + 47) * _art.Scale;
            _panel.Size = new Vector2(400, AreaSaveListArtLayout.BottomStripHeight - 47) * _art.Scale;
            return;
        }
        _sides.Clear();
        var size = GetViewport().GetVisibleRect().Size;
        var width = Math.Max(1, Math.Min(900, size.X - 48));
        var height = Math.Max(1, Math.Min(640, size.Y - 48));
        _panel.Size = new(width, height);
        _panel.Position = new((size.X - width) / 2, Math.Max(24, (size.Y - height) / 2));
    }

    public override void _Process(double delta) { if (IsOpen) ResizePanel(); }
    public override void _EnterTree() => AreaFallbackLook.Changed += ReapplyFallbackLook;

    /// <summary>ARC-UI-3174: the debug mode turned on or off with the window open; the diagnostic look is shown or hidden at once.</summary>
    private void ReapplyFallbackLook()
    {
        if (_panel is not null) SetLook(_artLook);
    }

    public override void _ExitTree()
    {
        AreaFallbackLook.Changed -= ReapplyFallbackLook;
        GetViewport().SizeChanged -= ResizePanel;
    }
}
