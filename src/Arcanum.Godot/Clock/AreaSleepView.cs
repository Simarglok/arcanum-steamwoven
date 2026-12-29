using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-1363: the sleep and wait window in the original's look (<see cref="AreaSleepLayout"/>, ledger SZ13, SWB6, SWB7): the window art 565 with, for each
/// length, a push button of art 293 (idle, down, lit) and its line of <c>sleepUI.mes</c> in the white font art 229. A control of the window art's size placed at
/// (573, 42) of the original's screen (the strips' scale in the Steamwoven layout, else the bars' whole factor); the pointer over it never reaches the world. A left press goes down (sound 3000) and the
/// release over the same button presses it (sound 3001, <see cref="RowPressed"/>). PROJECT: a button takes the pointer on its art's rectangle, not its opaque
/// pixels; the controller's focus row is drawn lit; a line is drawn from its rectangle's top left, wrapped at its width. A press hides nothing (0x57B710): the buttons stay
/// and a second press restarts the rest.
/// </summary>
public partial class AreaSleepView : Control
{
    internal IReadOnlyDictionary<int, Texture2D[]> _art = new Dictionary<int, Texture2D[]>();
    private AreaArtFontFace? _font;
    private IReadOnlyList<string> _labels = [];
    internal readonly AreaSleepButtons _buttons = new();
    // ARC-UI-1200: the pack's frames and buttons are area-resampled at the window's own device scale (claimed at every draw).
    private AreaDeviceScale? _claim;
    private AreaDeviceScale Claim => _claim ??= new(this);

    /// <summary>A button was pressed (0-based row).</summary>
    public event Action<int>? RowPressed;
    /// <summary>An interface sound of the buttons (3000 press, 3001 release).</summary>
    public event Action<int>? SoundRequested;

    /// <summary>The window's art and font read and are set.</summary>
    public bool ArtSet => _font is not null && _art.ContainsKey(AreaSleepLayout.BackgroundArt) && _art.ContainsKey(AreaSleepLayout.ButtonArt);
    internal int RowCount => _labels.Count;
    /// <summary>ARC-UI-1200: the window's device scale (what its pack frames are resampled at) and its textures by art number, every frame (the native smoke).</summary>
    internal float DeviceScale() => Claim.Current();
    internal AreaSleepButtons Buttons => _buttons;
    /// <summary>The interface sounds the buttons asked for, newest last (self-test and smoke).</summary>
    internal List<int> SoundsForSelfTest { get; } = [];

    private void Sound(int id) { SoundsForSelfTest.Add(id); SoundRequested?.Invoke(id); }

    public override void _Ready()
    {
        Name = "SleepWindow";
        MouseFilter = MouseFilterEnum.Stop;
        TextureFilter = TextureFilterEnum.Nearest;
        Visible = false;
        AreaArtTextDraw.Prepare(this);
        AddChild(_kitPanel);
        AddChild(_kitFaces);
    }

    // ARC-UI-5230: the toggles of the kit (plate.fatebut) over the art's rectangles, through the face layer.
    internal readonly AreaKitFaceLayer _kitFaces = new();
    // ARC-UI-3335: the window's panel of the kit and its soft shadow, behind the lines and the toggles.
    internal readonly AreaKitPanelLayer _kitPanel = new();
    private (Vector2 Size, float Scale) _placedIn;

    // The window hangs from the top strip at the strips' scale, so a new place or scale of the strips places it again. Subscribed on entering the tree, as _ExitTree lets go.
    public override void _EnterTree()
    {
        AreaGameBarPanel.TopScreenChanged += Place;
        InterfaceHd.Changed += QueueRedraw;
    }

    public void SetArt(IReadOnlyDictionary<int, Texture2D[]> art, AreaArtFontFace font)
    {
        Claim.Release();
        _art = art ?? throw new ArgumentNullException(nameof(art));
        _font = font ?? throw new ArgumentNullException(nameof(font));
        if (_art.TryGetValue(AreaSleepLayout.BackgroundArt, out var window) && window.Length > 0) Size = new Vector2(window[0].GetWidth(), window[0].GetHeight());
        // ARC-UI-2510: the textures are the window's own from the moment they are handed over, so none of them ever paints at another view's scale (the draw claims them again).
        Claim.Claim(_art, AreaSleepLayout.BackgroundArt, AreaSleepLayout.ButtonArt);
        QueueRedraw();
    }

    /// <summary>Forgets the art (the module changed); the host sets it again when the new one has read.</summary>
    public void ClearArt()
    {
        Claim.Release();
        _art = new Dictionary<int, Texture2D[]>(); _font = null;
        QueueRedraw();
    }

    /// <summary>Shows the window with the line of each button.</summary>
    public void Open(IReadOnlyList<string> labels)
    {
        _labels = labels ?? throw new ArgumentNullException(nameof(labels));
        _buttons.Reset();
        Visible = true;
        Place();
        QueueRedraw();
    }

    public void CloseView()
    {
        _buttons.Reset();
        Visible = false;
    }

