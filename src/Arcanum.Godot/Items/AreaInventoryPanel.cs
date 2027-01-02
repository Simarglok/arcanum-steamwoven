using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-004 diagnostic inventory window: the PC's list (items taken from the world, in order) and, when a dead NPC is
/// looted, that body's current list with a take button per item and "take all". ARC-UI-015: above the list the paper doll (the
/// nine wear slots, a take-off button per worn item), a wear button per slot an item can go to, and the weight line. ARC-UI-019: above the
/// lists the doll and the hero's grid, where the mouse picks an item up and drops it (<see cref="AreaInventoryGridArea"/>); the buttons stay
/// for the keyboard and the controller. It renders an <see cref="AreaInventoryView"/>; the app runs every transfer through the session.
/// ARC-UI-029: the quantity window (<see cref="AskQuantity"/>, the original's interface mode 13) asks how many units of a stack move;
/// while it is up only its buttons and keys act.
/// </summary>
public partial class AreaInventoryPanel : CanvasLayer, IAreaQuantityHost, IPadExchangeWindow
{
    internal PanelContainer _panel = null!;
    internal Label _header = null!;
    internal Label _pc = null!;
    private VBoxContainer _use = null!;
    internal readonly List<Button> _useButtons = new();
    internal readonly List<Button> _pickButtons = new();
    internal readonly List<Button> _repairButtons = new();
    internal readonly List<Button> _dropButtons = new();
    internal Label _doll = null!;
    private VBoxContainer _wear = null!;
    internal readonly List<Button> _wearButtons = new();
    internal readonly List<Button> _takeOffButtons = new();
    internal readonly List<(string Entity, EquipmentSlot Slot)> _wearTargets = new();
    private Label _lootHeader = null!;
    private VBoxContainer _loot = null!;
    internal Label _message = null!;
    private Label _hint = null!;
    private VBoxContainer _body = null!;
    internal Button _takeAll = null!;
    private Button _close = null!;
    private ScrollContainer _scroll = null!;
    private HBoxContainer _columns = null!;
    internal AreaInventoryGridArea _area = null!;
    internal readonly List<Button> _buttons = new();
    private AreaInventoryView? _view;
    // ARC-UI-029: the quantity window's row, its buttons (All, +1, −1, Accept, Cancel) and its state while it asks.
    internal VBoxContainer _quantity = null!;
    private VBoxContainer _contents = null!;
    internal Label _quantityLabel = null!;
    internal readonly List<Button> _quantityButtons = new();
    internal QuantityBar? _bar;
    private string _quantityName = string.Empty;
    // ARC-UI-051: the original look of the player's own window, the owner's choice of the diagnostic view instead, the button that
    // switches between them and the panel's two backgrounds.
    private AreaInventoryArtLook? _look;
    private bool _diagnosticChosen;
    private bool _diagnosticSwitch;
    private Button _lookToggle = null!;
    private StyleBoxFlat _diagnosticStyle = null!;
    private readonly StyleBoxEmpty _originalStyle = new();
    // ARC-UI-054: the round view's copy of the game view (ARC-UI-064: the component the barter panel shares).
    private AreaRoundView _roundView = null!;
    public event Action? CloseRequested;
    /// <summary>ARC-UI-054: the window's holder on the screen for the round view: its foot point in canvas units and the game view's
    /// zoom (canvas units per game pixel); null when it is not drawn.</summary>
    public Func<(Vector2 Foot, float Zoom)?>? HolderView { get; set; }
    /// <summary>ARC-UI-1908: the stored portraits' small images the frame draws where the original's image function answers a portrait.</summary>
    public Func<int, Texture2D?>? PortraitTextures { get => _area.PortraitTextures; set => _area.PortraitTextures = value; }
    /// <summary>ARC-UI-029: the quantity window's Accept (or Enter) with the count shown, 0 too (QW4).</summary>
    public event Action<int>? QuantityAccepted;
    /// <summary>ARC-UI-029: the quantity window's Cancel: nothing moves.</summary>
    public event Action? QuantityCancelled;
    public event Action<string>? TakeRequested;
    public event Action? TakeAllRequested;
    /// <summary>ARC-DEV-339 (B54): the original look's arrange button was pressed and released (ledger IW37).</summary>
    public event Action? ArrangeRequested;
    /// <summary>ARC-UI-1924 (IW46): a stat hot spot of the original look was pressed or entered (its stat lines).</summary>
    public event Action<AreaStatRequest>? StatRequested;
    /// <summary>ARC-DEV-339: the arrange button's press (3000) and release (3001) sounds.</summary>
    public event Action<int>? SoundRequested;
    /// <summary>The rules in play for the frame's buttons (<see cref="AreaInventoryGridArea.InterfaceRules"/>).</summary>
    public Func<InterfaceRuleProfile?>? InterfaceRules { get; set; }
    /// <summary>ARC-SKILLS-010: in steal mode, plants the hero's item on the NPC (one pick-pocket attempt).</summary>
    public event Action<string>? PlantRequested;
    /// <summary>ARC-SKILLS-005: use a healing item of the PC's list on the PC; ARC-UI-025: use any item of the hero's as a right click on
    /// it does (the item use 0x462CC0 with the hero as user and target, IW5).</summary>
    public event Action<string>? UseRequested;
    /// <summary>ARC-MAGIC-1128: with <see cref="TargetPicking"/> a left press on an item of the own window names it as the spell's target (ledger IW44).</summary>
    public event Action<string>? ItemPicked;
    /// <summary>ARC-MAGIC-1128: the gamepad's way back from the choice of an item cancels the cursor over the window.</summary>
    public event Action? PickCancelled;
    /// <summary>A right release on no item while the window picks a target: the game view gets it.</summary>
    public event Action? PickRightReleased;
    /// <summary>ARC-MAGIC-1128: a spell's cursor (interface mode 1) stands over the window.</summary>
    public bool TargetPicking { get => _area.TargetPicking; set => _area.TargetPicking = value; }
    /// <summary>ARC-UI-035: the pointer rested on another item of the doll or the grid (its entity) or on none (null).</summary>
    public event Action<string?>? PointerStill;
    /// <summary>ARC-UI-049: use a written item of the PC's list (read it, or register a schematic document).</summary>
    public event Action<string>? ReadRequested;
    /// <summary>ARC-SKILLS-006: lockpicks chosen to pick a lock (the original's use of lockpicks on an object).</summary>
    public event Action<string>? PickRequested;
    /// <summary>ARC-SKILLS-007: an item chosen for the hero's Repair skill (the original's skill-bar repair on an inventory item).</summary>
    public event Action<string>? RepairRequested;
    /// <summary>ARC-UI-015: put a PC item into a wear slot (the original's drop of a held item on a doll slot).</summary>
    public event Action<string, EquipmentSlot>? WearRequested;
    /// <summary>ARC-UI-015: take the item of a wear slot off into the pack (the original's drop of a worn item on the grid).</summary>
    public event Action<EquipmentSlot>? TakeOffRequested;
    /// <summary>ARC-UI-019: the held item was released on the doll or the grid (or elsewhere: put back).</summary>
    public event Action<AreaInventoryDrop>? DropRequested;
    /// <summary>ARC-UI-063: the held item was released in the own window's round view: the map drop onto the game cursor (IW18).</summary>
    public event Action<AreaInventoryHeld>? MapDropRequested;
    public bool IsOpen => Visible;

