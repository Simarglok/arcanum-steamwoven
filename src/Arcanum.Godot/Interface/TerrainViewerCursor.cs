using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-UI-056: the original's cursor art in crash-site-area (docs/rendering/terrain-viewer.md#original-cursor-art-arc-ui-056;
// ledger CU1–CU6). The art follows the interface mode, the hero's combat mode and a held called-shot key, never the object under
// the pointer, and replaces the system cursor shapes of the action cursor (ARC-UI-005) while it is read; without it (the self-test,
// an unreadable game folder) those shapes stay. One cursor serves the world and the viewer's windows, as the original's does.
public partial class TerrainViewerApp
{
    private AreaCursorContent? _cursorLoaded;
    private string? _cursorModule;
    // The textures made from this content's frames, per art number, on first use.
    private AreaCursorContent? _cursorTexturesOf;
    private readonly Dictionary<int, ImageTexture[]> _cursorTextures = [];
    // The art and frame shown, or null while the system shapes are.
    private protected (int Art, int Frame)? _cursorShown;
    private protected int _cursorArt = AreaCursorArt.Gauntlet;
    private protected ulong _cursorSince;
    private protected ulong? _cursorClockForSelfTest;
    // The system shape last given to Godot as the default (the display server's own answer is Arrow when headless).
    private protected Godot.Input.CursorShape _cursorShapeSet = Godot.Input.CursorShape.Arrow;
    private protected AreaCursorContent? _cursorContentForSelfTest;
    // ARC-UI-063: the held item shown on the cursor (null: none) and its composed image for the art and frame shown.
    private protected string? _cursorHeldShown;
    // ARC-UI-5392: the art shown with its top-left on the pointer (an item dragged off a hotkey slot).
    private protected bool _cursorAtCorner;
    // ARC-UI-5488: nothing drawn as the cursor (a dragged spell, skill or item-spell icon stands in for it).
    private protected bool _cursorBlank;
    private ImageTexture? _cursorBlankTexture, _cursorHeldTexture;
    private (string Item, int Art, int Frame, AreaCursorContent Content, int Pictures, ImageTexture? Texture, Vector2 Hot)? _heldCursorImage;

    private protected int _cursorReleases;
    private bool _cursorReapply;
    internal int CursorReappliesForSelfTest { get; private set; }

    /// <summary>The default system cursor shape; every change goes through here so the self-test can read it.</summary>
    private void SetCursorShape(Godot.Input.CursorShape shape)
    {
        _cursorShapeSet = shape;
        Godot.Input.SetDefaultCursorShape(shape);
    }

    private ulong CursorClock => _cursorClockForSelfTest ?? Time.GetTicksMsec();

    /// <summary>The interface mode that picks the cursor. ARC-DEV-109 (MIG16 S2) and ARC-DEV-110 (S3): the cursor family of the stack's top
    /// mode (SA41: the spell cursor in spell targeting 1 and in item use 16, the skill cursor in skill targeting 2, the game cursor in 0
    /// and the follower order 18, the gauntlet in a window mode and in the quantity picker); a panel outside the stack (palette, main
    /// menu, save list, bug report, hero-death cover) covers any mode with the gauntlet.</summary>
    private protected AreaCursorMode CursorMode
    {
        get
        {
            // A panel outside the stack (palette, main menu, save list, bug report, death cover) covers whatever mode is on top.
            if (!PanelOutsideStackOpen && WorldMapOpen && _worldMapPanel is { QuillActive: true }) return AreaCursorMode.Quill; // ARC-UI-106 (WM30): the quill shows cursor art 21.
            return WorldModal ? AreaCursorMode.Window : AreaCursorArt.Mode(_interfaceWindows.Stack.Cursor);
        }
    }

    /// <summary>Per frame after the hover: picks the art, steps an animated one and shows it (cheap unless one of them changed).</summary>
    private protected void SyncCursorArt()
    {
        if (_exiting || _readyMode != TerrainViewerMode.Area || CursorContent() is not { Ready: true } content)
        {
            // ARC-UI-056 (#1357): a map window that is loading or being swapped in keeps the cursor art; only a scene that ended releases it.
            if (!_exiting && _cursorShown is not null && MapStreamInFlight) return;
            _cursorReapply = false;
            if (_cursorShown is not null)
            {
                ReleaseCursorArt();
                SetCursorShape(_hoverCursor);
            }
            return;
        }
        var art = AreaCursorArt.Art(CursorMode, HeroInCombatMode, HeroInCombatMode ? HeldAim() : null,
            _areaSession?.Rules.Interface.CalledShotCursorsSwapped == true);
        // ARC-UI-4192 (CU6): the message window's scroll areas show the up and down arrows on the gauntlet and battle cursors.
        art = AreaCursorArt.WithScroll(art, GameBarScrollUnderPointer(), _gameCursorItem?.Item is not null || HotkeyItemHeld);
        var now = CursorClock;
        if (art != _cursorArt)
        {
            _cursorArt = art; _cursorSince = now;
            GD.Print($"ARC-UI-056 cursor art={art} mode={CursorMode}");
        }
        var load = content.Art[art];
        var frame = AreaCursorArt.Frame((long)(now - Math.Min(_cursorSince, now)), load.Frames.Count, load.FramesPerSecond);
        // ARC-UI-063: an item held on the game cursor is the cursor's image (CU7).
        var held = HeldCursorImage(art, frame, content, load.Frames[frame]);
        var atCorner = HotkeyItemDragged;
        var blank = held is null && HotkeyIconDragged;
        // After a window swap the art is handed to Godot again, whatever the display server did with the scene's controls meanwhile.
        var reapply = _cursorReapply; _cursorReapply = false;
        if (!reapply && _cursorShown == (art, frame) && _cursorHeldShown == held?.Item && ReferenceEquals(_cursorHeldTexture, held?.Texture) && _cursorAtCorner == atCorner && _cursorBlank == blank && ReferenceEquals(_cursorTexturesOf, content)) return;
        if (!ReferenceEquals(_cursorTexturesOf, content)) { _cursorTextures.Clear(); _cursorTexturesOf = content; }
        if (!_cursorTextures.TryGetValue(art, out var textures))
            _cursorTextures[art] = textures = load.Frames
                .Select(f => ImageTexture.CreateFromImage(Image.CreateFromData(f.Width, f.Height, false, Image.Format.Rgba8, f.Rgba))).ToArray();
        var shown = load.Frames[frame];
        // The frame's hot point goes on the pointer (the mouse library, 0x4FFEC0).
        if (held is { } image) Godot.Input.SetCustomMouseCursor(image.Texture, Godot.Input.CursorShape.Arrow, image.Hot);
        else if (blank) Godot.Input.SetCustomMouseCursor(_cursorBlankTexture ??= ImageTexture.CreateFromImage(Image.CreateEmpty(16, 16, false, Image.Format.Rgba8)), Godot.Input.CursorShape.Arrow);
        else Godot.Input.SetCustomMouseCursor(textures[frame], Godot.Input.CursorShape.Arrow, atCorner ? Vector2.Zero : new Vector2(shown.HotX, shown.HotY));
        if (_cursorShown is null) SetCursorShape(Godot.Input.CursorShape.Arrow);
        if (_cursorHeldShown != held?.Item) GD.Print($"ARC-UI-063 cursor held={held?.Item ?? "none"} art={art}");
        _cursorShown = (art, frame); _cursorHeldShown = held?.Item; _cursorHeldTexture = held?.Texture; _cursorAtCorner = atCorner; _cursorBlank = blank;
        if (reapply) CursorReappliesForSelfTest++;
    }

