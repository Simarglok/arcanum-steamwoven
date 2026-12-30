using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Items;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-1731 diagnostic item identify / item repair window (the dialog replies <c>ii</c> and <c>ri</c>; contract
/// docs/world/item-service-runtime.md): the hero's items, one button per item that carries its quote, the hero's gold, the NPC's name and the
/// last message. One click on an item pays and does the service (ledger IS3; its row shows the price without a rest of the pointer).
/// It renders an <see cref="AreaItemServiceView"/>; the app runs every click through the model.
/// ARC-UI-1765: with the game's art the window draws the original look instead (the inventory window's modes 5 and 6: <see cref="AreaInventoryGridArea"/> in its service look,
/// <see cref="AreaServiceArtLayout"/>): the hero's grid and wear slots, the NPC's image and its quote line, the round view; a resting pointer quotes the item under it and a release on it is the click. In the debug mode a key (AreaDebugBlock) shows
/// the diagnostic window and back.
/// </summary>
public partial class AreaItemServicePanel : CanvasLayer, IPadThingsWindow
{
    internal PanelContainer _panel = null!;
    private Label _header = null!;
    private VBoxContainer _items = null!;
    internal Label _message = null!;
    private Label _hint = null!;
    private Button _close = null!;
    private ScrollContainer _scroll = null!;
    internal readonly List<Button> _buttons = new();
    public event Action? CloseRequested;
    /// <summary>An item was clicked, in the list or in the original look's frame: its entity, and whether it was the release of the reply click that opened the window.</summary>
    public event Action<string, bool>? ItemClicked;
    /// <summary>The pointer rested on an item of the original look, or on none (null); a pad's step to an item is the same.</summary>
    public event Action<string?>? ItemRested;
    /// <summary>ARC-UI-1765: the arrange button of the original look was pressed and released (ledger IW37: every mode of the window makes it).</summary>
    public event Action? ArrangeRequested;
    /// <summary>ARC-UI-1924 (IW46): a stat hot spot of the original look was pressed or entered (its stat lines).</summary>
    public event Action<AreaStatRequest>? StatRequested;
    /// <summary>ARC-UI-1765: the arrange button's press (3000) and release (3001) sounds.</summary>
    public event Action<int>? SoundRequested;
    /// <summary>The rules in play for the frame's buttons (<see cref="AreaInventoryGridArea.InterfaceRules"/>).</summary>
    public Func<InterfaceRuleProfile?>? InterfaceRules { get; set; }
    /// <summary>ARC-UI-1765: the window's holder (the hero) on the screen for the round view: its foot point in canvas units and the game view's zoom; null when it is not drawn.</summary>
    public Func<(Vector2 Foot, float Zoom)?>? HolderView { get; set; }
    /// <summary>ARC-UI-1908: the stored portraits' small images the frame draws where the original's image function answers a portrait.</summary>
    public Func<int, Texture2D?>? PortraitTextures { get => _area.PortraitTextures; set => _area.PortraitTextures = value; }
    // ARC-UI-1765: the original look: the art, the owner's choice of the diagnostic view, the switch between them, the frame, the round view, the panel's two backgrounds and the frame's view.
    private AreaInventoryArtLook? _look;
    private bool _diagnosticChosen;
    private bool _diagnosticSwitch;
    internal Button _lookToggle = null!;
    internal AreaInventoryGridArea _area = null!;
    private AreaRoundView _roundView = null!;
    private StyleBoxFlat _diagnosticStyle = null!;
    private readonly StyleBoxEmpty _originalStyle = new();
    private (AreaInventoryView Inventory, AreaServiceFrame Frame)? _art;
    public bool IsOpen => Visible;
    public AreaItemServiceView? View { get; private set; }
    internal AreaDebugBlock _debugBlock = null!;

    /// <summary>ARC-UI-2764: the switch to the diagnostic view is a debug and self-test path (ARC-UI-2615: the debug block's key outside the window); false (the default) gives none in play.</summary>
    public bool DiagnosticSwitch
    {
        get => _diagnosticSwitch;
        set { _diagnosticSwitch = value; if (!value) _diagnosticChosen = false; if (View is { } view && IsOpen) Render(view, _art); }
    }
    internal bool RoundViewShown => _roundView.Visible;

    /// <summary>ARC-UI-1765: the window shows the original look: the inventory art read, the hero's frame view given and the diagnostic view not chosen.</summary>
    public bool ArtMode => _look is not null && _art is not null && !_diagnosticChosen;

    /// <summary>ARC-UI-1765: the frame's view while the window is open (null without the original look's parts).</summary>
    public AreaInventoryView? ArtView => IsOpen ? _art?.Inventory : null;

    /// <summary>ARC-UI-1765: sets the original look the window can show (null: the diagnostic window only).</summary>
    public void SetArtLook(AreaInventoryArtLook? look)
    {
        _look = look;
        if (IsOpen && View is { } view) Render(view, _art);
    }

    public override void _Ready()
    {
        Layer = 4;
        _panel = new PanelContainer { Name = "AreaItemService", MouseFilter = Control.MouseFilterEnum.Stop };
        _diagnosticStyle = new StyleBoxFlat
        {
            BgColor = new Color(14 / 255f, 16 / 255f, 22 / 255f, 1f), // ARC-UI-3353: opaque, the test-mode panel under the window does not show through
            ContentMarginLeft = 16, ContentMarginRight = 16, ContentMarginTop = 12, ContentMarginBottom = 12,
        };
        _panel.AddThemeStyleboxOverride("panel", _diagnosticStyle);
        AddChild(_panel);
        var contents = new VBoxContainer(); _panel.AddChild(contents);
        _header = new Label { Modulate = new Color(1f, .85f, .55f), AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _items = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true };
        _scroll.AddChild(_items);
        _message = new Label { Modulate = new Color(.6f, .8f, .65f), AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _close = new Button { Name = "Close", Text = "Close", Alignment = HorizontalAlignment.Left, FocusMode = Control.FocusModeEnum.All };
        _close.Pressed += () => CloseRequested?.Invoke();
        _hint = new Label { Modulate = new Color(.55f, .6f, .65f), AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _area = new AreaInventoryGridArea { Name = "ServiceFrame", Visible = false };
        _area.ServiceItemReleased += (entity, ofReply) => ItemClicked?.Invoke(entity, ofReply);
        _area.PointerStill += entity => ItemRested?.Invoke(entity);
        _area.ArrangeRequested += () => ArrangeRequested?.Invoke();
        _area.StatRequested += request => StatRequested?.Invoke(request);
        _area.SoundRequested += id => SoundRequested?.Invoke(id);
        _area.InterfaceRules = () => InterfaceRules?.Invoke();
        _area.HoleReleased += () => CloseRequested?.Invoke();
        _lookToggle = new Button { Name = "LookToggle", Flat = true, FocusMode = Control.FocusModeEnum.All, Alignment = HorizontalAlignment.Left, Visible = false };
        _lookToggle.Pressed += () => Callable.From(ToggleLook).CallDeferred();
        foreach (var control in new Control[] { _header, _area, _scroll, _message, _close, _hint, _lookToggle }) contents.AddChild(control);
        _roundView = new AreaRoundView(); AddChild(_roundView);
        _debugBlock = AreaDebugBlock.For(DescribeDebug, () => Callable.From(ToggleLook).CallDeferred()); AddChild(_debugBlock);
        GetViewport().SizeChanged += ResizePanel;
        ResizePanel(); Hide();
    }

    /// <summary>Opens the window on <paramref name="view"/>; ARC-UI-1765: <paramref name="art"/>, the original look's view and parts (null: the diagnostic window only).</summary>
    public void Open(AreaItemServiceView view, (AreaInventoryView Inventory, AreaServiceFrame Frame)? art = null)
    {
        _openings++;
        _area.ResetStill(); _area.ResetLoot(); Show(); Render(view, art);
    }

    private int _openings;
    int IPadThingsWindow.Openings => _openings;
    bool IPadThingsWindow.Asking => false;
    AreaInventoryView? IPadThingsWindow.CurrentView => ArtView;
    AreaInventoryTexts IPadThingsWindow.Texts => _look?.Texts ?? AreaInventoryTexts.Project("no look");
    string IPadThingsWindow.Told => _message.Text;
    void IPadThingsWindow.Leave() => CloseRequested?.Invoke();

    /// <summary>The click on a thing that the pad makes.</summary>
    internal void Click(string item) => ItemClicked?.Invoke(item, false);

    /// <summary>The focus of the pad came to rest on a thing: the window stands as after a rest of the pointer. Its description is the pad's own to tell.</summary>
    internal void Rested(AreaItemServiceView view) =>
        Render(view, _art is { } art ? (art.Inventory, art.Frame with { Quote = view.Message, Selected = view.Selected }) : null);

    /// <summary>ARC-SCRIPT-3603 (0x575770): the item held on this window's cursor goes back; it never left its place.</summary>
    public void PutBackHeld() => _area.PutBack();

    public void CloseView()
    {
        View = null; _art = null; Hide(); _roundView.Visible = false;
        GetViewport().GuiReleaseFocus();
    }

    /// <summary>Shows the new lines; focus stays on the same row index when it still exists. ARC-UI-1765: <paramref name="art"/>, the original look's view and parts (the hero's grid and doll, the
    /// NPC's image, the quote line and the remembered item).</summary>
    public void Render(AreaItemServiceView view, (AreaInventoryView Inventory, AreaServiceFrame Frame)? art = null)
    {
        ArgumentNullException.ThrowIfNull(view);
        _art = art;
        if (art is { } frame) { _area.SetService(frame.Frame); _area.Render(frame.Inventory); }
        var focus = Focusable().FindIndex(button => button.HasFocus());
        foreach (var button in _buttons) { _items.RemoveChild(button); button.QueueFree(); }
        _buttons.Clear();
        View = view;
        var verb = view.Kind == ItemServiceKind.Identify ? "Identify" : "Repair";
        _header.Text = $"{verb} by {view.Npc} | hero gold {view.HeroGold} | {(view.Items.Count == 0 ? "no items" : $"{view.Items.Count} items")}"
            + (view.KeptPrice > 0 ? $" | kept price {view.KeptPrice}" : "");
        foreach (var line in view.Items) _buttons.Add(Add(line, view));
        _message.Text = view.Message;
        _hint.Text = "Click an item to pay the price of its row (controller: D-pad, confirm) | Escape or cancel closes | "
            + "PROJECT diagnostic window: no grid, paperdoll or original-look quote line; original UI parity NOT_VERIFIED";
        ApplyLook();
        var enabled = Focusable();
        if (enabled.Count > 0) enabled[Math.Clamp(focus < 0 ? 0 : focus, 0, enabled.Count - 1)].GrabFocus();
        ResizePanel(); UpdateRoundView();
    }

    /// <summary>ARC-UI-2615: the debug mode can change this window between the original look and the diagnostic one.</summary>
    private bool LookSwitchable => _diagnosticSwitch && _look is not null && _art is not null;

    private void ToggleLook()
    {
        if (!LookSwitchable) return;
        _diagnosticChosen = !_diagnosticChosen;
        if (View is { } view) Render(view, _art);
    }

    private AreaDebugNote? DescribeDebug() => IsOpen && LookSwitchable ? new(!ArtMode, _message.Text, _panel.Position.X) : null;

    /// <summary>ARC-UI-1765: the original look hides the diagnostic list, buttons and texts (a release on an item of the frame is the click); ARC-UI-2615: the debug block's key changes to the diagnostic window and back.</summary>
    private void ApplyLook()
    {
        var art = ArtMode;
        _area.SetLook(art ? _look : null);
        _area.Visible = art;
        foreach (var control in new Control[] { _header, _scroll, _message, _close, _hint }) control.Visible = !art;
        _lookToggle.Visible = !art && LookSwitchable;
        _lookToggle.Text = "Original look";
        // ARC-UI-2615: in the debug mode's diagnostic view the debug block shows the message.
        if (LookSwitchable) _message.Visible = false;
        _panel.AddThemeStyleboxOverride("panel", art ? _originalStyle : _diagnosticStyle);
        // ARC-UI-3136: the diagnostic look (Godot's default font) is developer-only; the original look carries the art grid and stays.
        _panel.Modulate = art || AreaFallbackLook.Allowed ? Colors.White : new Color(1, 1, 1, 0);
    }

    /// <summary>ARC-UI-2071 (ledger DH10): the lone left release after the reply that opened the window (screen point); only the original look takes it.
    /// True when the window took it into account.</summary>
    public bool LoneRelease(Vector2 screen)
    {
        if (!IsOpen || !ArtMode) return false;
        _area.LoneRelease(screen);
        return true;
    }

    private void UpdateRoundView() => _roundView.Update(_area, IsOpen && ArtMode ? HolderView?.Invoke() : null);

    private Button Add(AreaItemServiceLine line, AreaItemServiceView view)
    {
        var price = line.Quote.Quoted ? $"{line.Quote.Price} gold" : line.Quote.Status switch
        {
            ItemServiceStatus.AlreadyIdentified => "identified",
            ItemServiceStatus.NothingToRepair => "nothing to repair",
            _ => "broken: needs a master",
        };
        var entity = line.Entity;
        var button = new Button
        {
            Name = $"Item{_buttons.Count + 1}", Text = $"{(line.Entity == view.Selected ? "▶ " : "")}{line.Text} — {price}", Alignment = HorizontalAlignment.Left,
            AutowrapMode = TextServer.AutowrapMode.WordSmart, FocusMode = Control.FocusModeEnum.All,
        };
        // Rebuild after the emitting button's signal returns: Render frees the buttons.
        button.Pressed += () => Callable.From(() => ItemClicked?.Invoke(entity, false)).CallDeferred();
        _items.AddChild(button);
        return button;
    }

    private List<Button> Focusable()
    {
        // ARC-UI-1765: the original look's diagnostic buttons are hidden (ARC-UI-2615: the debug switch is a key).
        if (ArtMode) return [];
        var list = _buttons.ToList();
        list.Add(_close);
        if (_lookToggle.Visible) list.Add(_lookToggle);
        return list;
    }

    // ARC-UI-1765: a pad or the keyboard in the original look: the D-pad steps over the hero's items and quotes the one it lands on, as the resting
    // pointer does, confirm clicks the remembered item, which pays, or, with none remembered, quotes the first.
    private void PadMove(int direction)
    {
        if (View is not { Items.Count: > 0 } view) return;
        var at = -1;
        for (var i = 0; i < view.Items.Count; i++) if (view.Items[i].Entity == view.Selected) at = i;
        var next = Math.Clamp(at < 0 ? (direction >= 0 ? 0 : view.Items.Count - 1) : at + direction, 0, view.Items.Count - 1);
        if (view.Items[next].Entity != view.Selected) ItemRested?.Invoke(view.Items[next].Entity);
    }

    public void Navigate(int direction)
    {
        if (ArtMode) { PadMove(direction); return; }
        var enabled = Focusable();
        if (enabled.Count == 0) return;
        var focus = enabled.FindIndex(button => button.HasFocus());
        enabled[Math.Clamp(focus < 0 ? 0 : focus + direction, 0, enabled.Count - 1)].GrabFocus();
    }

    public void Confirm()
    {
        if (ArtMode)
        {
            if (View?.Selected is { } selected) ItemClicked?.Invoke(selected, false);
            else PadMove(1);
            return;
        }
        var focused = Focusable().FirstOrDefault(button => button.HasFocus());
        if (focused is not null) focused.EmitSignal(BaseButton.SignalName.Pressed);
    }

    private void ResizePanel()
    {
        if (_panel is null) return;
        if (ArtMode)
        {
            // ARC-UI-1765: the window's 800 × 400 at its place between the bars, scaled to the free part (as the inventory and barter windows' original look).
            // ARC-UI-2575: with the Steamwoven layout the frame lies in the window zone at the layout's unit scale (the loot window hides the bars; the zone is the layout's all the same).
            if (AreaInventoryGridArea.PlaceInZone(_panel, _area, GetViewport().GetVisibleRect().Size)) return;
            var (top, free) = AreaGameBarPanel.FreeArea(GetViewport().GetVisibleRect().Size);
            var frameWidth = 0f;
            for (var pass = 0; pass < 2; pass++)
            {
                var others = Math.Max(0, _panel.GetCombinedMinimumSize().Y - _area.CustomMinimumSize.Y);
                var scale = Math.Max(.25f, Math.Min(free.X / AreaInventoryDrag.FrameWidth, (free.Y - others) / AreaInventoryDrag.FrameHeight));
                _area.FitScale(scale);
                frameWidth = AreaInventoryDrag.FrameWidth * scale;
                _panel.Size = new(frameWidth, 0);
            }
            _panel.Size = new(frameWidth, Math.Min(_panel.GetCombinedMinimumSize().Y, free.Y));
            _panel.Position = new(AreaGameBarPanel.FreeLeft + (free.X - frameWidth) / 2, top);
            return;
        }
        var size = GetViewport().GetVisibleRect().Size;
        var width = Math.Max(1, Math.Min(900, size.X - 48));
        // ARC-UI-2615: the debug block at the top left (no margin beside the window) is not covered.
        // ARC-UI-3353: the diagnostic window lies between the strips (the list scrolls) and below the block.
        var (stripTop, _) = AreaGameBarPanel.FreeArea(size);
        AreaDebugBlock.PlaceDiagnostic(_panel, _scroll, _items.GetCombinedMinimumSize().Y, width, (size.X - width) / 2,
            Math.Max(Math.Max(24, stripTop), _debugBlock.TopReserve), size.Y - Math.Max(24, AreaGameBarPanel.BottomInset), atTop: false);
    }

    public override void _Process(double delta)
    {
        if (IsOpen) ResizePanel();
        UpdateRoundView();
    }

    public override void _EnterTree() => AreaFallbackLook.Changed += ApplyLook;

    public override void _ExitTree()
    {
        AreaFallbackLook.Changed -= ApplyLook;
        GetViewport().SizeChanged -= ResizePanel;
    }
}