    /// <summary>ARC-UI-029: the quantity window is up.</summary>
    public bool Asking => _bar is not null;
    /// <summary>ARC-UI-1884: the quantity window's count and maximum while it asks (the original's art pane draws them), null otherwise.</summary>
    public QuantityBar? Quantity => _bar;
    private bool _quantityRowHidden;

    /// <summary>
    /// ARC-UI-1884: the original's art pane in the bottom strip shows the question, so the diagnostic row is not drawn (hidden: <paramref name="hidden"/>); its
    /// buttons stay focusable for the keyboard and the pad but take no mouse.
    /// </summary>
    public void HideQuantityRow(bool hidden)
    {
        if (hidden == _quantityRowHidden) return;
        _quantityRowHidden = hidden;
        _quantity.Modulate = hidden ? new Color(1, 1, 1, 0) : Colors.White;
        foreach (var button in _quantityButtons) button.MouseFilter = hidden ? Control.MouseFilterEnum.Ignore : Control.MouseFilterEnum.Stop;
    }

    /// <summary>The quantity row's text size on the bottom strip, in original units: no smaller than the message window's text.</summary>
    private const int QuantityRowFontSize = 13;

    /// <summary>
    /// ARC-UI-2615: while the bars show, the quantity row stands on <paramref name="host"/>, the bottom strip's message window (where the original asks the quantity, ledger QW2), never over or around the
    /// window; null puts it back above the frame (no bars: a self-test). A focused button keeps the focus across the move.
    /// </summary>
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
    /// <summary>The looted holder's entity, or null in the plain inventory view.</summary>
    public string? Holder => IsOpen ? _view?.Holder : null;

    /// <summary>ARC-SKILLS-010: a Plant press for the smoke (the button's own signal).</summary>
    internal void EmitPlantForSelfTest(string item) => PlantRequested?.Invoke(item);
    internal AreaInventoryView? ViewForSelfTest => _view;
    internal AreaDebugBlock _debugBlock = null!;

    /// <summary>ARC-UI-2764: the switch to the diagnostic view and the original look's message are a debug and self-test path (ARC-UI-2615: both in the debug block outside the window); false (the default) draws neither in play.</summary>
    public bool DiagnosticSwitch
    {
        get => _diagnosticSwitch;
        set { _diagnosticSwitch = value; if (!value) _diagnosticChosen = false; if (_view is { } view && IsOpen) Render(view, _message.Text); }
    }

    /// <summary>ARC-UI-051: the window shows the original look: its art read, the player's own window (mode 0) and the diagnostic view not
    /// chosen. ARC-UI-052: a loot window (mode 2) too when the loot arts read; ARC-UI-065: and the steal window (mode 3) on the same frame.</summary>
    public bool ArtMode => _look is not null && !_diagnosticChosen && OriginalAvailable;

    /// <summary>The open view has an original look: the player's own window, or a loot or steal window with the loot arts.</summary>
    private bool OriginalAvailable => _view is { Holder: null } || _view is not null && _look is { LootReady: true };

