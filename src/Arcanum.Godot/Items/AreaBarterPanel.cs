using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-050 diagnostic barter window: the hero's items with their sale quotes and the merchant's wares with their buy quotes, both
/// sides' gold, the hero's haggle and the merchant's reaction. A button per line sells or buys it (a stack asks the quantity first); a quote of 0
/// is shown with its reason and its button is disabled outside a follower's window. It renders an <see cref="AreaBarterView"/>; the app
/// runs every trade through the session. ARC-UI-064: with the game's art and a shown object the window draws the original barter window
/// instead (<see cref="AreaInventoryGridArea"/> in mode 1, the round view, <see cref="AreaBarterArtLayout"/>): an item dragged from the
/// merchant's grid onto the hero's is bought, one dragged the other way sold; ARC-UI-2615: the debug block's key shows the diagnostic window.
/// ARC-UI-069: the opening shop's docked window shows the original look too, at the menu screen's (0, 41) between the shop's strips, without
/// the round view or its release (the main menu is up, IW33, IW34) and without the switch.
/// </summary>
public partial class AreaBarterPanel : CanvasLayer, IAreaQuantityHost, IPadExchangeWindow
{
    internal PanelContainer _panel = null!;
    private Label _header = null!;
    private Label _heroHeader = null!;
    private Label _waresHeader = null!;
    private VBoxContainer _hero = null!;
    private VBoxContainer _wares = null!;
    internal Label _message = null!;
    // ARC-UI-3343: the quantity window's row (the diagnostic row of the inventory window's, ARC-UI-029) and its state while it asks.
    internal VBoxContainer _quantity = null!;
    internal Label _quantityLabel = null!;
    internal readonly List<Button> _quantityButtons = new();
    internal QuantityBar? _bar;
    private string _quantityName = string.Empty;
    private bool _quantityRowHidden;
    private VBoxContainer _contents = null!;
    private const int QuantityRowFontSize = 13;
    private Label _hint = null!;
    private Button _close = null!;
    private ScrollContainer _scroll = null!;
    private HBoxContainer _columns = null!;
    internal readonly List<Button> _sellButtons = new();
    internal readonly List<Button> _buyButtons = new();
    public event Action? CloseRequested;
    /// <summary>ARC-UI-3343: the quantity window's Accept (or Enter) with the count shown, 0 too (QW4).</summary>
    public event Action<int>? QuantityAccepted;
    /// <summary>ARC-UI-3343: the quantity window's Cancel: nothing moves.</summary>
    public event Action? QuantityCancelled;
    public event Action<string>? SellRequested;
    public event Action<string>? BuyRequested;
    /// <summary>ARC-UI-064: an item held in the original look was released (a buy, a sale, or put back).</summary>
    public event Action<AreaInventoryDrop>? DropRequested;
    /// <summary>ARC-UI-1740: an item held over the bet box entered it (the host runs the bet gate and answers with <see cref="SetGambleGate"/>).</summary>
    public event Action<AreaInventoryHeld>? GambleEntered;
    /// <summary>ARC-UI-064: the pointer rested on another item of the original look (its entity) or on none (null).</summary>
    public event Action<string?>? PointerStill;
    /// <summary>ARC-DEV-339 (B54): the arrange button (art 340, IW30) of the original look was pressed and released.</summary>
    public event Action? ArrangeRequested;
    /// <summary>ARC-UI-1924 (IW46): a stat hot spot of the original look was pressed or entered (its stat lines).</summary>
    public event Action<AreaStatRequest>? StatRequested;
    /// <summary>ARC-DEV-339: the arrange button's press (3000) and release (3001) sounds.</summary>
    public event Action<int>? SoundRequested;
    /// <summary>ARC-UI-1120 (BW6): a cycle button of the follower background was released: 0 previous follower, 1 next.</summary>
    public event Action<int>? CycleRequested;
    /// <summary>The rules in play for the frame's buttons (<see cref="AreaInventoryGridArea.InterfaceRules"/>).</summary>
    public Func<InterfaceRuleProfile?>? InterfaceRules { get; set; }
    /// <summary>ARC-UI-064: the window's holder (the PC) on the screen for the round view: its foot point in canvas units and the game
    /// view's zoom; null when it is not drawn.</summary>
    public Func<(Vector2 Foot, float Zoom)?>? HolderView { get; set; }
    /// <summary>ARC-UI-1908: the stored portraits' small images the frame draws where the original's image function answers a portrait.</summary>
    public Func<int, Texture2D?>? PortraitTextures { get => _area.PortraitTextures; set => _area.PortraitTextures = value; }
    // ARC-UI-064: the original look: the art, the owner's choice of the diagnostic view, the switch between them, the frame, the round
    // view, the panel's two backgrounds and the frame's view (the hero's side and the shown object's grid) with the window's own parts.
    private AreaInventoryArtLook? _look;
    private bool _diagnosticChosen;
    private bool _diagnosticSwitch;
    internal Button _lookToggle = null!;
    internal AreaInventoryGridArea _area = null!;
    private AreaRoundView _roundView = null!;
    private StyleBoxFlat _diagnosticStyle = null!;
    private readonly StyleBoxEmpty _originalStyle = new();
    internal (AreaInventoryView Inventory, AreaBarterFrame Frame)? _art;
    /// <summary>ARC-UI-3343: the quantity window is up.</summary>
    public bool Asking => _bar is not null;
    /// <summary>ARC-UI-3343: the quantity window's count and maximum while it asks (the original's art pane draws them), null otherwise.</summary>
    public QuantityBar? Quantity => _bar;

