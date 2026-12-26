using Arcanum.Presentation;
using Arcanum.Simulation.Magic;
using Godot;

namespace Arcanum.TerrainViewer;

/// <param name="Art">Each art's frames, by interface art number (the slot and plugged arts and the spell icons).</param>
public sealed record AreaMaintainBarLook(IReadOnlyList<AreaMaintainSlotLook> Slots, Func<int, Texture2D[]?> Art);

/// <summary>
/// ARC-MAGIC-026: the original's maintain bar on the top strip (<see cref="AreaMaintainBarLayout"/>, ledger MB1–MB9): five push buttons
/// drawn with their slot art or their run's spell icon (idle frame, down frame while held, GB4), a closed slot with its plugged art
/// over it and no pointer. A press raises <see cref="SlotPressed"/>, the release <see cref="SlotReleased"/> (whether over the slot);
/// the pointer entering or leaving an open slot raises <see cref="SlotEntered"/>/<see cref="SlotLeft"/>. Placed on the top strip in
/// its frame.
/// </summary>
public partial class AreaMaintainBarView : Control
{
    internal readonly TextureRect[] _slots = new TextureRect[MaintainBarRules.Slots];
    internal readonly TextureRect[] _plugs = new TextureRect[MaintainBarRules.Slots];
    // ARC-UI-3189: the kit's slot and plug pictures (SteamwovenKitTable.FlatFaces), over the arts' own places; the arts' rects keep the pointer and draw nothing while the kit holds the picture.
    internal readonly AreaKitFaceLayer _kitFaces = new();
    private AreaMaintainBarLook? _look;
    private int? _held;

    public event Action<int>? SlotPressed;
    public event Action<int, bool>? SlotReleased;
    public event Action<int>? SlotEntered, SlotLeft;

    public override void _EnterTree()
    {
        InterfaceHd.Changed += ShowKitFaces;
        GetViewport().SizeChanged += ShowKitFaces;
    }

    public override void _ExitTree()
    {
        InterfaceHd.Changed -= ShowKitFaces;
        GetViewport().SizeChanged -= ShowKitFaces;
    }

    public override void _Ready()
    {
        Name = "MaintainBar";
        MouseFilter = MouseFilterEnum.Ignore;
        Size = new Vector2(AreaGameBarLayout.ScreenWidth, AreaGameBarLayout.TopHeight);
        for (var i = 0; i < MaintainBarRules.Slots; i++)
        {
            var slot = i;
            var rect = new TextureRect { Name = "Slot" + i, Position = new Vector2(AreaMaintainBarLayout.SlotX(i), AreaMaintainBarLayout.Y), Size = new Vector2(32, 32) };
            rect.GuiInput += input => SlotInput(slot, rect, input);
            rect.MouseEntered += () => SlotEntered?.Invoke(slot);
            rect.MouseExited += () => SlotLeft?.Invoke(slot);
            _slots[i] = rect;
            AddChild(rect);
            var (px, py) = AreaMaintainBarLayout.PluggedPlace(i);
            _plugs[i] = new TextureRect { Name = "Plugged" + i, Position = new Vector2(px, py), MouseFilter = MouseFilterEnum.Ignore, Visible = false };
            AddChild(_plugs[i]);
        }
        AddChild(_kitFaces);
        Render();
    }

    /// <summary>Draws <paramref name="look"/>.</summary>
    public void Bind(AreaMaintainBarLook look)
    {
        _look = look ?? throw new ArgumentNullException(nameof(look));
        if (IsNodeReady()) Render();
    }

    /// <summary>ARC-UI-4836 (as ARC-UI-4794): the release never comes after the window loses the focus; the press goes, no release is raised, so no spell stops.</summary>
    public override void _Notification(int what)
    {
        if (what != NotificationWMWindowFocusOut || _held is null) return;
        _held = null;
        Render();
    }

    private void SlotInput(int slot, Control rect, InputEvent input)
    {
        if (input is not InputEventMouseButton { ButtonIndex: MouseButton.Left } click) return;
        rect.AcceptEvent();
        if (click.Pressed) { _held = slot; SlotPressed?.Invoke(slot); }
        else
        {
            // Godot sends the release to the control that took the press; it is over the slot when it lands inside it.
            var over = _held == slot && new Rect2(Vector2.Zero, rect.Size).HasPoint(click.Position);
            _held = null;
            SlotReleased?.Invoke(slot, over);
        }
        Render();
    }

    private void Render()
    {
        for (var i = 0; i < MaintainBarRules.Slots; i++)
        {
            var look = _look?.Slots.ElementAtOrDefault(i);
            var closed = look is null || look.Kind == AreaMaintainSlotKind.Closed;
            var frames = look?.Art is { } art ? _look!.Art(art) : null;
            var texture = frames is { Length: > 0 } ? frames[AreaGameBarLayout.Frame(_held == i ? AreaBarButtonLook.Down : AreaBarButtonLook.Idle, frames.Length)] : null;
            _slots[i].Texture = texture;
            if (texture is not null) _slots[i].Size = texture.GetSize();
            // A closed slot's button is disabled (0x553670): it takes no press, release or hover.
            _slots[i].MouseFilter = closed ? MouseFilterEnum.Ignore : MouseFilterEnum.Stop;
            var plug = closed && _look?.Art(AreaMaintainBarLayout.PluggedArt(i)) is { Length: > 0 } plugged ? plugged[0] : null;
            _plugs[i].Texture = plug;
            _plugs[i].Visible = plug is not null;
        }
        ShowKitFaces();
    }

    // The slots first, then the plugs over them. A spell's icon is no kit picture and stays the art's own.
    internal void ShowKitFaces()
    {
        if (!IsNodeReady() || !IsInsideTree()) return;
        var faces = new List<AreaKitFaceLayer.Item>();
        for (var i = 0; i < MaintainBarRules.Slots; i++) Face(_slots[i], _slots[i].Texture is null ? null : _look?.Slots.ElementAtOrDefault(i)?.Art);
        for (var i = 0; i < MaintainBarRules.Slots; i++) Face(_plugs[i], _plugs[i].Visible ? AreaMaintainBarLayout.PluggedArt(i) : null);
        _kitFaces.Show([.. faces]);

        void Face(TextureRect rect, int? art)
        {
            var face = art is { } number && rect.Texture is { } texture ? AreaKitFlatFaces.Item(number, 0, new Rect2(rect.Position, texture.GetSize()), this) : null;
            rect.SelfModulate = face is null ? Colors.White : new Color(1, 1, 1, 0);
            if (face is { } shown) faces.Add(shown);
        }
    }
}