    /// <summary>The window at (573, 42) of the original's screen at the strips' scale while the Steamwoven layout is on, else at the whole factor (ARC-UI-6067).</summary>
    public void Place()
    {
        var (position, scale) = AreaGameBarPanel.StripsWindow(GetViewportRect().Size, AreaSleepLayout.ScreenX, AreaSleepLayout.ScreenY);
        Scale = new Vector2(scale, scale);
        Position = position;
        AreaFloaterLayer.FilterFor(this, scale);
        // Another window size can be another step of the kit, and another scale paints the text and the frames anew. The host places the window every frame, so only a change redraws it.
        if (_placedIn == (GetViewportRect().Size, scale)) return;
        _placedIn = (GetViewportRect().Size, scale);
        QueueRedraw();
    }

    /// <summary>The controller's focus row (PROJECT; drawn lit); null none.</summary>
    public int? Focus
    {
        get => _buttons.Focus;
        set { if (_buttons.Focus != value) { _buttons.Focus = value; QueueRedraw(); } }
    }

    /// <summary>The controller's confirm: the focused row (the first when none is) presses as a click on it (sounds 3000 then 3001).</summary>
    public bool Confirm()
    {
        if (_labels.Count == 0) return false;
        Press(Math.Min(_buttons.Focus ?? 0, _labels.Count - 1));
        return true;
    }

    /// <summary>A press on a row as a click on it (sounds 3000 then 3001).</summary>
    internal void Press(int row)
    {
        foreach (var sound in new[] { AreaGameBarLayout.PressSound, AreaGameBarLayout.ReleaseSound }) Sound(sound);
        RowPressed?.Invoke(row);
    }

    internal int ButtonFrames() => _art.TryGetValue(AreaSleepLayout.ButtonArt, out var frames) ? Math.Max(1, frames.Length) : 1;

    internal (int Width, int Height) ButtonSize() =>
        _art.TryGetValue(AreaSleepLayout.ButtonArt, out var frames) && frames.Length > 0 ? (frames[0].GetWidth(), frames[0].GetHeight()) : (0, 0);

    private int? RowAt(Vector2 at)
    {
        var (width, height) = ButtonSize();
        return AreaSleepLayout.RowAt(at.X, at.Y, width, height, _labels.Count);
    }

    public override void _Draw()
    {
        if (_font is not { } font) { _kitFaces.Show([]); _kitPanel.Visible = false; return; }
        Claim.Claim(_art, AreaSleepLayout.BackgroundArt, AreaSleepLayout.ButtonArt);
        if (!_kitPanel.Show(AreaSleepLayout.BackgroundArt, Size) && AreaCharacterArtDraw.Art(_art, AreaSleepLayout.BackgroundArt) is { } window)
            DrawTextureRect(window, new Rect2(0, 0, window.GetWidth(), window.GetHeight()), false);
        var frames = ButtonFrames();
        var width = (int)Size.X;
        var faces = new List<AreaKitFaceLayer.Item>();
        for (var row = 0; row < _labels.Count; row++)
        {
            var (bx, by) = AreaSleepLayout.ButtonAt(row);
            var frame = AreaGameBarLayout.Frame(_buttons.Look(row), frames);
            if (AreaCharacterArtDraw.Art(_art, AreaSleepLayout.ButtonArt, frame) is { } button)
            {
                var rect = new Rect2(bx, by, button.GetWidth(), button.GetHeight());
                if (AreaKitFlatFaces.Item(AreaSleepLayout.ButtonArt, frame, rect, this) is { } face) faces.Add(face);
                else DrawTextureRect(button, rect, false);
            }
            AreaCharacterArtDraw.Lines(this, AreaSleepLayout.TextField(row, width), _labels[row], font, AreaSleepLayout.TextColour);
        }
        _kitFaces.Show(faces);
    }

    public override void _ExitTree()
    {
        AreaGameBarPanel.TopScreenChanged -= Place;
        InterfaceHd.Changed -= QueueRedraw;
        _claim?.Release();
    }

    public override void _Notification(int what)
    {
        if (what != NotificationMouseExit || _buttons.Hovered is not { } hovered) return;
        _buttons.Exit(hovered);
        QueueRedraw();
    }

    public override void _GuiInput(InputEvent input)
    {
        switch (input)
        {
            case InputEventMouseMotion motion:
                var over = RowAt(motion.Position);
                if (over == _buttons.Hovered) break;
                if (_buttons.Hovered is { } left) _buttons.Exit(left);
                if (over is { } entered) _buttons.Enter(entered);
                QueueRedraw();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } press:
                if (RowAt(press.Position) is { } row)
                {
                    foreach (var sound in _buttons.Press(row).Sounds) Sound(sound);
                    QueueRedraw();
                }
                AcceptEvent();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } release:
                var effect = _buttons.Release(RowAt(release.Position));
                foreach (var sound in effect.Sounds) Sound(sound);
                QueueRedraw();
                if (effect.Act is { } act) RowPressed?.Invoke(act);
                AcceptEvent();
                break;
            case InputEventMouseButton:
                AcceptEvent();
                break;
        }
    }
}