    /// <summary>ARC-UI-052: the open window's view (null when closed).</summary>
    public AreaInventoryView? CurrentView => IsOpen ? _view : null;

    AreaInventoryTexts IPadThingsWindow.Texts => _look?.Texts ?? AreaInventoryTexts.Project("no look");
    /// <inheritdoc/>
    public int Openings { get; private set; }

    /// <summary>An order of the pad: the request the same act makes with the mouse, or with its button of the diagnostic window.</summary>
    /// <returns>What the act wrote into the status line; empty when it wrote nothing.</returns>
    internal string Order(PadBagOrder order, string item, EquipmentSlot? slot, int? cell = null) => TellOf(() =>
    {
        switch (order)
        {
            case PadBagOrder.Use: UseRequested?.Invoke(item); break;
            case PadBagOrder.Read: ReadRequested?.Invoke(item); break;
            case PadBagOrder.PickLock: PickRequested?.Invoke(item); break;
            case PadBagOrder.Repair: RepairRequested?.Invoke(item); break;
            case PadBagOrder.Choose: ItemPicked?.Invoke(item); break;
            case PadBagOrder.Lift: _area.TellLifted(item); break;
            case PadBagOrder.Arrange: PressArrange(); break;
            default:
                if (PadBagReleases.Of(order, item, slot, cell) is { } release) DropRequested?.Invoke(release);
                // The occupant of a place comes onto the cursor of the window; the pad has none, so it is put back at once.
                if (order == PadBagOrder.Wear) PutBackHeld();
                break;
        }
    });

    string IPadExchangeWindow.Exchange(PadExchangeOrder order, string item, EquipmentSlot? slot) => TellOf(() =>
    {
        if (order == PadExchangeOrder.TakeAll) TakeAllRequested?.Invoke();
        else if (order == PadExchangeOrder.Arrange) PressArrange();
        else if (PadExchangeReleases.Of(order, trade: false, item, slot) is { } release) DropRequested?.Invoke(release);
        if (order == PadExchangeOrder.Wear) PutBackHeld();
    });

    void IPadThingsWindow.Leave() => CloseRequested?.Invoke();

    private void PressArrange() { SoundRequested?.Invoke(AreaGameBarLayout.ReleaseSound); ArrangeRequested?.Invoke(); }

    private string TellOf(Action act)
    {
        if (!IsOpen) return string.Empty;
        // What the mouse left on its cursor goes back first; the window would refuse to put the bag in order over it.
        PutBackHeld();
        var before = _message.Text;
        _message.Text = string.Empty;
        act();
        var told = _message.Text;
        if (told.Length == 0) _message.Text = before;
        return told;
    }

    string IPadThingsWindow.Told => _message.Text;

    /// <summary>B while a spell or an item waits for a thing: the right press on no thing.</summary>
    internal void CancelPick() => PickCancelled?.Invoke();

    /// <summary>ARC-UI-051: sets the original look the window can show (null: the diagnostic window only).</summary>
    public void SetArtLook(AreaInventoryArtLook? look)
    {
        _look = look;
        if (_view is { } view && IsOpen) Render(view, _message.Text);
    }