    /// <summary>ARC-UI-3343 (as the inventory window's, ARC-UI-1884): the art pane in the bottom strip shows the question, so the diagnostic row is not drawn; its buttons stay focusable for the keyboard and the pad.</summary>
    public void HideQuantityRow(bool hidden)
    {
        if (hidden == _quantityRowHidden) return;
        _quantityRowHidden = hidden;
        _quantity.Modulate = hidden ? new Color(1, 1, 1, 0) : Colors.White;
        foreach (var button in _quantityButtons) button.MouseFilter = hidden ? Control.MouseFilterEnum.Ignore : Control.MouseFilterEnum.Stop;
    }

    /// <summary>ARC-UI-3343 (ARC-UI-2615): while the bars show, the row stands on <paramref name="host"/>, the bottom strip's message window (QW2); null puts it back in the window.</summary>
    public void HostQuantityRow(Control? host)
    {
        var parent = host ?? (Control)_contents;
        if (_quantity.GetParent() == parent) return;
        var focus = GetViewport().GuiGetFocusOwner();
        _quantity.GetParent().RemoveChild(_quantity);
        parent.AddChild(_quantity);
        if (host is null) _contents.MoveChild(_quantity, 1);
        foreach (var control in _quantityButtons.Cast<Control>().Prepend(_quantityLabel))
            if (host is null) control.RemoveThemeFontSizeOverride("font_size");
            else control.AddThemeFontSizeOverride("font_size", QuantityRowFontSize);
        if (focus is not null && focus.IsVisibleInTree() && !focus.HasFocus()) focus.GrabFocus();
        // F10 hides the strip with the row in it first, which drops the focus the pad answers by.
        else if (focus is null && _bar is not null && _quantityButtons[0].IsVisibleInTree()) _quantityButtons[0].GrabFocus();
    }

    /// <summary>
    /// ARC-UI-3343 (ledger QW1–QW3, QW6): opens the quantity window over a stack of <paramref name="maximum"/> units of <paramref name="name"/>, in either direction of the barter: the held item goes back
    /// first (the put-back of the ledger), the count starts at 0, and the frame, its lines and the buttons do nothing until Accept or Cancel.
    /// </summary>
    public void AskQuantity(string name, int maximum, string? message = null, string? entity = null)
    {
        _area.PutBack();
        _area.HiddenEntity = entity;
        _bar = QuantityBar.Open(maximum);
        _quantityName = name;
        // The strip's host shows with the row: the row takes the focus now, before the bars' next pass.
        _quantity.GetParent<Control>().Show();
        _quantity.Show(); _area.Blocked = true;
        SetOthersDisabled(true);
        ShowQuantity();
        if (message is not null) _message.Text = message;
        _quantityButtons[0].GrabFocus();
        ResizePanel();
    }

