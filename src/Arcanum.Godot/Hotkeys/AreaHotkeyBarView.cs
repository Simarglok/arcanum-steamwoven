using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>What one hotkey slot shows: its icon (null none), a text in its place when the icon is not ready (an item's name), the
/// count printed on it, whether its icon is hidden (the entry being dragged) and, for an item's type icon, its art number (ARC-UI-5253: the
/// kit may hold its picture).</summary>
public sealed record AreaHotkeySlotLook(Texture2D? Icon, string? StandIn, string? Count, bool Hidden, int? TypeIcon = null);

/// <summary>What the hotkey bar shows: the slot art, the ten slots, the two recent-action buttons' frames (null: an empty action) and
/// the light button's art, unlit and lit.</summary>
public sealed record AreaHotkeyBarLook(Texture2D? Slot, IReadOnlyList<AreaHotkeySlotLook> Slots, IReadOnlyList<Texture2D[]?> Recent, Texture2D? Light, Texture2D? LitLight = null);

/// <summary>
/// ARC-UI-027: the original's hotkey bar drawn on the bottom strip of <see cref="AreaGameBarPanel"/> (in the strip's frame, so it is
/// scaled with it): the ten slots of the top row with their art, icons and counts (0x57E140), the two recent-action buttons and the light
/// button. It raises what the pointer does on them; the app decides with <see cref="HotkeyBarRules"/>. A left press and release over the
/// same slot or button is its click (the button library's release, GB3); a right press on a slot starts a drag; while the app drags, every
/// release anywhere is reported with its point on the original's screen, and the dragged icon follows the pointer. ARC-UI-035: the pointer
/// entering or leaving a slot or a recent-action button is reported (the buttons' enter and leave messages, which show and take away
/// its description, 0x550150 and 0x550720). ARC-UI-3928: with <see cref="Compact"/> it is the window that keeps the slots while F10
/// has hidden the bar (ledger IB19): the same slots 563 rows down on an opaque piece of the strip's art, each over black, without the
/// recent-action and light buttons; the window takes the pointer over its whole rectangle.
/// </summary>
public partial class AreaHotkeyBarView : Control
{
    internal readonly TextureRect[] _slots = new TextureRect[HotkeyBarRules.Entries];
    internal readonly TextureRect[] _icons = new TextureRect[HotkeyBarRules.Entries];
    internal readonly AreaArtLabel[] _standIns = new AreaArtLabel[HotkeyBarRules.Entries];
    internal readonly AreaArtLabel[] _counts = new AreaArtLabel[HotkeyBarRules.Entries];
    internal readonly TextureRect[] _recent = new TextureRect[2];
    internal TextureRect? _light;
    // ARC-UI-5240: the kit's lens of the light button, over the strip's housing (the button's rectangle keeps the pointer).
    internal AreaKitFaceLayer? _lampFace;
    internal int _lampArt = HotkeyBarRules.LightArt;
    private Texture2D? _lampShown;
    private Vector2 _lampCentre;
    // The kit draws the strip under the view (its lamp's housing is there): an empty slot shows the strip's own deep well. (ARC-UI-5890)
    internal bool _kitStrip;
    internal TextureRect _ghost = null!;
    internal Vector2 _ghostHot;
    /// <summary>A drag's picture is drawn now.</summary>
    internal bool PictureShown => _ghost is { Visible: true } && IsVisibleInTree();
    internal AreaPointerLayer _ghostLayer = null!;
    /// <summary>A smoke's pointer in window pixels (a pushed motion does not move the system's); null: the real one.</summary>
    internal Vector2? _pointerForSelfTest;
    internal AreaHotkeyBarLook? _look;
    // ARC-UI-5253: the kit's pictures of the slots' type icons, over the icons and under the names and counts.
    internal readonly AreaKitFaceLayer _kitFaces = new();
    private int? _leftOnSlot;
    private int? _recentHeld;
    private bool _dragging;

    /// <summary>A left press and release over slot <c>entry</c>.</summary>
    public event Action<int>? SlotClicked;
    /// <summary>A right press over slot <c>entry</c>.</summary>
    public event Action<int>? SlotRightPressed;
    /// <summary>A recent-action button went down (its index, the latest 0) or came up (and whether over it).</summary>
    public event Action<int>? RecentPressed;
    public event Action<int, bool>? RecentReleased;
    /// <summary>The light button went down or came up (and whether over it).</summary>
    public event Action? LightPressed;
    public event Action<bool>? LightReleased;
    /// <summary>ARC-UI-035: the pointer entered or left slot <c>entry</c> or recent-action button <c>index</c>.</summary>
    public event Action<int>? SlotEntered, SlotLeft, RecentEntered, RecentLeft;
    /// <summary>While dragging: a mouse button was released at a point of the original's 800 × 600 screen.</summary>
    public event Action<MouseButton, Vector2I, Vector2>? DragReleased;
    /// <summary>A left press anywhere while a drag goes on (the control under the right button would get it, never the world); true when the host took it.</summary>
    public Func<InputEventMouseButton, bool>? DragPressed { get; set; }
    /// <summary>ARC-DEV-306 (B31): whether the inventory window holds an item on its cursor (the app sets it).</summary>
    public Func<bool>? ItemHeld { get; set; }
    /// <summary>ARC-DEV-306 (B31): a left release at a point of the original's screen while an item is held and no slot took the press: the
    /// drag that picked the item up in the inventory window ends over the bar (the window's own area keeps the mouse, so the slot never sees it).</summary>
    public event Action<Vector2I>? ItemReleased;

    /// <summary>A left (true) or right release at a viewport point while nothing is dragged, and whether it is over a slot (ledger ARC-UI-6502): true when it put the game cursor's item back, and then it is no slot's click.</summary>
    public Func<bool, Vector2, int?, bool, bool>? CursorReleased { get; set; }

    private AreaArtFontFace? _countFont;

    /// <summary>ARC-UI-2795: the font of the item entries' counts (art 27, <c>morph15font</c>, white: the font 0x739F88 of HK12); null draws no count.</summary>
    public AreaArtFontFace? CountFont
    {
        get => _countFont;
        set { _countFont = value; foreach (var count in _counts) if (count is not null) count.Face = value; }
    }

    private AreaArtFontFace? _standInFont;

    /// <summary>ARC-UI-2940: the font of the name an item entry shows when its icon art did not read (art 229); null draws no name.</summary>
    public AreaArtFontFace? StandInFont
    {
        get => _standInFont;
        set { _standInFont = value; foreach (var name in _standIns) if (name is not null) name.Face = value; }
    }

    /// <summary>ARC-UI-3928: the hidden bar's window (set before the view is added). Its coordinates are the screen's x and the rows from
    /// <see cref="HotkeyBarRules.HiddenY"/>.</summary>
    public bool Compact { get; init; }

    private int OriginTop => Compact ? HotkeyBarRules.HiddenY : HotkeyBarRules.StripTop;
    private Control? _window;
    private Texture2D? _background;

    /// <summary>ARC-UI-3928: whether a window above the compact view lies over a window point (the app sets it): a release there is not on
    /// a slot. The shown bar is above the windows and needs none.</summary>
    public Func<Vector2, bool>? Covered { get; set; }

    /// <summary>The compact window's picture: the strip's bottom art (null: the fill only).</summary>
    public Texture2D? Background
    {
        get => _background;
        set { if (ReferenceEquals(_background, value)) return; _background = value; _window?.QueueRedraw(); }
    }

    internal Rect2 WindowRectForSelfTest => _window!.GetGlobalRect();

    public override void _Ready()
    {
        Name = Compact ? "HiddenHotkeys" : "HotkeyBar";
        SetNotifyTransform(true); // the kit's pictures keep to the screen's pixels
        MouseFilter = MouseFilterEnum.Ignore;
        Size = new Vector2(AreaGameBarLayout.ScreenWidth, Compact ? HotkeyBarRules.HiddenHeight : AreaGameBarLayout.BottomHeight);
        if (Compact)
        {
            _window = new Control
            {
                Name = "Window", Position = new(HotkeyBarRules.HiddenX, 0), Size = new(HotkeyBarRules.HiddenWidth, HotkeyBarRules.HiddenHeight), MouseFilter = MouseFilterEnum.Stop,
            };
            _window.Draw += () =>
            {
                var size = new Vector2(HotkeyBarRules.HiddenWidth, HotkeyBarRules.HiddenHeight);
                _window.DrawRect(new Rect2(Vector2.Zero, size), Color.Color8(HotkeyBarRules.HiddenFill, HotkeyBarRules.HiddenFill, HotkeyBarRules.HiddenFill));
                if (_background is { } art) _window.DrawTextureRectRegion(art, new Rect2(Vector2.Zero, size), new Rect2(HotkeyBarRules.HiddenArtX, HotkeyBarRules.HiddenArtY, size.X, size.Y));
            };
            AddChild(_window);
        }
        for (var i = 0; i < HotkeyBarRules.Entries; i++)
        {
            var entry = i;
            var slot = new TextureRect
            {
                Name = "Slot" + i, Position = new Vector2(HotkeyBarRules.SlotX[i], HotkeyBarRules.SlotTop), Size = new Vector2(HotkeyBarRules.HitWidth, HotkeyBarRules.IconSize),
                MouseFilter = MouseFilterEnum.Stop,
            };
            slot.GuiInput += input => SlotInput(entry, slot, input);
            slot.MouseEntered += () => SlotEntered?.Invoke(entry);
            slot.MouseExited += () => SlotLeft?.Invoke(entry);
            // A right press takes the whole hit band (0x57E460, from screen y 440, 563 while hidden), which reaches above the slot.
            var bandTop = Compact ? HotkeyBarRules.HiddenY : HotkeyBarRules.BandTop;
            var band = new Control
            {
                Name = "Band" + i, Position = new Vector2(HotkeyBarRules.SlotX[i], bandTop - OriginTop),
                Size = new Vector2(HotkeyBarRules.HitWidth, OriginTop + HotkeyBarRules.SlotTop - bandTop), MouseFilter = MouseFilterEnum.Stop,
            };
            band.GuiInput += input =>
            {
                if (input is not InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true }) return;
                band.AcceptEvent(); SlotRightPressed?.Invoke(entry);
            };
            AddChild(band);
            _slots[i] = slot;
            // The hidden window's slot is cleared black under its frame (0x57E140).
            if (Compact) AddChild(new ColorRect { Name = "Black" + i, Position = slot.Position, Size = slot.Size, Color = Colors.Black, MouseFilter = MouseFilterEnum.Ignore });
            AddChild(slot);
            _icons[i] = new TextureRect
            {
                // IgnoreSize before the size is set (ARC-UI-024's lesson), so a larger icon is clipped to its place instead of growing it.
                Name = "Icon" + i, MouseFilter = MouseFilterEnum.Ignore, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Keep, ClipContents = true,
            };
            AddChild(_icons[i]);
            // ARC-UI-2940: the name of an item entry whose icon art did not read, in the original's text font (art 229; the HD redraw with the HD interface
            // on) and nothing without the font: never Godot's default font.
            _standIns[i] = new AreaArtLabel
            {
                Name = "Name" + i, Position = slot.Position, Size = slot.Size, Align = AreaArtLabel.Alignment.Centre, Middle = true, ClipContents = true, Face = _standInFont,
            };
            // The count is printed at the slot's left + 2 and the strip's top (HK12) in the title font (art 27, white; ARC-UI-2795, exe 0x57E140).
            _counts[i] = new AreaArtLabel { Name = "Count" + i, Position = new Vector2(HotkeyBarRules.SlotX[i] + 2, 0), Size = new Vector2(HotkeyBarRules.HitWidth, 20), Face = _countFont };
        }
        // Every name and count over the kit's pictures.
        AddChild(_kitFaces);
        foreach (var name in _standIns) AddChild(name);
        foreach (var count in _counts) AddChild(count);
        for (var i = 0; i < _recent.Length && !Compact; i++)
        {
            var index = i;
            var (x, y) = HotkeyBarRules.RecentButtons[i];
            var rect = new TextureRect { Name = "Recent" + i, Position = new Vector2(x, y - HotkeyBarRules.StripTop), Size = new Vector2(32, 32), MouseFilter = MouseFilterEnum.Stop };
            rect.GuiInput += input => ButtonInput(rect, input, () => { _recentHeld = index; RecentPressed?.Invoke(index); }, over => { _recentHeld = null; RecentReleased?.Invoke(index, over); });
            rect.MouseEntered += () => RecentEntered?.Invoke(index);
            rect.MouseExited += () => RecentLeft?.Invoke(index);
            _recent[i] = rect;
            AddChild(rect);
        }
        if (!Compact) AddLight();
        _ghost = new TextureRect { Name = "Dragged", MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        _ghostLayer = new AreaPointerLayer { Name = "DraggedLayer" };
        AddChild(_ghostLayer);
        _ghostLayer.AddChild(_ghost);
        Render();
    }

    private void AddLight()
    {
        _light = new TextureRect { Name = "Light", Position = new Vector2(HotkeyBarRules.LightX, HotkeyBarRules.LightY - HotkeyBarRules.StripTop), Size = new Vector2(HotkeyBarRules.LightSize, HotkeyBarRules.LightSize), MouseFilter = MouseFilterEnum.Stop };
        _light.GuiInput += input => ButtonInput(_light, input, () => LightPressed?.Invoke(), over => LightReleased?.Invoke(over));
        AddChild(_light);
        _lampFace = new AreaKitFaceLayer();
        AddChild(_lampFace);
    }

    /// <summary>ARC-UI-5240, per frame: the lamp shows <paramref name="art"/> (<see cref="HotkeyBarRules.LampArt"/>): the kit's lens with its centre at <paramref name="socket"/> (window pixels) while the Steamwoven look holds it and
    /// the kit's strip has the housing, else the art's own frame at the original's place.</summary>
    public void ShowLamp(int art, Vector2? socket)
    {
        if (_light is null || _lampFace is null || !IsNodeReady()) return;
        if (_kitStrip != socket is not null) { _kitStrip = socket is not null; Render(); }
        var face = socket is null ? null : AreaKitFlatFaces.Lamp(art, GetViewportRect().Size);
        var centre = face is null ? Vector2.Zero : GetGlobalTransformWithCanvas().AffineInverse() * socket!.Value;
        if (art == _lampArt && face == _lampShown && centre == _lampCentre) return;
        (_lampArt, _lampShown, _lampCentre) = (art, face, centre);
        RenderLamp();
    }

    private void RenderLamp()
    {
        if (_light is null || _lampFace is null) return;
        _light.Texture = _lampShown is not null ? null : _lampArt == HotkeyBarRules.LitLightArt ? _look?.LitLight ?? _look?.Light : _look?.Light;
        _lampFace.Show(_lampShown is { } lens ? [new(_lampArt, lens, new Rect2(_lampCentre - _light.Size / 2, _light.Size))] : []);
    }

    /// <summary>Draws <paramref name="look"/>.</summary>
    public void Bind(AreaHotkeyBarLook look)
    {
        _look = look ?? throw new ArgumentNullException(nameof(look));
        if (IsNodeReady()) Render();
    }

    /// <summary>The app started (<paramref name="icon"/> follows the pointer, which is at <paramref name="hot"/> in it; null none; nothing of the game covers it) or ended (<paramref name="dragging"/> false) a drag.</summary>
    public void SetDrag(bool dragging, Texture2D? icon, Vector2 hot = default)
    {
        _dragging = dragging;
        _ghostHot = hot;
        _ghost.TextureFilter = AreaPointerLayer.FilterOf(this);
        _ghost.Texture = icon;
        _ghost.Visible = dragging && icon is not null;
        if (_ghost.Visible) FollowPointer();
    }

    /// <summary>ARC-UI-4844 (as ARC-UI-4836): the release never comes after the window loses the focus; the recent-action button's press and the slot's click arm go, nothing is raised.
    /// An item drag in progress belongs to the app (<see cref="SetDrag"/>), not to this view.</summary>
    public override void _Notification(int what)
    {
        if (what == NotificationTransformChanged) { KitChanged(); return; }
        if (what != NotificationWMWindowFocusOut) return;
        _leftOnSlot = null;
        if (_recentHeld is null) return;
        _recentHeld = null;
        Render();
    }

    public override void _EnterTree()
    {
        InterfaceHd.Changed += KitChanged;
        GetViewport().SizeChanged += KitChanged;
    }

    public override void _ExitTree()
    {
        InterfaceHd.Changed -= KitChanged;
        GetViewport().SizeChanged -= KitChanged;
    }

    // How far a control at (point) of the view is moved to its whole pixel, against the view's own move, in the view's units.
    private Vector2 PixelSpare(Vector2 point)
    {
        var at = GetGlobalTransformWithCanvas();
        if (at.Scale.X <= 0 || at.Scale.Y <= 0) return Vector2.Zero;
        return ((at * point + new Vector2(.5f, .5f)).Floor() - (at.Origin + new Vector2(.5f, .5f)).Floor()) / at.Scale - point;
    }

    // The rectangle of the recent-action icon (index) in the kit's strip, in the view's units; null without the kit's plan.
    private Rect2? RecentSeat(int index)
    {
        if (!IsInsideTree() || AreaGameBarPanel.ColumnMenuPlan(GetViewportRect().Size) is not { } plan) return null;
        var (x, y) = IconSeats.Recent(index, plan.Layout.Column.BottomStrip);
        var size = _recent[index].Size;
        return new Rect2(GetGlobalTransformWithCanvas().AffineInverse() * new Vector2((float)x, (float)y) - size / 2, size);
    }

    // ARC-UI-5253: the look or the window's step changed, so the kit's pictures are taken again.
    private void KitChanged()
    {
        if (!IsNodeReady()) return;
        Render();
        // The counts' HD letters are made for the exact device scale, so a new one draws them again. (ARC-UI-6141)
        foreach (var count in _counts) count.QueueRedraw();
    }

    public override void _Process(double delta)
    {
        if (_ghost.Visible) FollowPointer();
    }

    // The pointer is at the picture's hot point (HotkeyBarRules.DragPicture).
    private void FollowPointer()
    {
        _ghostLayer.Follow(this);
        _ghost.Size = _ghost.Texture?.GetSize() ?? Vector2.Zero;
        _ghost.Position = (_pointerForSelfTest is { } at ? GetGlobalTransformWithCanvas().AffineInverse() * at : GetLocalMousePosition()) - _ghostHot;
    }

    /// <summary>ARC-INPUT-1400: asks the viewer whether a mouse button event repeats its button's state (the platform's duplicate); the bar's own _Input runs before the app's.</summary>
    public Func<InputEvent, bool>? DuplicateMouseEvent { get; set; }

    public override void _Input(InputEvent input)
    {
        if (DuplicateMouseEvent?.Invoke(input) == true) return;
        if (_dragging && input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } press && IsVisibleInTree() && DragPressed?.Invoke(press) == true) { GetViewport().SetInputAsHandled(); return; }
        // ARC-DEV-306: a left press anywhere clears a slot press that never got its release (the slot's own input, which runs later, sets it again).
        if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) _leftOnSlot = null;
        if (input is not InputEventMouseButton { Pressed: false } release || !IsVisibleInTree()) return;
        if (release.ButtonIndex is not (MouseButton.Left or MouseButton.Right)) return;
        // The release's point in the strip's frame, then on the original's screen.
        var local = GetGlobalTransformWithCanvas().AffineInverse() * release.Position;
        var screen = new Vector2I((int)MathF.Floor(local.X), (int)MathF.Floor(local.Y) + OriginTop);
        // ARC-UI-3928: under a window the release is the window's: a held item is not the slot's, and a drag ends off the bar.
        var covered = Covered?.Invoke(release.Position) == true;
        if (covered) screen = new(-1, -1);
        if (!_dragging)
        {
            // ARC-DEV-306 (B31): this runs before the window's own area takes the release (input callbacks come before the GUI's), which then
            // finds the cursor empty. A press that began on a slot is the slot's click (a held occupant dropped there), not this.
            if (release.ButtonIndex == MouseButton.Left && _leftOnSlot is null && ItemHeld?.Invoke() == true) ItemReleased?.Invoke(screen);
            var entry = HotkeyBarRules.EntryAt(screen.X, screen.Y, Compact);
            if (!covered && CursorReleased?.Invoke(release.ButtonIndex == MouseButton.Left, release.Position, entry, entry is not null && entry == _leftOnSlot) == true) _leftOnSlot = null;
            return;
        }
        if (release.ButtonIndex == MouseButton.Right) GetViewport().SetInputAsHandled();
        DragReleased?.Invoke(release.ButtonIndex, screen, release.Position);
        // A left release that ended the drag on a slot is no click on it.
        if (!_dragging) _leftOnSlot = null;
    }

    private void SlotInput(int entry, Control slot, InputEvent input)
    {
        if (input is not InputEventMouseButton click) return;
        if (click.ButtonIndex == MouseButton.Right && click.Pressed) { slot.AcceptEvent(); SlotRightPressed?.Invoke(entry); return; }
        if (click.ButtonIndex != MouseButton.Left) return;
        slot.AcceptEvent();
        if (click.Pressed) { _leftOnSlot = entry; return; }
        // Godot sends the release to the control that took the press; it is over the slot when it lands inside it.
        var over = _leftOnSlot == entry && new Rect2(Vector2.Zero, slot.Size).HasPoint(click.Position);
        _leftOnSlot = null;
        if (over) SlotClicked?.Invoke(entry);
    }

    private void ButtonInput(Control button, InputEvent input, Action press, Action<bool> release)
    {
        if (input is not InputEventMouseButton { ButtonIndex: MouseButton.Left } click) return;
        button.AcceptEvent();
        if (click.Pressed) press();
        else release(new Rect2(Vector2.Zero, button.Size).HasPoint(click.Position));
        Render();
    }

    private void Render()
    {
        var look = _look;
        var faces = new List<AreaKitFaceLayer.Item>();
        for (var i = 0; i < HotkeyBarRules.Entries; i++)
        {
            var slot = look?.Slots.ElementAtOrDefault(i);
            _slots[i].Texture = _kitStrip && slot is null or { Hidden: false, Icon: null, StandIn: null, Count: null } ? null : look?.Slot;
            var icon = slot is { Hidden: false } ? slot.Icon : null;
            _icons[i].Visible = icon is not null;
            _icons[i].SelfModulate = Colors.White;
            if (icon is not null)
            {
                var place = HotkeyBarRules.IconPlace(i, icon.GetWidth(), icon.GetHeight());
                _icons[i].Texture = icon;
                _icons[i].Position = new Vector2(place.X, place.Y);
                _icons[i].Size = new Vector2(place.Width, place.Height);
                ItemPictures.DrawnBy(_icons[i], icon);
                // ARC-UI-5253: the kit's picture in the same place, clipped as the art is (its top-left at the art's scale).
                if (slot!.TypeIcon is { } art && IsInsideTree() && AreaKitFlatFaces.Item(art, 0, new Rect2(place.X, place.Y, place.Width, place.Height), this) is { } face)
                {
                    var (width, height) = HotkeyBarRules.IconPart(place, icon.GetWidth(), icon.GetHeight(), face.Texture.GetWidth(), face.Texture.GetHeight());
                    // The renderer moves each icon's own control to a whole pixel, and the slot's art with it; the layer's draws are not moved. The face covers the same pixels, with the picture where it belongs.
                    var spare = PixelSpare(face.Rect.Position);
                    faces.Add(face with { Rect = new Rect2(face.Rect.Position + spare, face.Rect.Size), Part = new Rect2(spare * new Vector2(width / place.Width, height / place.Height), width, height) });
                    _icons[i].SelfModulate = new Color(1, 1, 1, 0);
                }
            }
            _standIns[i].Visible = slot is { Hidden: false, StandIn: not null } && icon is null;
            _standIns[i].Text = slot?.StandIn ?? "";
            _counts[i].Visible = slot is { Hidden: false, Count: not null };
            _counts[i].Text = slot?.Count ?? "";
        }
        for (var i = 0; i < _recent.Length && !Compact; i++)
        {
            var frames = look?.Recent.ElementAtOrDefault(i);
            // A button's frames (GB4): idle 0, down one step; the icons' two frames show frame 0 under the pointer.
            _recent[i].Texture = frames is { Length: > 0 } ? frames[AreaGameBarLayout.Frame(_recentHeld == i ? AreaBarButtonLook.Down : AreaBarButtonLook.Idle, frames.Length)] : null;
            // In the kit's strip the icon stands in the middle of the place its board has for it; the button keeps its own for the pointer. (ARC-UI-6386)
            var seat = _kitStrip && _recent[i].Texture is not null ? RecentSeat(i) : null;
            if (seat is { } at) faces.Add(new(0, _recent[i].Texture, at));
            _recent[i].SelfModulate = seat is null ? Colors.White : new Color(1, 1, 1, 0);
        }
        _kitFaces.Show(faces);
        RenderLamp();
    }
}
