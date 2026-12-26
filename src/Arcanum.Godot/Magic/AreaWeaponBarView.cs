using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>One button of the magick weapon pane: the item's spell slot (its place), the slot's spell and its icon's frames (null when the
/// art did not read).</summary>
public sealed record AreaWeaponBarSlot(int Slot, int Spell, Texture2D[]? Frames);

/// <summary>What the magick weapon parts of the bottom strip show: the weapon button's frames and whether it shows, and, in bar mode 8,
/// the mode's background and the slots' buttons.</summary>
public sealed record AreaWeaponBarLook(Texture2D[]? Button, bool ButtonShown, Texture2D? Background, bool PaneShown, IReadOnlyList<AreaWeaponBarSlot> Slots);

/// <summary>
/// ARC-UI-2304: the original's magick weapon button and pane (bar mode 8) drawn in the bottom strip of <see cref="AreaGameBarPanel"/>, in
/// the strip's frame (ledger BM6, IP1–IP10): the button `MagickWeapon_Butt` at (161, 443) while the wielded weapon qualifies, and in mode 8
/// the background `MagickWeapon_Rot` at (196, 492) with an icon button per shown spell slot at slot i's place (353 + …, 542). The buttons
/// are the bar's push buttons (GB3, GB4): down while held over them, lit under the pointer. It raises what the pointer does on them; the app
/// decides (the weapon button toggles mode 8 on the release over it, a slot activates its spell on the release over it, a right press on a
/// slot starts a hotkey drag).
/// </summary>
public partial class AreaWeaponBarView : Control
{
    private const int ButtonPlace = -1;
    internal TextureRect _button = null!, _background = null!;
    internal readonly TextureRect[] _slots = new TextureRect[MagickWeaponPaneRules.SlotButtonX.Count];
    internal AreaWeaponBarLook? _look;
    // The place held down with the left button and the one under the pointer (ButtonPlace the weapon button, else a slot).
    private int? _held, _hovered;
    internal readonly AreaKitPane _kit;

    public AreaWeaponBarView() => _kit = new(Render);

    // ARC-UI-5204: the weapon button's kit face (art 563, plate.magickweapon_butt), through the round-part layer (its rect stays for the pointer).
    internal readonly AreaKitRoundPartsLayer _rings = new();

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

    private void KitChanged()
    {
        if (IsNodeReady()) Render();
    }

    /// <summary>A left press on the weapon button and its release (and whether over the button).</summary>
    public event Action? ButtonPressed;
    public event Action<bool>? ButtonReleased;
    /// <summary>A left press on a slot's button and its release (and whether over the button).</summary>
    public event Action<int>? SlotPressed;
    public event Action<int, bool>? SlotReleased;
    /// <summary>A right press on a slot's button: the original starts a drag onto the hotkey bar (type 4, IP9).</summary>
    public event Action<int>? SlotRightPressed;
    /// <summary>The pointer entered a slot's button (its slot).</summary>
    public event Action<int>? SlotEntered;

