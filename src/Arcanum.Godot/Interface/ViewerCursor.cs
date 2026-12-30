using Arcanum.Presentation;
using Arcanum.Simulation.Combat;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>What the cursor's art asks the client: the interface mode, the hero's fight, what a hotkey drag holds, the bar's scroll areas and the game folder. An answer is asked anew each time and never kept.</summary>
internal interface ICursorPort
{
    /// <summary>Whether the program ends.</summary>
    bool Exiting { get; }
    /// <summary>Whether another part of the same map is loading or being swapped in.</summary>
    bool MapStreamInFlight { get; }
    /// <summary>The system's cursor shape the hover chose, which shows while no art is read.</summary>
    Godot.Input.CursorShape HoverCursor { get; }
    /// <summary>Whether the world map's quill is in hand, with no panel outside the interface stack over it.</summary>
    bool QuillInHand { get; }
    /// <summary>Whether a window, a cover or a panel holds the world.</summary>
    bool WorldModal { get; }
    /// <summary>The cursor family of the interface stack's top mode.</summary>
    InterfaceCursor StackCursor { get; }
    /// <summary>Whether the hero is in combat mode.</summary>
    bool HeroInCombatMode { get; }
    /// <summary>The body part of the called-shot key held now; null without one.</summary>
    HitLocation? HeldAim();
    /// <summary>The message window's scroll area under the pointer on the game bar (none without the bar).</summary>
    AreaMessageScroll GameBarScrollUnderPointer();
    /// <summary>Whether an item of a hotkey slot is held or dragged.</summary>
    bool HotkeyItemHeld { get; }
    /// <summary>Whether an item is dragged off a hotkey slot.</summary>
    bool HotkeyItemDragged { get; }
    /// <summary>Whether a spell's or a skill's icon is dragged and stands in for the cursor.</summary>
    bool HotkeyIconDragged { get; }
    /// <summary>The item's picture of the inventory; null when it does not read.</summary>
    Texture2D? InventoryItemArt(string item);
    /// <summary>The module of the game folder; null before the program knows one.</summary>
    string? ModulePath { get; }
    /// <summary>Whether the self-test runs, which has no game folder.</summary>
    bool SelfTestBootstrap { get; }
}

// The cursor's art. The client's old names stand in TerrainViewerCursorPort.cs.
// ARC-UI-056: the original's cursor art in crash-site-area (docs/rendering/terrain-viewer.md#original-cursor-art-arc-ui-056;
// ledger CU1–CU6). The art follows the interface mode, the hero's combat mode and a held called-shot key, never the object under
// the pointer, and replaces the system cursor shapes of the action cursor (ARC-UI-005) while it is read; without it (the self-test,
// an unreadable game folder) those shapes stay. One cursor serves the world and the viewer's windows, as the original's does.
internal sealed class ViewerCursor(ViewerScene scene, ICursorPort client, ViewerCursorItem cursorItem)
{
    private readonly ViewerScene _scene = scene;
    private readonly ICursorPort _client = client;
    private readonly ViewerCursorItem _cursorItem = cursorItem;

    private AreaCursorContent? _cursorLoaded;
    private string? _cursorModule;
    // The textures made from this content's frames, per art number, on first use.
    private AreaCursorContent? _cursorTexturesOf;
    private readonly Dictionary<int, ImageTexture[]> _cursorTextures = [];
    // The art and frame shown, or null while the system shapes are.
    internal (int Art, int Frame)? _cursorShown;
    internal int _cursorArt = AreaCursorArt.Gauntlet;
    internal ulong _cursorSince;
    internal ulong? _cursorClockForSelfTest;
    // The system shape last given to Godot as the default (the display server's own answer is Arrow when headless).
    internal Godot.Input.CursorShape _cursorShapeSet = Godot.Input.CursorShape.Arrow;
    internal AreaCursorContent? _cursorContentForSelfTest;
    // ARC-UI-063: the held item shown on the cursor (null: none) and its composed image for the art and frame shown.
    internal string? _cursorHeldShown;
    // ARC-UI-5392: the art shown with its top-left on the pointer (an item dragged off a hotkey slot).
    internal bool _cursorAtCorner;
    // ARC-UI-5488: nothing drawn as the cursor (a dragged spell, skill or item-spell icon stands in for it).
    internal bool _cursorBlank;
    private ImageTexture? _cursorBlankTexture, _cursorHeldTexture;
    private (string Item, int Art, int Frame, AreaCursorContent Content, int Pictures, ImageTexture? Texture, Vector2 Hot)? _heldCursorImage;

    internal int _cursorReleases;
    /// <summary>The art is handed to Godot again at the next frame: another window of the map was swapped in.</summary>
    internal bool _cursorReapply;
    internal int CursorReappliesForSelfTest { get; private set; }

    /// <summary>The default system cursor shape; every change goes through here so the self-test can read it.</summary>
    internal void SetCursorShape(Godot.Input.CursorShape shape)
    {
        _cursorShapeSet = shape;
        Godot.Input.SetDefaultCursorShape(shape);
    }

    private ulong CursorClock => _cursorClockForSelfTest ?? Time.GetTicksMsec();