    /// <summary>ARC-UI-3343: one press on the quantity window (its buttons, the keypad digits, Backspace or Delete).</summary>
    public void PressQuantity(QuantityAction action, int digit = 0)
    {
        if (_bar is not { } bar) return;
        _bar = bar.Apply(action, digit);
        ShowQuantity();
    }

    /// <summary>ARC-UI-3343: Accept (or Enter): the question ends and the count shown goes to the app.</summary>
    public void AcceptQuantity()
    {
        if (_bar is not { } bar) return;
        EndQuantity();
        QuantityAccepted?.Invoke(bar.Count);
    }

    /// <summary>ARC-UI-3343: Cancel (or the cancel key): the question ends and nothing moves.</summary>
    public void CancelQuantity()
    {
        if (_bar is null) return;
        EndQuantity();
        QuantityCancelled?.Invoke();
    }

    private void EndQuantity()
    {
        if (_bar is null) return;
        _bar = null;
        _quantity.Hide(); _area.Blocked = false; _area.HiddenEntity = null;
        SetOthersDisabled(false);
        if (View is { } view) Render(view, _message.Text, _art);
    }

    private void ShowQuantity() =>
        _quantityLabel.Text = _bar is { } bar ? $"How many of {_quantityName}? {bar.Count.ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(QuantityBar.Digits)} of {bar.Maximum}  " : string.Empty;

    private void SetOthersDisabled(bool disabled)
    {
        foreach (var button in _sellButtons.Concat(_buyButtons).Append(_close)) button.Disabled = disabled;
    }

    /// <summary>ARC-UI-1925: puts an item on the cursor (the occupant of a slot a wear move took out, as the own window's swap does).</summary>
    public void Hold(AreaInventoryHeld? held) => _area.Hold(held);
    public bool IsOpen => Visible;
    /// <summary>ARC-UI-038: the room the opening shop's window keeps below a docked window.</summary>
    public const float DockReserve = 230;
    private bool _docked;
    /// <summary>ARC-UI-038: the opening shop's window: at the top, above the shop's Accept and Back (<see cref="DockReserve"/>), without a
    /// Close of its own (the shop's Back closes it).</summary>
    public bool Docked
    {
        get => _docked;
        // Above the menu's backdrop (layer 4), whichever panel the tree made first.
        // ARC-UI-3041: docking takes the kit body of the shop (when it shows) in place of the in-game window's; undocking drops it.
        set { var was = _docked; _docked = value; if (value != was) _area?.SetKitBackdrop(value && ArtMode ? _shopKit : null); Layer = value ? 5 : 4; if (_close is not null) ApplyLook(); ResizePanel(); }
    }
    public AreaBarterView? View { get; private set; }

    /// <summary>ARC-UI-3033: how the window stands for the kit: the merchant's background art, and whether the frame lies in the window zone (the original look undocked; the diagnostic look and the opening shop's docked frame keep the pack's look (the Legacy art where the pack lacks it)).</summary>
    internal SteamwovenKitBarterState KitState => new(_art?.Frame.Background ?? AreaBarterArtLayout.BarterArt, IsOpen && ArtMode && !_docked);

    /// <summary>ARC-UI-3033: the kit background under the frame, or null (the frame draws its own art).</summary>
    internal void SetKitBackdrop(AreaKitBackdrop? kit) { if (!_docked) _area?.SetKitBackdrop(ArtMode ? kit : null); }