    public override void _Ready()
    {
        Name = "MagickWeaponPane";
        MouseFilter = MouseFilterEnum.Ignore;
        Size = new Vector2(AreaGameBarLayout.ScreenWidth, AreaGameBarLayout.BottomHeight);
        _background = new TextureRect { Name = "Background", Position = Local(MagickWeaponPaneRules.BackgroundX, MagickWeaponPaneRules.BackgroundY), MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        AddChild(_background);
        AddChild(_kit);
        _button = Place("Button", Local(MagickWeaponPaneRules.ButtonX, MagickWeaponPaneRules.ButtonY), ButtonPlace);
        for (var s = 0; s < _slots.Length; s++)
        {
            _slots[s] = Place("Slot" + s, Local(MagickWeaponPaneRules.SlotButtonX[s], MagickWeaponPaneRules.SlotButtonY), s);
            _slots[s].Size = new Vector2(MagickWeaponPaneRules.SlotButtonSize, MagickWeaponPaneRules.SlotButtonSize);
        }
        AddChild(_rings);
        Render();
    }

    /// <summary>The strip is the bottom one (origin 0, 441): screen coordinates become the strip's own.</summary>
    private static Vector2 Local(int x, int y) => new(x, y - AreaGameBarLayout.BottomTop);

    private TextureRect Place(string name, Vector2 position, int place)
    {
        var rect = new TextureRect { Name = name, Position = position, MouseFilter = MouseFilterEnum.Stop, Visible = false };
        rect.GuiInput += input => PlaceInput(rect, input, place);
        rect.MouseEntered += () => { _hovered = place; Render(); if (place != ButtonPlace) SlotEntered?.Invoke(place); };
        rect.MouseExited += () => { if (_hovered == place) _hovered = null; Render(); };
        AddChild(rect);
        return rect;
    }

    private void PlaceInput(Control rect, InputEvent input, int place)
    {
        if (input is not InputEventMouseButton click) return;
        if (click.ButtonIndex == MouseButton.Right)
        {
            if (!click.Pressed || place == ButtonPlace) return;
            rect.AcceptEvent();
            SlotRightPressed?.Invoke(place);
            return;
        }
        if (click.ButtonIndex != MouseButton.Left) return;
        rect.AcceptEvent();
        if (click.Pressed)
        {
            _held = place;
            Render();
            if (place == ButtonPlace) ButtonPressed?.Invoke(); else SlotPressed?.Invoke(place);
            return;
        }
        // Godot sends the release to the control that took the press; it is over the button when it lands inside it.
        var over = _held == place && new Rect2(Vector2.Zero, rect.Size).HasPoint(click.Position);
        _held = null;
        Render();
        if (place == ButtonPlace) ButtonReleased?.Invoke(over); else SlotReleased?.Invoke(place, over);
    }

    /// <summary>ARC-UI-4794 (as ARC-UI-3690): a window that loses the focus during a press gets no release through <c>gui_input</c>, so the press is let go here, over nothing: nothing is activated and no sound plays.</summary>
    public override void _Notification(int what)
    {
        if (what != NotificationWMWindowFocusOut || _held is not { } place) return;
        _held = null;
        Render();
        if (place == ButtonPlace) ButtonReleased?.Invoke(false); else SlotReleased?.Invoke(place, false);
    }

    /// <summary>ARC-UI-5204: a check puts the weapon button in a state without a pointer: lit (<paramref name="hover"/>) or down (<paramref name="held"/>, over the button); the view redraws.</summary>
    internal void SetButtonStateForSelfTest(bool hover, bool held)
    {
        _hovered = hover || held ? ButtonPlace : null;
        _held = held ? ButtonPlace : null;
        if (IsNodeReady()) Render();
    }

    /// <summary>Draws <paramref name="look"/>.</summary>
    public void Bind(AreaWeaponBarLook look)
    {
        _look = look ?? throw new ArgumentNullException(nameof(look));
        if (_held is { } held && !Shows(held)) _held = null;
        if (_hovered is { } hovered && !Shows(hovered)) _hovered = null;
        if (IsNodeReady()) Render();
    }

    private bool Shows(int place) => place == ButtonPlace ? _look is { ButtonShown: true } : _look is { PaneShown: true } look && look.Slots.Any(slot => slot.Slot == place);

    private void Render()
    {
        var look = _look;
        _background.Texture = look is { PaneShown: true } ? look.Background : null;
        _background.Visible = _background.Texture is not null;
        _kit.Show(MagickWeaponPaneRules.BackgroundArt, _background);
        var rings = new List<AreaKitRoundPartsLayer.Item>();
        var frame = DrawPlace(_button, look is { ButtonShown: true } ? look.Button : null, ButtonPlace);
        AreaKitRingButtonRect.Apply(_button, MagickWeaponPaneRules.ButtonArt, frame, rings);
        _rings.Show(rings);
        for (var s = 0; s < _slots.Length; s++)
            DrawPlace(_slots[s], look is { PaneShown: true } ? look.Slots.FirstOrDefault(slot => slot.Slot == s)?.Frames : null, s);
    }

    // A button's frame (GB4): down while held with the pointer over it; lit (two steps) under the pointer; else idle. A button whose art did
    // not read is not shown (no invisible area takes the pointer).
    private int DrawPlace(TextureRect rect, Texture2D[]? frames, int place)
    {
        rect.Visible = frames is { Length: > 0 };
        if (frames is not { Length: > 0 }) return 0;
        var held = _held == place;
        var hovered = _hovered == place;
        var look = held && hovered ? AreaBarButtonLook.Down : hovered && !held ? AreaBarButtonLook.Hovered : AreaBarButtonLook.Idle;
        var frame = AreaGameBarLayout.Frame(look, frames.Length);
        rect.Texture = frames[frame];
        if (place == ButtonPlace) rect.Size = rect.Texture.GetSize();
        return frame;
    }
}