    public override void _Ready()
    {
        Layer = 4;
        _panel = new PanelContainer { Name = "AreaInventory", MouseFilter = Control.MouseFilterEnum.Stop };
        _diagnosticStyle = new StyleBoxFlat
        {
            BgColor = new Color(14 / 255f, 16 / 255f, 22 / 255f, 1f), // ARC-UI-3353: opaque, the test-mode panel under the window does not show through
            ContentMarginLeft = 16, ContentMarginRight = 16, ContentMarginTop = 12, ContentMarginBottom = 12,
        };
        _panel.AddThemeStyleboxOverride("panel", _diagnosticStyle);
        AddChild(_panel);
        var contents = _contents = new VBoxContainer(); _panel.AddChild(contents);
        _header = new Label { Modulate = new Color(.7f, .75f, .8f), AutowrapMode = TextServer.AutowrapMode.WordSmart };
        // 43 items fit the PC's list on real data; the columns scroll inside the window.
        var columns = _columns = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true };
        _scroll.AddChild(columns);
        var left = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        var right = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _pc = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _doll = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _wear = new VBoxContainer();
        left.AddChild(new Label { Text = "Worn (paper doll)", Modulate = new Color(1f, .85f, .55f) }); left.AddChild(_doll); left.AddChild(_wear);
        left.AddChild(new Label { Text = "PC (taken from the world)", Modulate = new Color(1f, .85f, .55f) }); left.AddChild(_pc);
        _use = new VBoxContainer(); left.AddChild(_use);
        _lootHeader = new Label { Modulate = new Color(1f, .85f, .55f), AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _loot = new VBoxContainer();
        _takeAll = new Button { Name = "TakeAll", Text = "Take all", Alignment = HorizontalAlignment.Left, FocusMode = Control.FocusModeEnum.All };
        _takeAll.Pressed += () => Callable.From(() => TakeAllRequested?.Invoke()).CallDeferred();
        foreach (var control in new Control[] { _lootHeader, _loot, _takeAll }) right.AddChild(control);
        columns.AddChild(left); columns.AddChild(right);
        _message = new Label { Modulate = new Color(.6f, .8f, .65f), AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _close = new Button { Name = "Close", Text = "Close", Alignment = HorizontalAlignment.Left, FocusMode = Control.FocusModeEnum.All };
        _close.Pressed += () => CloseRequested?.Invoke();
        _hint = new Label { Modulate = new Color(.55f, .6f, .65f), AutowrapMode = TextServer.AutowrapMode.WordSmart };
        // ARC-UI-3353: the hint text scrolls with the lists, so the window's fixed part (and the drawing) stays small between the strips.
        _scroll.RemoveChild(columns);
        _body = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _body.AddChild(columns); _body.AddChild(_hint); _scroll.AddChild(_body);
        _area = new AreaInventoryGridArea { Name = "DollAndGrid" };
        _area.DropRequested += drop => DropRequested?.Invoke(drop);
        _area.UseRequested += held => UseRequested?.Invoke(held.Entity);
        _area.ItemPicked += held => ItemPicked?.Invoke(held.Entity);
        _area.PickCancelled += () => PickRightReleased?.Invoke();
        _area.PointerStill += item => PointerStill?.Invoke(item);
        _area.TakeAllRequested += () => TakeAllRequested?.Invoke();
        _area.ArrangeRequested += () => ArrangeRequested?.Invoke();
        _area.StatRequested += request => StatRequested?.Invoke(request);
        _area.SoundRequested += id => SoundRequested?.Invoke(id);
        _area.InterfaceRules = () => InterfaceRules?.Invoke();
        _area.HoleReleased += () => CloseRequested?.Invoke();
        _area.MapDropRequested += held => MapDropRequested?.Invoke(held);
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
        _lookToggle = new Button { Name = "LookToggle", Flat = true, FocusMode = Control.FocusModeEnum.All, Alignment = HorizontalAlignment.Left, Visible = false };
        _lookToggle.Pressed += () => Callable.From(ToggleLook).CallDeferred();
        foreach (var control in new Control[] { _header, _quantity, _area, _scroll, _message, _close, _lookToggle }) contents.AddChild(control);
        _roundView = new AreaRoundView(); AddChild(_roundView);
        _debugBlock = AreaDebugBlock.For(DescribeDebug, () => Callable.From(ToggleLook).CallDeferred()); AddChild(_debugBlock);
        GetViewport().SizeChanged += ResizePanel;
        ResizePanel(); Hide();
    }

    /// <summary>ARC-UI-054: the round view shows the game view around the holder (IW33) while the original look is up.</summary>
    internal bool RoundViewShown => _roundView.Visible;

    private void UpdateRoundView() => _roundView.Update(_area, IsOpen && ArtMode && !_standsBack ? HolderView?.Invoke() : null);

    public void Open(AreaInventoryView view, string? message = null)
    {
        Openings++;
        _area.ResetStill(); _area.ResetLoot(); Show(); Render(view, message);
    }

    /// <summary>ARC-UI-019: puts an item on the cursor (a wear move's occupant).</summary>
    public void Hold(AreaInventoryHeld? held) => _area.Hold(held);

    /// <summary>ARC-UI-022: the item held on the cursor, or null (a key 1..0 drops it on a hotkey entry).</summary>
    public AreaInventoryHeld? Held => _area.Held;

    /// <summary>The release of an item dragged off its hotkey entry over this window's frame, taken as a held item's release there; false when the point is not on the frame.</summary>
    internal bool TakeRelease(string item, Vector2 screen)
    {
        var at = _area.GetGlobalTransformWithCanvas().AffineInverse() * screen;
        if (!IsOpen || Asking || !_area.IsVisibleInTree() || _area.Blocked || !new Rect2(Vector2.Zero, _area.Size).HasPoint(at)) return false;
        _area.Hold(new(item, null, 0));
        _area.ReleaseAt(at / _area._scale);
        return true;
    }

    /// <summary>ARC-SCRIPT-3603 (0x575770): the item held on this window's cursor goes back; it never left its place.</summary>
    public void PutBackHeld() => _area.PutBack();

    public void CloseView()
    {
        // ARC-UI-029: a question still up goes with the window (nothing moves).
        EndQuantity();
        // An item held on the cursor goes back first (0x575770, IW1): it never left its place.
        _area.PutBack();
        _view = null; Hide(); _roundView.Visible = false;
        GetViewport().GuiReleaseFocus();
    }

    /// <summary>Shows the new lists; focus stays on the same row index when it still exists.</summary>
    public void Render(AreaInventoryView view, string? message)
    {
        ArgumentNullException.ThrowIfNull(view);
        var focus = Focusable().FindIndex(button => button.HasFocus());
        foreach (var button in _buttons) { _loot.RemoveChild(button); button.QueueFree(); }
        _buttons.Clear();
        foreach (var button in _useButtons.Concat(_pickButtons).Concat(_repairButtons)) { _use.RemoveChild(button); button.QueueFree(); }
        _useButtons.Clear(); _pickButtons.Clear(); _repairButtons.Clear();
        foreach (var button in _takeOffButtons.Concat(_wearButtons).Concat(_dropButtons)) { _wear.RemoveChild(button); button.QueueFree(); }
        _takeOffButtons.Clear(); _wearButtons.Clear(); _wearTargets.Clear(); _dropButtons.Clear();
        _view = view;
        _area.Render(view);
        ApplyLook();
        // ARC-UI-3422: the original look hides every diagnostic text and button, so they are built only when the diagnostic window shows (or a self-test reads them).
        _diagnosticBuilt = !ArtMode;
        if (_diagnosticBuilt) BuildDiagnostic(view);
        var looting = view.Holder is not null;
        _lootHeader.Visible = looting; _loot.Visible = looting; _takeAll.Visible = looting && !view.Steal && !view.Contents;
        if (looting) _takeAll.Disabled = view.Loot.Count == 0;
        _message.Text = message ?? string.Empty;
        if (_bar is not null) SetOthersDisabled(true);
        ShowMessageLine();
        // ARC-UI-051: in the original look only the switch takes focus, so a pad or the keyboard can reach the diagnostic buttons.
        var enabled = Focusable();
        if (enabled.Count > 0) enabled[Math.Clamp(focus < 0 ? 0 : focus, 0, enabled.Count - 1)].GrabFocus();
        ResizePanel(); UpdateRoundView();
    }

    private bool _diagnosticBuilt;

    /// <summary>ARC-UI-3422: the diagnostic window's texts and buttons for <paramref name="view"/> (the Render parts the original look hides).</summary>
    private void BuildDiagnostic(AreaInventoryView view)
    {
        _header.Text = $"Inventory | PC items {view.Pc.Count} | gold {view.Gold} | {AmmoText(view.Ammo)}" + (view.Carry is { } carry ? " | " + CarryText(carry) : string.Empty)
            + (view.Holder is null ? string.Empty : view.Contents ? " | contents of a container (See Contents)" : view.Steal ? " | picking a pocket" : " | looting a dead NPC");
        _doll.Text = view.Doll.Count == 0 ? "(no hero: nothing can be worn)"
            : string.Join("\n", view.Doll.Select(slot => $"{AreaInventoryHost.SlotName(slot.Slot)}: {slot.Name ?? "-"}"));
        foreach (var slot in view.Doll.Where(slot => slot.Entity is not null))
        {
            var wearSlot = slot.Slot;
            var off = new Button
            {
                Name = $"TakeOff{_takeOffButtons.Count + 1}", Text = $"Take off ({AreaInventoryHost.SlotName(wearSlot)}): {slot.Name}", Alignment = HorizontalAlignment.Left,
                AutowrapMode = TextServer.AutowrapMode.WordSmart, FocusMode = Control.FocusModeEnum.All,
            };
            off.Pressed += () => Callable.From(() => TakeOffRequested?.Invoke(wearSlot)).CallDeferred();
            _wear.AddChild(off); _takeOffButtons.Add(off);
        }
        foreach (var line in view.Pc.Where(line => line.WearSlots.Count > 0))
            foreach (var wearSlot in line.WearSlots)
            {
                var entity = line.Entity;
                var wear = new Button
                {
                    Name = $"Wear{_wearButtons.Count + 1}", Text = $"Wear ({AreaInventoryHost.SlotName(wearSlot)}): {line.Text}", Alignment = HorizontalAlignment.Left,
                    AutowrapMode = TextServer.AutowrapMode.WordSmart, FocusMode = Control.FocusModeEnum.All,
                };
                wear.Pressed += () => Callable.From(() => WearRequested?.Invoke(entity, wearSlot)).CallDeferred();
                _wear.AddChild(wear); _wearButtons.Add(wear); _wearTargets.Add((entity, wearSlot));
            }
        // ARC-UI-025: the drop icon for the keyboard and the controller: one button per held item (a worn one from its slot).
        foreach (var line in view.Pc)
        {
            var held = new AreaInventoryHeld(line.Entity, view.Doll.FirstOrDefault(slot => slot.Entity == line.Entity)?.Slot, 0);
            var drop = new Button
            {
                Name = $"Drop{_dropButtons.Count + 1}", Text = "Drop on the ground: " + line.Text, Alignment = HorizontalAlignment.Left,
                AutowrapMode = TextServer.AutowrapMode.WordSmart, FocusMode = Control.FocusModeEnum.All,
            };
            drop.Pressed += () => Callable.From(() => DropRequested?.Invoke(new(AreaInventoryDropKind.DropToGround, held))).CallDeferred();
            _wear.AddChild(drop); _dropButtons.Add(drop);
        }
        _pc.Text = view.Pc.Count == 0 ? "(nothing taken yet)" : string.Join("\n", view.Pc.Select((line, index) => $"{index + 1}. {line.Text}"));
        foreach (var line in view.Pc.Where(line => line.Usable))
        {
            var entity = line.Entity;
            var use = new Button
            {
                Name = $"Use{_useButtons.Count + 1}", Text = "Use: " + line.Text, Alignment = HorizontalAlignment.Left,
                AutowrapMode = TextServer.AutowrapMode.WordSmart, FocusMode = Control.FocusModeEnum.All,
            };
            use.Pressed += () => Callable.From(() => UseRequested?.Invoke(entity)).CallDeferred();
            _use.AddChild(use); _useButtons.Add(use);
        }
        foreach (var line in view.Pc.Where(line => line.Written))
        {
            var entity = line.Entity;
            var read = new Button
            {
                Name = $"Read{_useButtons.Count + 1}", Text = "Read: " + line.Text, Alignment = HorizontalAlignment.Left,
                AutowrapMode = TextServer.AutowrapMode.WordSmart, FocusMode = Control.FocusModeEnum.All,
            };
            read.Pressed += () => Callable.From(() => ReadRequested?.Invoke(entity)).CallDeferred();
            _use.AddChild(read); _useButtons.Add(read);
        }
        foreach (var line in view.Pc.Where(line => line.Lockpick))
        {
            var entity = line.Entity;
            var pick = new Button
            {
                Name = $"Pick{_pickButtons.Count + 1}", Text = "Pick a lock with: " + line.Text, Alignment = HorizontalAlignment.Left,
                AutowrapMode = TextServer.AutowrapMode.WordSmart, FocusMode = Control.FocusModeEnum.All,
            };
            pick.Pressed += () => Callable.From(() => PickRequested?.Invoke(entity)).CallDeferred();
            _use.AddChild(pick); _pickButtons.Add(pick);
        }
        foreach (var line in view.Pc.Where(line => line.Repairable))
        {
            var entity = line.Entity;
            var repair = new Button
            {
                Name = $"Repair{_repairButtons.Count + 1}", Text = "Repair: " + line.Text, Alignment = HorizontalAlignment.Left,
                AutowrapMode = TextServer.AutowrapMode.WordSmart, FocusMode = Control.FocusModeEnum.All,
            };
            repair.Pressed += () => Callable.From(() => RepairRequested?.Invoke(entity)).CallDeferred();
            _use.AddChild(repair); _repairButtons.Add(repair);
        }
        var looting = view.Holder is not null;
        if (looting)
        {
            _lootHeader.Text = view.Contents ? $"{view.HolderTitle} (contents): {(view.Loot.Count == 0 ? "empty" : $"{view.Loot.Count} items")}"
                : view.Steal ? $"{view.HolderTitle} (picking its pocket): {view.Loot.Count} items"
                : $"{view.HolderTitle} (dead): {(view.Loot.Count == 0 ? "nothing left" : $"{view.Loot.Count} items")}";
            foreach (var line in view.Loot)
            {
                var entity = line.Entity;
                var button = new Button
                {
                    Name = $"Take{_buttons.Count + 1}", Text = (view.Contents ? "Contents: " : view.Steal ? "Steal: " : "Take: ") + line.Text, Alignment = HorizontalAlignment.Left,
                    AutowrapMode = TextServer.AutowrapMode.WordSmart, FocusMode = Control.FocusModeEnum.All,
                };
                // Rebuild after the emitting button's signal returns: Render frees the buttons.
                button.Pressed += () => Callable.From(() => TakeRequested?.Invoke(entity)).CallDeferred();
                _loot.AddChild(button); _buttons.Add(button);
            }
            // Steal mode plants the hero's items one by one, its coins as their one pile (ARC-SKILLS-010).
            if (view.Steal)
                foreach (var (entity, text) in view.Pc.Select(line => (line.Entity, line.Text)).Concat(view.Gold > 0 ? [(SessionHeroGrid.GoldEntity, $"gold ×{view.Gold}")] : []))
                {
                    var plant = new Button
                    {
                        Name = $"Plant{_buttons.Count + 1}", Text = "Plant: " + text, Alignment = HorizontalAlignment.Left,
                        AutowrapMode = TextServer.AutowrapMode.WordSmart, FocusMode = Control.FocusModeEnum.All,
                    };
                    plant.Pressed += () => Callable.From(() => PlantRequested?.Invoke(entity)).CallDeferred();
                    _loot.AddChild(plant); _buttons.Add(plant);
                }
        }
        _hint.Text = (view.Contents ? "See Contents: the items are only shown, nothing in this window can be picked, moved or taken (ledger XR16) | "
                : view.Steal ? "Steal or Plant is one pick-pocket attempt (4 action points in a turn-based round); a caught thief's window closes | "
                : looting ? "Click an item to take it (controller: D-pad, confirm) | " : string.Empty)
            + (_useButtons.Count > 0 ? "Use (or a right click) uses an item on the hero; the Use icon uses a held item (Shift: on the hero) | " : string.Empty)
            + (view.Pc.Any(line => line.Written) ? "Read opens a written item (a schematic document registers) | " : string.Empty)
            + (_pickButtons.Count > 0 ? "Pick a lock closes the window; then press a door or window | " : string.Empty)
            + (_repairButtons.Count > 0 ? "Repair uses the hero's Repair skill on a damaged item | " : string.Empty)
            + (_wearButtons.Count + _takeOffButtons.Count > 0 ? "Wear puts an item into a slot (an occupant goes back to the pack); Take off moves it to the pack | " : string.Empty)
            + "Mouse: press an item of the doll or grid and release it on a grid cell or a slot (an occupant comes onto the cursor), on Drop to drop it on the hero's tile or on Use to use it"
            + (view.Unplaced.Count > 0 ? $" | no room in the grid: {string.Join(", ", view.Unplaced)}" : string.Empty)
            + " | a gold or ammunition stack asks how many units move (keypad digits, Backspace, Enter; Escape cancels)"
            + " | I, Escape or cancel closes | PROJECT diagnostic window: no throw from the map; original UI parity NOT_VERIFIED";
        // ARC-UI-029: a re-render while the quantity window is up keeps the rest of the window inert.
        // ARC-RES-1327 (XR16): the See Contents window moves nothing: every action button is inert, only the close stays.
        if (view.Contents)
            foreach (var button in _useButtons.Concat(_pickButtons).Concat(_repairButtons).Concat(_buttons).Concat(_takeOffButtons).Concat(_wearButtons).Concat(_dropButtons)) button.Disabled = true;
    }

    /// <summary>ARC-UI-3422: a self-test reads the diagnostic buttons of a window in the original look: they are built then, as Render would have.</summary>
    internal void EnsureDiagnosticForSelfTest()
    {
        if (_diagnosticBuilt || _view is not { } view) return;
        _diagnosticBuilt = true; BuildDiagnostic(view);
        if (_bar is not null) SetOthersDisabled(true);
    }

    /// <summary>ARC-UI-2615: the original look has no message line in the window (the original prints none there); in the debug mode's diagnostic
    /// view the debug block shows it; a diagnostic window with no switch (its art did not read) wraps it itself.</summary>
    private void ShowMessageLine() => _message.Visible = !ArtMode && !LookSwitchable;

    /// <summary>ARC-UI-2615: the debug mode can change this window between the original look and the diagnostic one.</summary>
    private bool LookSwitchable => _diagnosticSwitch && _look is not null && OriginalAvailable;

    private void ToggleLook()
    {
        if (!LookSwitchable) return;
        _diagnosticChosen = !_diagnosticChosen;
        if (_view is { } view) Render(view, _message.Text);
    }

    private AreaDebugNote? DescribeDebug() => IsOpen && LookSwitchable ? new(!ArtMode, _message.Text, _panel.Position.X) : null;

    /// <summary>ARC-UI-051: the original look hides the diagnostic lists, buttons and texts (their actions stay: the doll, the grid, the
    /// boxes and a right click); ARC-UI-2615: the debug block's key changes to the diagnostic window and back.</summary>
    private void ApplyLook()
    {
        var art = ArtMode;
        _area.SetLook(art ? _look : null);
        foreach (var control in new Control[] { _header, _scroll, _close, _hint }) control.Visible = !art;
        _lookToggle.Visible = !art && LookSwitchable;
        _lookToggle.Text = "Original look";
        _panel.AddThemeStyleboxOverride("panel", art ? _originalStyle : _diagnosticStyle);
        // ARC-UI-3136: the diagnostic look (Godot's default font) is developer-only; the original look carries the art grid and stays.
        _panel.Modulate = !_standsBack && (art || AreaFallbackLook.Allowed) ? Colors.White : new Color(1, 1, 1, 0);
    }

    /// <summary>The gamepad's own window stands over the world, so this one is open but not drawn.</summary>
    internal bool StandsBack { set { if (_standsBack != value) { _standsBack = value; ApplyLook(); UpdateRoundView(); } } }
    private bool _standsBack;

    private List<Button> Focusable()
    {
        // ARC-UI-029: while the quantity window asks only its buttons take focus.
        if (_bar is not null) return _quantityButtons.ToList();
        // ARC-UI-051: the original look's diagnostic buttons are hidden (ARC-UI-2615: the debug switch is a key).
        if (ArtMode) return [];
        var list = _useButtons.Concat(_pickButtons).Concat(_repairButtons).Concat(_buttons).ToList();
        if (_takeAll.Visible && !_takeAll.Disabled) list.Add(_takeAll);
        // ARC-UI-015: the doll's buttons come after the earlier ones, so the first focus (a confirm right after opening) stays where it was.
        list.AddRange(_takeOffButtons.Concat(_wearButtons).Concat(_dropButtons));
        list.Add(_close);
        return list;
    }

    /// <summary>
    /// ARC-UI-029: opens the quantity window over a stack of <paramref name="maximum"/> units of <paramref name="name"/> (bar mode 9,
    /// ledger QW2, QW3): the count starts at 0; the rest of the window, the doll and the grid do nothing until Accept or Cancel (QW6).
    /// </summary>
    public void AskQuantity(string name, int maximum, string? message = null)
    {
        // A held item goes back to its place first (0x575770, QW1).
        _area.PutBack();
        _bar = QuantityBar.Open(maximum);
        _quantityName = name;
        // The strip's host shows with the row: the row takes the focus now, before the bars' next pass.
        _quantity.GetParent<Control>().Show();
        _quantity.Show(); _area.Blocked = true;
        SetOthersDisabled(true);
        ShowQuantity();
        _message.Text = message ?? string.Empty;
        ShowMessageLine();
        _quantityButtons[0].GrabFocus();
        ResizePanel();
    }

    /// <summary>ARC-UI-029: one press on the quantity window (its buttons, the keypad digits, Backspace or Delete).</summary>
    public void PressQuantity(QuantityAction action, int digit = 0)
    {
        if (_bar is not { } bar) return;
        _bar = bar.Apply(action, digit);
        ShowQuantity();
    }

    /// <summary>ARC-UI-029: Accept (or Enter): the question ends and the count shown goes to the app.</summary>
    public void AcceptQuantity()
    {
        if (_bar is not { } bar) return;
        EndQuantity();
        QuantityAccepted?.Invoke(bar.Count);
    }

    /// <summary>ARC-UI-029: Cancel (or Escape): the question ends and nothing moves.</summary>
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
        _quantity.Hide(); _area.Blocked = false;
        SetOthersDisabled(false);
        // The app re-renders after every answer; this restores the buttons if it does not.
        if (_view is { } view) Render(view, _message.Text);
    }