    /// <summary>ARC-UI-3041 (census M10): the kit's body of the opening shop lies under the docked frame (the shop's view draws it, <see cref="AreaShopArtView"/>): the frame then draws none of its own background art (the merchant's side, the hero's
    /// inventory) and takes the kit's overlays for its doll view and doll cover; null (the screen draws its own art, or the frame is not docked): the frame draws its own art as before.</summary>
    internal void SetShopKitBackdrop(AreaKitBackdrop? kit)
    {
        _shopKit = kit;
        if (_docked) _area?.SetKitBackdrop(ArtMode ? kit : null);
    }
    private AreaKitBackdrop? _shopKit;
    internal AreaDebugBlock _debugBlock = null!;

    /// <summary>ARC-UI-2764: the switch to the diagnostic view is a debug and self-test path (ARC-UI-2615: the debug block's key outside the window); false (the default) gives none in play.</summary>
    public bool DiagnosticSwitch
    {
        get => _diagnosticSwitch;
        set { _diagnosticSwitch = value; if (!value) _diagnosticChosen = false; if (View is { } view && IsOpen) Render(view, _message.Text, _art); }
    }
    internal bool RoundViewShown => _roundView.Visible;

    /// <summary>ARC-UI-064: the window shows the original barter window: the barter arts read, a shown object and the diagnostic view not
    /// chosen (ARC-UI-069: docked in the opening shop too).</summary>
    public bool ArtMode => _look is { BarterReady: true } && _art is not null && !_diagnosticChosen;

    /// <summary>ARC-UI-064: the frame's view while the window is open (null without the original look's parts).</summary>
    public AreaInventoryView? ArtView => IsOpen ? _art?.Inventory : null;

    /// <summary>ARC-UI-064: sets the original look the window can show (null: the diagnostic window only).</summary>
    public void SetArtLook(AreaInventoryArtLook? look)
    {
        _look = look;
        if (IsOpen && View is { } view) Render(view, _message.Text, _art);
    }

