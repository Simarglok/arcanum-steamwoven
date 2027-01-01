using Arcanum.Presentation;
using Arcanum.Presentation.Steamwoven;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-068: the new-character window (window 12) in the original's look (<see cref="AreaNewCharacterArtLayout"/>, ledger MW27–MW29):
/// the strips and the background 765, the character draw it shares with the pre-made browser (<see cref="AreaCharacterArtDraw"/>), the
/// name field (with a closing "|" while typed) and the ten art buttons with their frames, push behaviour and sounds (GB3, GB4, GB7). The
/// pointer over the gender's or the race's band shows that text in the description field (0x5456B0); the band is forgotten when the
/// window opens (0x5446F0 sets the flag to 0). The name field is an art-less button: 3026 when the pointer enters it, 3027 on its
/// press, acting on a release over it, as the menu's text buttons (MW27). A press elsewhere than the field ends the name's typing
/// first (NW8). PROJECT: the focus row has a mark round it and its buttons are lit while the pad or the keys are in hand, until the pointer moves.
/// ARC-UI-3040 (census M08, BD-G): over a complete kit (<see cref="SteamwovenKitScreen.NewCharacter"/>: <c>board.charcreatetopbar</c>, <c>backdrop.createcharacterbase</c>, <c>board.charcreatebottombar</c> of the baked set, <see cref="AreaKitTwoStripLayer"/>)
/// the screen draws none of the original's arts 336, 335 and 765 (<see cref="SteamwovenKitComposer.OwnBackdropArts"/>) and the kit's three parts instead, in the plate's device rectangles; the character draw (it fills its fields black itself), the
/// name field and the buttons are as before. A part the set lacks, holds at another size or does not load gives the screen's own art whole.
/// </summary>
public partial class AreaNewCharacterArtView : Control
{
    private static readonly AreaNewCharacterArtButton[] AllButtons = Enum.GetValues<AreaNewCharacterArtButton>();
    internal IReadOnlyDictionary<int, Texture2D[]> _art = new Dictionary<int, Texture2D[]>();
    // ARC-UI-2575: the pack's frames are area-resampled at this view's own device scale (the unit scale of the Steamwoven layout).
    private AreaDeviceScale? _claim;
    private AreaDeviceScale Claim => _claim ??= new(this);
    private bool _zoned;
    private AreaPremadeBrowserFonts? _fonts;
    internal AreaNewCharacterView? _view;
    internal Texture2D? _portrait;
    private int _focus = -1;
    internal bool _focusLit;
    internal AreaNewCharacterArtButton? _hovered, _pressed;
    private bool _overName, _pressedName;
    internal AreaNewCharacterHover _hover;
    // ARC-UI-3040: the kit's three parts of the screen and the original arts the last draw painted as its backdrop.
    internal readonly AreaKitTwoStripLayer _kit = new(SteamwovenKitScreen.NewCharacter, "twostrip-newcharacter");
    internal IReadOnlyList<int> _ownBackdropDrawn = [];

    /// <summary>A button released over itself after its press.</summary>
    public event Action<AreaNewCharacterArtButton>? ButtonPressed;
    /// <summary>The name field released over itself after its press.</summary>
    public event Action? NameClicked;
    /// <summary>A press not on the name field (it ends the name's typing before any button acts, NW8).</summary>
    public event Action? PressedElsewhere;
    /// <summary>An interface sound (3000/3001 an art button's press and release, 3026/3027 the name field's).</summary>
    public event Action<int>? SoundRequested;
    /// <summary>The hint number of the button under the pointer or null, told at every move and press.</summary>
    public event Action<int?>? HintChanged;

    public bool ArtSet => _fonts is not null;

    public override void _Ready()
    {
        Name = "NewCharacterArt";
        Size = new Vector2(AreaPremadeBrowserArtLayout.ScreenWidth, AreaPremadeBrowserArtLayout.ScreenHeight);
        MouseFilter = MouseFilterEnum.Stop;
        TextureFilter = TextureFilterEnum.Nearest;
        Visible = false;
        AreaArtTextDraw.Prepare(this);
        AddChild(_faces);
        AddChild(_rings);
    }

    public override void _EnterTree() => InterfaceHd.Changed += QueueRedraw;

    public override void _ExitTree() => InterfaceHd.Changed -= QueueRedraw;

    // The rings and the clean domes of the eight arrows, over the kit's background.
    internal readonly AreaKitFaceLayer _faces = new();

    // ARC-UI-3347: the ringed buttons (the cycle arrows) of the kit, through the round-part layer.
    internal readonly AreaKitRoundPartsLayer _rings = new();

    /// <summary>The art's frames by number and the two fonts.</summary>
    public void SetArt(IReadOnlyDictionary<int, Texture2D[]> art, AreaPremadeBrowserFonts fonts)
    {
        Claim.Release();
        _art = art ?? throw new ArgumentNullException(nameof(art));
        _fonts = fonts ?? throw new ArgumentNullException(nameof(fonts));
    }