    private void ShowQuantity() =>
        _quantityLabel.Text = _bar is { } bar ? $"How many of {_quantityName}? {bar.Count.ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(QuantityBar.Digits)} of {bar.Maximum}  " : string.Empty;

    private void SetOthersDisabled(bool disabled)
    {
        foreach (var button in _useButtons.Concat(_pickButtons).Concat(_repairButtons).Concat(_buttons).Concat(_takeOffButtons).Concat(_wearButtons)
            .Concat(_dropButtons).Append(_takeAll).Append(_close)) button.Disabled = disabled || button == _takeAll && (_view?.Loot.Count ?? 0) == 0;
    }

    /// <summary>ARC-UI-029: the four ammunition counts after the gold (ledger IW9).</summary>
    internal static string AmmoText(IReadOnlyList<int> ammo)
    {
        int At(int type) => type < ammo.Count ? ammo[type] : 0;
        return $"arrows {At(0)} | bullets {At(1)} | charges {At(2)} | fuel {At(3)}";
    }

    /// <summary>ARC-UI-015: the original's weight lines (ledger IW9): the carried weight, and the encumbrance level with the weight
    /// up to which it holds (the carry weight times the level's threshold).</summary>
    internal static string CarryText(Arcanum.Session.SessionHeroCarry carry) =>
        $"weight {carry.Weight} | encumbrance level {carry.Level} (up to {CarryRules.Threshold(carry.Level, carry.CarryWeight)} of {carry.CarryWeight})";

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
        // ARC-UI-018: inside the part the interface bars leave free.
        var view = GetViewport().GetVisibleRect().Size;
        var (top, size) = ArtMode ? AreaGameBarPanel.WindowArea(view) : AreaGameBarPanel.FreeArea(view);
        if (ArtMode)
        {
            // ARC-UI-051: the window's 800 × 400 at its place between the bars, scaled to the free part. ARC-UI-2615: the panel holds the frame
            // alone (the quantity row is on the bottom strip, the debug rows in the debug block); only without bars (a self-test) is the quantity
            // row above the frame, and the scale leaves room for it.
            // ARC-UI-2575: with the Steamwoven layout the frame lies in the window zone at the layout's unit scale.
            if (AreaInventoryGridArea.PlaceInZone(_panel, _area, GetViewport().GetVisibleRect().Size)) return;
            var frameWidth = 0f;
            for (var pass = 0; pass < 2; pass++)
            {
                var others = Math.Max(0, _panel.GetCombinedMinimumSize().Y - _area.CustomMinimumSize.Y);
                var scale = Math.Max(.25f, Math.Min(size.X / AreaInventoryDrag.FrameWidth, (size.Y - others) / AreaInventoryDrag.FrameHeight));
                _area.FitScale(scale);
                frameWidth = AreaInventoryDrag.FrameWidth * scale;
                _panel.Size = new(frameWidth, 0);
            }
            _panel.Size = new(frameWidth, 0);
            _panel.Size = new(frameWidth, Math.Min(_panel.GetCombinedMinimumSize().Y, size.Y));
            _panel.Position = new(AreaGameBarPanel.FreeLeft + (size.X - frameWidth) / 2, top);
            return;
        }
        // ARC-UI-2615: the debug block at the top left (no margin beside the window) is not covered.
        // ARC-UI-3353: the diagnostic window lies between the strips (the list scrolls) and below the block.
        var bottom = top + size.Y;
        top = Math.Max(top, _debugBlock.TopReserve);
        var width = Math.Max(1, Math.Min(960, size.X - 48));
        // ARC-UI-3353: the art grid takes what the rest of the window leaves (down to .4 of its size, the list gives way first), so the help text under it stays above the bottom strip.
        const float gridLeast = .4f;
        _area.Fit(AreaInventoryDrag.FrameWidth * gridLeast, gridLeast);
        _scroll.CustomMinimumSize = new(0, 60);
        _panel.Size = new(width, 0);
        var fixedHeight = Math.Max(0, _panel.GetCombinedMinimumSize().Y - 60 - _area.CustomMinimumSize.Y);
        var budget = Math.Max(0, bottom - top - 8 - fixedHeight - 60);
        _area.Fit(Math.Min(width - 32, budget * AreaInventoryDrag.FrameWidth / AreaInventoryDrag.FrameHeight), gridLeast);
        AreaDebugBlock.PlaceDiagnostic(_panel, _scroll, _body.GetCombinedMinimumSize().Y, width, AreaGameBarPanel.FreeLeft + (size.X - width) / 2, top, bottom, atTop: false);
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