    /// <summary>The interface mode that picks the cursor. ARC-DEV-109 (MIG16 S2) and ARC-DEV-110 (S3): the cursor family of the stack's top
    /// mode (SA41: the spell cursor in spell targeting 1 and in item use 16, the skill cursor in skill targeting 2, the game cursor in 0
    /// and the follower order 18, the gauntlet in a window mode and in the quantity picker); a panel outside the stack (palette, main
    /// menu, save list, bug report, hero-death cover) covers any mode with the gauntlet.</summary>
    internal AreaCursorMode CursorMode
    {
        get
        {
            // A panel outside the stack (palette, main menu, save list, bug report, death cover) covers whatever mode is on top.
            if (_client.QuillInHand) return AreaCursorMode.Quill; // ARC-UI-106 (WM30): the quill shows cursor art 21.
            return _client.WorldModal ? AreaCursorMode.Window : AreaCursorArt.Mode(_client.StackCursor);
        }
    }

    /// <summary>Per frame after the hover: picks the art, steps an animated one and shows it (cheap unless one of them changed).</summary>
    internal void SyncCursorArt()
    {
        if (_client.Exiting || _scene.Mode != TerrainViewerMode.Area || CursorContent() is not { Ready: true } content)
        {
            // ARC-UI-056 (#1357): a map window that is loading or being swapped in keeps the cursor art; only a scene that ended releases it.
            if (!_client.Exiting && _cursorShown is not null && _client.MapStreamInFlight) return;
            _cursorReapply = false;
            if (_cursorShown is not null)
            {
                ReleaseCursorArt();
                SetCursorShape(_client.HoverCursor);
            }
            return;
        }
        var art = AreaCursorArt.Art(CursorMode, _client.HeroInCombatMode, _client.HeroInCombatMode ? _client.HeldAim() : null,
            _scene.Session?.Rules.Interface.CalledShotCursorsSwapped == true);
        // ARC-UI-4192 (CU6): the message window's scroll areas show the up and down arrows on the gauntlet and battle cursors.
        art = AreaCursorArt.WithScroll(art, _client.GameBarScrollUnderPointer(), _cursorItem._gameCursorItem?.Item is not null || _client.HotkeyItemHeld);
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
        var atCorner = _client.HotkeyItemDragged;
        var blank = held is null && _client.HotkeyIconDragged;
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
    internal void ReleaseCursorArt()
    {
        if (_cursorShown is null) return;
        _cursorReleases++;
        GD.Print($"ARC-UI-056 cursor released exiting={_client.Exiting} mode={_scene.Mode} ready={CursorContent()?.Ready}");
        _cursorShown = null; _cursorHeldShown = null; _cursorBlank = false; _cursorBlankTexture = null; _cursorHeldTexture = null;
        Godot.Input.SetCustomMouseCursor(null);
    }

    /// <summary>ARC-UI-063: the item held on the game cursor composed with the cursor art's frame (<see cref="AreaHeldCursor.Compose"/>);
    /// null when nothing is held or its inventory art does not read (a failure is kept for the art and frame, not tried every frame).
    /// PROJECT: the inventory window keeps its own drag image at its scale and grab offset, which its drop rule (IW10–IW13) reads.</summary>
    private (string Item, ImageTexture Texture, Vector2 Hot)? HeldCursorImage(int art, int frame, AreaCursorContent content, AreaInterfaceFrame cursor)
    {
        var item = _cursorItem._gameCursorItem?.Item;
        if (item is null) { _heldCursorImage = null; return null; }
        if (_heldCursorImage is { } cached && cached.Item == item && cached.Art == art && cached.Frame == frame && ReferenceEquals(cached.Content, content) && cached.Pictures == ItemPictures.Version)
            return cached.Texture is { } kept ? (item, kept, cached.Hot) : null;
        _heldCursorImage = (item, art, frame, content, ItemPictures.Version, null, default);
        if (_client.InventoryItemArt(item) is not { } itemArt || ItemPictures.CursorImage(itemArt) is not { } image) return null;
        if (image.IsCompressed() && image.Decompress() != Error.Ok) return null;
        if (image.HasMipmaps()) image.ClearMipmaps();
        if (image.GetFormat() != Image.Format.Rgba8) image.Convert(Image.Format.Rgba8);
        if (AreaHeldCursor.Compose(image.GetWidth(), image.GetHeight(), image.GetData(), cursor) is not { } composed) return null;
        var texture = ImageTexture.CreateFromImage(Image.CreateFromData(composed.Width, composed.Height, false, Image.Format.Rgba8, composed.Rgba));
        var hot = new Vector2(composed.HotX, composed.HotY);
        _heldCursorImage = (item, art, frame, content, ItemPictures.Version, texture, hot);
        return (item, texture, hot);
    }

    /// <summary>The cursor art of this module, read once a run (the self-test gets none unless it injects its own).</summary>
    internal AreaCursorContent? CursorContent()
    {
        if (_cursorContentForSelfTest is { } injected) return injected;
        var module = _client.ModulePath;
        if (_cursorLoaded is null || module != _cursorModule)
        {
            _cursorModule = module;
            _cursorLoaded = _client.SelfTestBootstrap || module is null ? AreaCursorContent.Empty("self-test: no game folder") : AreaCursorContent.Load(module);
            GD.Print($"ARC-UI-056 cursor art ready={_cursorLoaded.Ready} {_cursorLoaded.Detail}");
        }
        return _cursorLoaded;
    }
}