    /// <summary>Shows <paramref name="view"/> with its portrait (null when it did not read: the field stays black) and the controller's
    /// <paramref name="focus"/> row.</summary>
    public void Render(AreaNewCharacterView view, Texture2D? portrait, int focus)
    {
        ArgumentNullException.ThrowIfNull(view);
        if (_fonts is null) throw new InvalidOperationException("ARC-UI-068: the new-character art is not set");
        // PROJECT: the focus row is lit after a focus move and at an opening with the pad; the pointer takes the light. Opened with the mouse the window is the original's.
        _focusLit = Visible ? _focusLit || focus != _focus : PadInHand;
        if (!Visible) (_hovered, _pressed, _overName, _pressedName, _hover) = (null, null, false, false, AreaNewCharacterHover.None);
        (_view, _portrait, _focus) = (view, portrait, focus);
        Visible = true;
        Place();
        QueueRedraw();
    }

    public void CloseView()
    {
        Visible = false;
        (_hovered, _pressed, _overName, _pressedName, _hover, _view, _portrait) = (null, null, false, false, AreaNewCharacterHover.None, null, null);
        // ARC-UI-3040 (SWI-RUN-5): the body part goes with the screen.
        _kit.Release();
        _faces.Show([]);
        _ownBackdropDrawn = [];
    }

    /// <summary>The screen at the bars' whole factor, centred in the viewport.</summary>
    public void Place()
    {
        var size = GetViewportRect().Size;
        // ARC-UI-2575: with the Steamwoven layout the screen's 800 × 400 body lies in the window zone at the layout's unit scale; ARC-UI-2891: with the column option the whole 800 × 600 screen is fitted to the window's height (SteamwovenColumnMenu.Fit).
        if (AreaGameBarPanel.TwoStripScreen(size) is { } zone)
        {
            Scale = new Vector2((float)zone.Scale, (float)zone.Scale);
            Position = new Vector2((float)zone.X, (float)zone.Y);
            _zoned = true;
            Claim.RedrawIfScaleChanged();
            return;
        }
        if (_zoned) { _zoned = false; Claim.Release(); QueueRedraw(); }
        var factor = AreaGameBarPanel.ScreenFactor(size);
        Scale = new Vector2(factor, factor);
        Position = new Vector2(AreaGameBarPanel.ScreenLeft(size, factor), MathF.Round((size.Y - AreaPremadeBrowserArtLayout.ScreenHeight * factor) / 2));
    }

    internal int Frame(AreaNewCharacterArtButton button)
    {
        var frames = _art.TryGetValue(AreaNewCharacterArtLayout.Button(button).Art, out var art) ? art.Length : 1;
        var held = _pressed is not null || _pressedName;
        return AreaCharacterArtDraw.Frame(frames, held, _pressed == button, _hovered == button && (held || !PadInHand),
            Marked is { } row && AreaNewCharacterArtLayout.Focused(row).Contains(button));
    }

    /// <summary>The row that shows the focus; null with the mouse in hand.</summary>
    internal AreaNewCharacterRow? Marked => Visible && (_focusLit || PadInHand) ? (AreaNewCharacterRow)_focus : null;

    public override void _Draw()
    {
        // ARC-UI-2575: the art is shared among the screens of the pre-made family, so the view on screen claims its frames at every draw (only while the Steamwoven layout places it).
        if (_zoned) Claim.Claim(_art.Values.SelectMany(frames => frames));
        if (_fonts is not { } fonts || _view is not { } view) { _faces.Show([]); _rings.Clear(); return; }
        // ARC-UI-3040: over a complete kit the strips and the body are the kit's and the original's arts 336, 335 and 765 are not drawn.
        _kit.Compose(_zoned, GetViewportRect().Size);
        _ownBackdropDrawn = AreaCharacterArtDraw.Window(this, _art, AreaNewCharacterArtLayout.BackgroundArt, (_kit, Position, Scale));
        AreaCharacterArtDraw.Character(this, fonts, view.Character, _portrait, AreaNewCharacterArtLayout.Description(view, _hover));
        // The redraw 0x5447B0: the name field over the character draw.
        var field = AreaPremadeBrowserArtLayout.Name;
        if (!_kit.Active) AreaCharacterArtDraw.Fill(this, field);   // the kit's bar is black itself and its ends are round
        var (x, text) = AreaNewCharacterArtLayout.NameLine(fonts.Name.Font, view.Character.Name, view.Typing);
        AreaArtTextDraw.Text(this, fonts.Name, text, x, field.Y, AreaPremadeBrowserArtLayout.Red);
        var faces = new List<AreaKitFaceLayer.Item>();
        var rings = new List<AreaKitRoundPartsLayer.Item>();
        foreach (var button in AllButtons)
        {
            var (art, bx, by) = AreaNewCharacterArtLayout.Button(button);
            var frame = Frame(button);
            if (AreaCharacterArtDraw.Art(_art, art, frame) is not { } texture) continue;
            if (_kit.OnBody(art, SteamwovenMenuParts.Button(art, bx, by, frame), Position, Scale) is { Count: > 0 } socketed) { faces.AddRange(socketed); continue; }
            if (AreaKitRingFaces.Face(art, frame, GetViewportRect().Size) is { } face && AreaKitRoundPartsLayer.KitItem(art, face, (bx, by)) is { } ring) rings.Add(_kit.Seat(ring, Position, Scale));
            else DrawTextureRect(texture, new Rect2(bx, by, texture.GetWidth(), texture.GetHeight()), false);
        }
        _faces.Show(faces);
        _rings.Show(rings);
        if (Marked is { } row) AreaFocusMark.Draw(this, AreaNewCharacterArtLayout.Mark(row));
    }