    public override void _Ready()
    {
        Layer = 4;
        _panel = new PanelContainer { Name = "AreaBarter", MouseFilter = Control.MouseFilterEnum.Stop };
        _diagnosticStyle = new StyleBoxFlat
        {
            BgColor = new Color(14 / 255f, 16 / 255f, 22 / 255f, 1f), // ARC-UI-3353: opaque, the test-mode panel under the window does not show through
            ContentMarginLeft = 16, ContentMarginRight = 16, ContentMarginTop = 12, ContentMarginBottom = 12,
        };
        _panel.AddThemeStyleboxOverride("panel", _diagnosticStyle);
        AddChild(_panel);
        var contents = new VBoxContainer(); _panel.AddChild(contents); _contents = contents;
        _header = new Label { Modulate = new Color(.7f, .75f, .8f), AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _columns = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true };
        _scroll.AddChild(_columns);
        var left = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        var right = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _heroHeader = new Label { Modulate = new Color(1f, .85f, .55f), AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _waresHeader = new Label { Modulate = new Color(1f, .85f, .55f), AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _hero = new VBoxContainer(); _wares = new VBoxContainer();
        left.AddChild(_heroHeader); left.AddChild(_hero);
        right.AddChild(_waresHeader); right.AddChild(_wares);
        _columns.AddChild(left); _columns.AddChild(right);
        _message = new Label { Modulate = new Color(.6f, .8f, .65f), AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _close = new Button { Name = "Close", Text = "Close", Alignment = HorizontalAlignment.Left, FocusMode = Control.FocusModeEnum.All };
        _close.Pressed += () => CloseRequested?.Invoke();
        _hint = new Label { Modulate = new Color(.55f, .6f, .65f), AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _area = new AreaInventoryGridArea { Name = "BarterFrame", Visible = false };
        _area.DropRequested += drop => DropRequested?.Invoke(drop);
        _area.PointerStill += item => PointerStill?.Invoke(item);
        _area.GambleEntered += held => GambleEntered?.Invoke(held);
        _area.ArrangeRequested += () => ArrangeRequested?.Invoke();
        _area.StatRequested += request => StatRequested?.Invoke(request);
        _area.SoundRequested += id => SoundRequested?.Invoke(id);
        _area.InterfaceRules = () => InterfaceRules?.Invoke();
        _area.CycleRequested += direction => CycleRequested?.Invoke(direction);
        _area.HoleReleased += () => CloseRequested?.Invoke();
        _lookToggle = new Button { Name = "LookToggle", Flat = true, FocusMode = Control.FocusModeEnum.All, Alignment = HorizontalAlignment.Left, Visible = false };
        _lookToggle.Pressed += () => Callable.From(ToggleLook).CallDeferred();
        _quantity = new VBoxContainer { Name = "Quantity", Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _quantityLabel = new Label { Modulate = new Color(1f, .85f, .55f), ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
        _quantity.AddChild(_quantityLabel);
        var quantityLine = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _quantity.AddChild(quantityLine);
        foreach (var (name, text, action) in new (string, string, Action)[]
        {
            ("QuantityAll", "All", () => PressQuantity(QuantityAction.All)), ("QuantityUp", "+1", () => PressQuantity(QuantityAction.Up)),
            ("QuantityDown", "-1", () => PressQuantity(QuantityAction.Down)), ("QuantityAccept", "Accept", AcceptQuantity), ("QuantityCancel", "Cancel", CancelQuantity),
        })
        {
            var button = new Button { Name = name, Text = text, FocusMode = Control.FocusModeEnum.All };
            button.Pressed += () => Callable.From(action).CallDeferred();
            quantityLine.AddChild(button); _quantityButtons.Add(button);
        }
        foreach (var control in new Control[] { _header, _quantity, _area, _scroll, _message, _close, _hint, _lookToggle }) contents.AddChild(control);
        _roundView = new AreaRoundView(); AddChild(_roundView);
        _debugBlock = AreaDebugBlock.For(DescribeDebug, () => Callable.From(ToggleLook).CallDeferred()); AddChild(_debugBlock);
        GetViewport().SizeChanged += ResizePanel;
        ResizePanel(); Hide();
    }

    /// <summary>Opens the window on <paramref name="view"/>; ARC-UI-064: <paramref name="art"/>, the original look's view and parts (null:
    /// the diagnostic window only).</summary>
    public void Open(AreaBarterView view, string? message = null, (AreaInventoryView Inventory, AreaBarterFrame Frame)? art = null)
    {
        _openings++;
        _area.ResetStill(); _area.ResetLoot(); Show(); Render(view, message, art);
    }

    /// <summary>ARC-SCRIPT-3603 (0x575770): the item held on this window's cursor goes back; it never left its place.</summary>
    public void PutBackHeld() => _area.PutBack();

    /// <summary>The merchant's word for the thing the pointer, or the focus of the pad, came to rest on; null is none.</summary>
    internal void Rest(AreaBarter barter, AreaBarterText text, string? item)
    {
        Rests++;
        _area.Rested(item);
        if (barter.Hover(item) is not { } quote || quote == text.Quote && quote == text.Message) return;
        text.Say(quote);
        ShowQuote(quote);
    }

    /// <summary>How often something came to rest here.</summary>
    internal int Rests { get; private set; }

    /// <summary>The merchant's answer to a stake for the thing, before it is made; the bet box shows it too.</summary>
    internal AreaBarterGambleCheck AskBet(AreaBarter barter, AreaBarterText text, string item)
    {
        var check = barter.CheckGamble(item);
        text.Say(check.Text);
        ShowQuote(check.Text);
        SetGambleGate(check.Allowed);
        return check;
    }

    private int _openings;
    int IPadThingsWindow.Openings => _openings;
    AreaInventoryView? IPadThingsWindow.CurrentView => ArtView;
    AreaInventoryTexts IPadThingsWindow.Texts => _look?.Texts ?? AreaInventoryTexts.Project("no look");
    string IPadThingsWindow.Told => _message.Text;
    void IPadThingsWindow.Leave() => CloseRequested?.Invoke();

    string IPadExchangeWindow.Exchange(PadExchangeOrder order, string item, EquipmentSlot? slot)
    {
        if (!IsOpen) return string.Empty;
        // What the mouse left on its cursor goes back first.
        PutBackHeld();
        if (order == PadExchangeOrder.Arrange) { SoundRequested?.Invoke(AreaGameBarLayout.ReleaseSound); ArrangeRequested?.Invoke(); }
        else if (PadExchangeReleases.Of(order, trade: true, item, slot) is { } release) DropRequested?.Invoke(release);
        return _message.Text;
    }

    public void CloseView()
    {
        // ARC-UI-3343: a question still up when the window closes ends with it, nothing moves.
        if (_bar is not null) { _bar = null; _quantity.Hide(); _area.Blocked = false; _area.HiddenEntity = null; SetOthersDisabled(false); }
        // ARC-UI-064: an item held on the cursor goes back first (0x575770, IW1): it never left its place.
        _area.PutBack();
        View = null; _art = null; Hide(); _roundView.Visible = false;
        GetViewport().GuiReleaseFocus();
    }

    /// <summary>Shows the new lists; focus stays on the same row index when it still exists. ARC-UI-064: <paramref name="art"/>, the original
    /// look's view and parts (the hero's side, the shown object's grid, the background, the name and the quote line).</summary>
    public void Render(AreaBarterView view, string? message, (AreaInventoryView Inventory, AreaBarterFrame Frame)? art = null)
    {
        ArgumentNullException.ThrowIfNull(view);
        _art = art;
        if (art is { } frame) { _area.SetBarter(frame.Frame); _area.Render(frame.Inventory); }
        var focus = Focusable().FindIndex(button => button.HasFocus());
        foreach (var button in _sellButtons) { _hero.RemoveChild(button); button.QueueFree(); }
        foreach (var button in _buyButtons) { _wares.RemoveChild(button); button.QueueFree(); }
        _sellButtons.Clear(); _buyButtons.Clear();
        View = view;
        var merchant = view.Merchant;
        _header.Text = $"Barter with {merchant.Name}{(merchant.Follower ? " (follower: no prices)" : "")} | hero gold {view.HeroGold} | merchant gold {view.MerchantGold}"
            + $" | haggle {view.Haggle} ({view.Training}) | reaction {view.Reaction} | price multiplier {merchant.Multiplier}"
            + $" | buys {merchant.BuyList.Status}{(merchant.ContainerBuyList is { } box ? $" (container {box.Status})" : "")}"
            + $"{(merchant.Fence ? " | fence" : "")}{(merchant.BuyScript ? " | buy script (not run)" : "")}";
        _heroHeader.Text = $"Hero: {(view.Hero.Count == 0 ? "nothing to sell" : $"{view.Hero.Count} items")}";
        _waresHeader.Text = $"{merchant.Name}{(merchant.Container is null ? "" : " (stock chest)")}: {(view.Wares.Count == 0 ? "nothing to sell" : $"{view.Wares.Count} wares")}";
        foreach (var line in view.Hero) _sellButtons.Add(Add(_hero, $"Sell{_sellButtons.Count + 1}", "Sell", line, view, SellRequested));
        foreach (var line in view.Wares) _buyButtons.Add(Add(_wares, $"Buy{_buyButtons.Count + 1}", "Buy", line, view, BuyRequested));
        _message.Text = message ?? string.Empty;
        _hint.Text = "Click a line to sell or buy it (a stack asks how many first; controller: D-pad, confirm) | Escape or cancel closes | "
            + "PROJECT diagnostic window: no grid, paperdoll, count dialog or quote lines; original UI parity NOT_VERIFIED";
        ApplyLook();
        if (_bar is not null) SetOthersDisabled(true);
        var enabled = Focusable();
        if (enabled.Count > 0) enabled[Math.Clamp(focus < 0 ? 0 : focus, 0, enabled.Count - 1)].GrabFocus();
        ResizePanel(); UpdateRoundView();
    }

    /// <summary>ARC-UI-2615: the debug mode can change this window between the original look and the diagnostic one.</summary>
    private bool LookSwitchable => _diagnosticSwitch && _look is { BarterReady: true } && _art is not null && !_docked;

    private void ToggleLook()
    {
        if (!LookSwitchable) return;
        _diagnosticChosen = !_diagnosticChosen;
        if (View is { } view) Render(view, _message.Text, _art);
    }

    private AreaDebugNote? DescribeDebug() => IsOpen && LookSwitchable ? new(!ArtMode, _message.Text, _panel.Position.X) : null;

    /// <summary>ARC-UI-064: the original look hides the diagnostic lists, buttons and texts (the frame's drags trade, its quote line shows
    /// the messages); ARC-UI-2615: the debug block's key changes to the diagnostic window and back.</summary>
    private void ApplyLook()
    {
        var art = ArtMode;
        // ARC-UI-069: in the opening shop the main menu is up: no round view and no release in its square (IW33, IW34).
        _area.MenuUp = _docked;
        // ARC-UI-3041: the docked frame (the opening shop's) follows the shop's kit body from the first render on.
        if (_docked) _area.SetKitBackdrop(art ? _shopKit : null);
        _area.SetLook(art ? _look : null);
        _area.Visible = art;
        foreach (var control in new Control[] { _header, _scroll, _message, _hint }) control.Visible = !art;
        _close.Visible = !art && !_docked;
        _lookToggle.Visible = !art && LookSwitchable;
        _lookToggle.Text = "Original look";
        // ARC-UI-2615: in the debug mode's diagnostic view the debug block shows the message.
        if (LookSwitchable) _message.Visible = false;
        _panel.AddThemeStyleboxOverride("panel", art ? _originalStyle : _diagnosticStyle);
        // ARC-UI-3136: the diagnostic look (Godot's default font) is developer-only; the original look carries the art grid and stays.
        _panel.Modulate = art || AreaFallbackLook.Allowed ? Colors.White : new Color(1, 1, 1, 0);
    }

    /// <summary>ARC-UI-1740: the bet gate's answer for the item held over the bet box: the box shows its "on" art (passes) or "refused" art.</summary>
    public void SetGambleGate(bool passes) => _area.SetGambleGate(passes);

    /// <summary>ARC-UI-064: puts <paramref name="quote"/> on the original look's quote line (and the diagnostic message) without rebuilding
    /// the window.</summary>
    public void ShowQuote(string quote)
    {
        ArgumentNullException.ThrowIfNull(quote);
        _message.Text = quote;
        if (_art is not { } art) return;
        _art = (art.Inventory, art.Frame with { Quote = quote });
        _area.SetBarter(_art.Value.Frame);
    }

    private void UpdateRoundView() => _roundView.Update(_area, IsOpen && ArtMode && !_docked ? HolderView?.Invoke() : null);

    private static Button Add(VBoxContainer column, string name, string verb, AreaBarterLine line, AreaBarterView view, Action<string>? requested)
    {
        var free = view.Merchant.Follower;
        var price = free ? "free" : line.Quote.Price > 0
            ? line.Count > 1 ? $"{line.Quote.Price} each, {(long)line.Quote.Price * line.Count}" : $"{line.Quote.Price}"
            : $"no price ({line.Quote.Refusal})";
        var entity = line.Entity;
        var button = new Button
        {
            Name = name, Text = $"{verb}: {line.Text} — {price}", Alignment = HorizontalAlignment.Left,
            AutowrapMode = TextServer.AutowrapMode.WordSmart, FocusMode = Control.FocusModeEnum.All, Disabled = !free && line.Quote.Price == 0,
        };
        // Rebuild after the emitting button's signal returns: Render frees the buttons.
        button.Pressed += () => Callable.From(() => requested?.Invoke(entity)).CallDeferred();
        column.AddChild(button);
        return button;
    }

    private List<Button> Focusable()
    {
        // ARC-UI-3343: while the question is up the pad moves over its buttons only.
        if (_bar is not null) return [.. _quantityButtons];
        // ARC-UI-064: the original look's diagnostic buttons are hidden (ARC-UI-2615: the debug switch is a key).
        if (ArtMode) return [];
        var list = _sellButtons.Concat(_buyButtons).Where(button => !button.Disabled).ToList();
        list.Add(_close);
        if (_lookToggle.Visible) list.Add(_lookToggle);
        return list;
    }

    public void Navigate(int direction)
    {
        var enabled = Focusable();
        if (enabled.Count == 0) return;
        var focus = enabled.FindIndex(button => button.HasFocus());
        enabled[Math.Clamp(focus < 0 ? 0 : focus + direction, 0, enabled.Count - 1)].GrabFocus();
    }

    public void Confirm()
    {
        var focused = Focusable().FirstOrDefault(button => button.HasFocus());
        if (focused is not null) focused.EmitSignal(BaseButton.SignalName.Pressed);
    }

    private void ResizePanel()
    {
        if (_panel is null) return;
        if (ArtMode && _docked)
        {
            // ARC-UI-069: the window's 800 × 400 at the screen's (0, 41) of the menu's 800 × 600 screen, at the bars' whole factor (as the
            // shop's strips, AreaShopArtView).
            var screen = GetViewport().GetVisibleRect().Size;
            // ARC-UI-2575: with the Steamwoven layout the screen's body lies in the window zone at the layout's unit scale; ARC-UI-2924: the docked window is the opening shop's barter, a two-strip screen,
            // so it stands on the fitted plate with the shop's strips (AreaShopArtView).
            if (AreaGameBarPanel.TwoStripScreen(screen) is { } zone)
            {
                var unit = (float)zone.Scale;
                _area.FitScale(unit);
                _panel.Size = new(AreaShopArtLayout.Window.Width * unit, AreaInventoryDrag.FrameHeight * unit);
                _panel.Position = new(MathF.Round((float)zone.X + AreaShopArtLayout.Window.X * unit), MathF.Round((float)zone.Y + AreaShopArtLayout.Window.Y * unit));
                return;
            }
            var factor = AreaGameBarPanel.ScreenFactor(screen);
            _area.FitScale(factor);
            var (wx, wy, ww, _) = AreaShopArtLayout.Window;
            _panel.Size = new(ww * factor, AreaInventoryDrag.FrameHeight * factor);
            _panel.Position = new(AreaGameBarPanel.ScreenLeft(screen, factor) + wx * factor,
                MathF.Round((screen.Y - AreaPremadeBrowserArtLayout.ScreenHeight * factor) / 2) + wy * factor);
            return;
        }
        if (ArtMode)
        {
            // ARC-UI-064: the window's 800 × 400 at its place between the bars, scaled to the free part
            // (as the inventory window's original look).
            if (AreaInventoryGridArea.PlaceInZone(_panel, _area, GetViewport().GetVisibleRect().Size)) return;
            var (top, free) = AreaGameBarPanel.WindowArea(GetViewport().GetVisibleRect().Size);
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
        var width = Math.Max(1, Math.Min(1040, size.X - 48));
        var reserve = _docked ? DockReserve : 0;
        // ARC-UI-2615: the debug block at the top left (no margin beside the window) is not covered.
        // ARC-UI-3353: the diagnostic window lies between the strips (the list scrolls) and below the block.
        var (stripTop, _) = AreaGameBarPanel.FreeArea(size);
        var windowTop = _docked ? 24 : Math.Max(Math.Max(24, stripTop), _debugBlock.TopReserve);
        var bottom = _docked ? size.Y - reserve - 16 : size.Y - Math.Max(24, AreaGameBarPanel.BottomInset);
        AreaDebugBlock.PlaceDiagnostic(_panel, _scroll, _columns.GetCombinedMinimumSize().Y, width, (size.X - width) / 2, windowTop, bottom, atTop: _docked);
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