    /// <summary>Takes the art back from the display server; nothing to do while the system shapes are shown. ARC-DEV-1473: also
    /// the app's <c>_ExitTree</c>: the display server keeps a reference to the custom cursor's texture and is destroyed after the
    /// rendering server, so a cursor left set leaks that texture at exit.</summary>
    private void ReleaseCursorArt()
    {
        if (_cursorShown is null) return;
        _cursorReleases++;
        GD.Print($"ARC-UI-056 cursor released exiting={_exiting} mode={_readyMode} ready={CursorContent()?.Ready}");
        _cursorShown = null; _cursorHeldShown = null; _cursorBlank = false; _cursorBlankTexture = null; _cursorHeldTexture = null;
        Godot.Input.SetCustomMouseCursor(null);
    }

    /// <summary>ARC-UI-063: the item held on the game cursor composed with the cursor art's frame (<see cref="AreaHeldCursor.Compose"/>);
    /// null when nothing is held or its inventory art does not read (a failure is kept for the art and frame, not tried every frame).
    /// PROJECT: the inventory window keeps its own drag image at its scale and grab offset, which its drop rule (IW10–IW13) reads.</summary>
    private (string Item, ImageTexture Texture, Vector2 Hot)? HeldCursorImage(int art, int frame, AreaCursorContent content, AreaInterfaceFrame cursor)
    {
        var item = _gameCursorItem?.Item;
        if (item is null) { _heldCursorImage = null; return null; }
        if (_heldCursorImage is { } cached && cached.Item == item && cached.Art == art && cached.Frame == frame && ReferenceEquals(cached.Content, content) && cached.Pictures == ItemPictures.Version)
            return cached.Texture is { } kept ? (item, kept, cached.Hot) : null;
        _heldCursorImage = (item, art, frame, content, ItemPictures.Version, null, default);
        if (InventoryItemArt(item) is not { } itemArt || ItemPictures.CursorImage(itemArt) is not { } image) return null;
        if (image.IsCompressed() && image.Decompress() != Error.Ok) return null;
        if (image.HasMipmaps()) image.ClearMipmaps();
        if (image.GetFormat() != Image.Format.Rgba8) image.Convert(Image.Format.Rgba8);
        if (AreaHeldCursor.Compose(image.GetWidth(), image.GetHeight(), image.GetData(), cursor) is not { } composed) return null;
        var texture = ImageTexture.CreateFromImage(Image.CreateFromData(composed.Width, composed.Height, false, Image.Format.Rgba8, composed.Rgba));
        var hot = new Vector2(composed.HotX, composed.HotY);
        _heldCursorImage = (item, art, frame, content, ItemPictures.Version, texture, hot);
        return (item, texture, hot);
    }

    /// <summary>The message window's scroll area under the pointer on the game bar (none without the bar).</summary>
    internal AreaMessageScroll GameBarScrollUnderPointer() => GameBarActive && !AnotherHasTheTurn && _gameBarPanel?.MessageLog is { } log ? log.ScrollUnderPointer() : AreaMessageScroll.None;

    /// <summary>The cursor art of this module, read once a run (the self-test gets none unless it injects its own).</summary>
    private protected AreaCursorContent? CursorContent()
    {
        if (_cursorContentForSelfTest is { } injected) return injected;
        var module = _arguments?.ModulePath;
        if (_cursorLoaded is null || module != _cursorModule)
        {
            _cursorModule = module;
            _cursorLoaded = SelfTestBootstrap || module is null ? AreaCursorContent.Empty("self-test: no game folder") : AreaCursorContent.Load(module);
            GD.Print($"ARC-UI-056 cursor art ready={_cursorLoaded.Ready} {_cursorLoaded.Detail}");
        }
        return _cursorLoaded;
    }
}