    private AreaNewCharacterArtButton? ButtonAt(Vector2 at)
    {
        foreach (var button in AllButtons)
        {
            var (art, x, y) = AreaNewCharacterArtLayout.Button(button);
            if (AreaCharacterArtDraw.Art(_art, art) is { } texture && AreaPremadeBrowserArtLayout.Contains((x, y, texture.GetWidth(), texture.GetHeight()), at.X, at.Y))
                return button;
        }
        return null;
    }

    private bool NameAt(Vector2 at) => ButtonAt(at) is null && AreaPremadeBrowserArtLayout.Contains(AreaNewCharacterArtLayout.NameButton, at.X, at.Y);

    public override void _Notification(int what)
    {
        // ARC-UI-3040 (SWI-RUN-5): a view hidden by any route (not only CloseView) lets the kit's body go.
        if (what == NotificationVisibilityChanged && !IsVisibleInTree()) _kit.Release();
        // ARC-UI-4836 (as ARC-UI-4794): the release never comes after the window loses the focus; the press goes, nothing is activated and no sound plays.
        if (what == NotificationWMWindowFocusOut)
        {
            if (_pressed is null && !_pressedName) return;
            (_pressed, _pressedName) = (null, false);
            QueueRedraw();
            return;
        }
        if (what != NotificationMouseExit || (_hovered is null && !_overName && _hover == AreaNewCharacterHover.None)) return;
        (_hovered, _overName, _hover) = (null, false, AreaNewCharacterHover.None);
        HintChanged?.Invoke(null);
        QueueRedraw();
    }

    /// <summary>The gamepad is in hand: the light stays on the focused row. A pointer that only trembles takes the pad from nobody's hand, so it may not take the light.</summary>
    internal bool PadInHand { get; set; }

    /// <summary>Lights the focused row again after the pointer had darkened it: the gamepad is in hand.</summary>
    internal void LightFocus() { _focusLit = true; QueueRedraw(); }

    public override void _GuiInput(InputEvent input)
    {
        switch (input)
        {
            case InputEventMouseMotion motion:
                var over = ButtonAt(motion.Position);
                var name = NameAt(motion.Position);
                var hover = AreaNewCharacterArtLayout.Hover(motion.Position.X, motion.Position.Y);
                if (_focusLit) { _focusLit = false; QueueRedraw(); }
                HintChanged?.Invoke(over is { } hinted ? AreaNewCharacterArtLayout.Hint(hinted) : null);
                if (name && !_overName) SoundRequested?.Invoke(AreaGameBarLayout.MenuHoverSound);
                if (over == _hovered && name == _overName && hover == _hover) break;
                (_hovered, _overName, _hover) = (over, name, hover);
                QueueRedraw();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                var at = ButtonAt(button.Position);
                var onName = NameAt(button.Position);
                // The press lights what is under it even when the pointer did not move since the opening (GB3: down over it).
                (_hovered, _overName) = (at, onName);
                HintChanged?.Invoke(at is { } pointed ? AreaNewCharacterArtLayout.Hint(pointed) : null);
                if (button.Pressed)
                {
                    if (!onName) PressedElsewhere?.Invoke();
                    (_pressed, _pressedName) = (at, onName);
                    if (at is not null) SoundRequested?.Invoke(AreaGameBarLayout.PressSound);
                    else if (onName) SoundRequested?.Invoke(AreaGameBarLayout.MenuPressSound);
                }
                else if (_pressed is { } held)
                {
                    _pressed = null;
                    // GB3: a release elsewhere only lets the button go, silently.
                    if (at == held) { SoundRequested?.Invoke(AreaGameBarLayout.ReleaseSound); ButtonPressed?.Invoke(held); }
                }
                else if (_pressedName)
                {
                    _pressedName = false;
                    if (onName) NameClicked?.Invoke();
                }
                QueueRedraw();
                AcceptEvent();
                break;
        }
    }
}
