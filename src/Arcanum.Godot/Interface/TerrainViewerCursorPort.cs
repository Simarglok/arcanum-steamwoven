using Arcanum.Data.Area;
using Arcanum.Presentation;
using Arcanum.Simulation.Combat;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// The client's side of the cursor's art and of the ring round the hovered object: what ViewerCursor and ViewerHoverRing ask back, and the old names, which only pass on to them. New code goes into those classes.
public partial class TerrainViewerApp : ICursorPort, IHoverRingPort
{
    bool ICursorPort.Exiting => _exiting;
    bool ICursorPort.MapStreamInFlight => MapStreamInFlight;
    Godot.Input.CursorShape ICursorPort.HoverCursor => _hoverCursor;
    bool ICursorPort.QuillInHand => !PanelOutsideStackOpen && WorldMapOpen && _worldMapPanel is { QuillActive: true };
    bool ICursorPort.WorldModal => WorldModal;
    InterfaceCursor ICursorPort.StackCursor => _interfaceWindows.Stack.Cursor;
    bool ICursorPort.HeroInCombatMode => HeroInCombatMode;
    HitLocation? ICursorPort.HeldAim() => HeldAim();
    AreaMessageScroll ICursorPort.GameBarScrollUnderPointer() => GameBarScrollUnderPointer();
    bool ICursorPort.HotkeyItemHeld => HotkeyItemHeld;
    bool ICursorPort.HotkeyItemDragged => HotkeyItemDragged;
    bool ICursorPort.HotkeyIconDragged => HotkeyIconDragged;
    Texture2D? ICursorPort.InventoryItemArt(string item) => InventoryItemArt(item);
    string? ICursorPort.ModulePath => _arguments?.ModulePath;
    bool ICursorPort.SelfTestBootstrap => SelfTestBootstrap;

    string? IHoverRingPort.ModulePath => _arguments?.ModulePath;
    AreaObjectKey? IHoverRingPort.HoveredKeyNow => HoveredKeyNow;
    bool IHoverRingPort.PadMarks => _pad.Plays;
    AreaObjectKey? IHoverRingPort.PadTarget => _pad.RingedTarget(_canvas);
    bool IHoverRingPort.PadTargetCovered => _pad.TargetCovered(_canvas);
    AreaHoverIndex? IHoverRingPort.HoverIndex => _hoverIndex;
    bool IHoverRingPort.HeroInCombatMode => HeroInCombatMode;
    int? IHoverRingPort.ReactionToHero(AreaObjectKey key) => HoverEntity(key) is { } entity ? _aiHost?.StandardReaction(entity) : null;
    IReadOnlyDictionary<AreaFrameKey, DecodedAreaFrame> IHoverRingPort.AreaFrames() => AreaFrames();
    TerrainCanvas? IHoverRingPort.Canvas => _canvas;

    /// <summary>The message window's scroll area under the pointer on the game bar (none without the bar).</summary>
    internal AreaMessageScroll GameBarScrollUnderPointer() => GameBarActive && !AnotherHasTheTurn && _gameBarPanel?.MessageLog is { } log ? log.ScrollUnderPointer() : AreaMessageScroll.None;

    private protected (int Art, int Frame)? _cursorShown => _cursor._cursorShown;
    private protected int _cursorArt => _cursor._cursorArt;
    private protected ulong _cursorSince { set => _cursor._cursorSince = value; }
    private protected ulong? _cursorClockForSelfTest { set => _cursor._cursorClockForSelfTest = value; }
    private protected Godot.Input.CursorShape _cursorShapeSet => _cursor._cursorShapeSet;
    private protected AreaCursorContent? _cursorContentForSelfTest { set => _cursor._cursorContentForSelfTest = value; }
    private protected string? _cursorHeldShown => _cursor._cursorHeldShown;
    private protected bool _cursorAtCorner => _cursor._cursorAtCorner;
    private protected bool _cursorBlank => _cursor._cursorBlank;
    private protected int _cursorReleases => _cursor._cursorReleases;
    internal int CursorReappliesForSelfTest => _cursor.CursorReappliesForSelfTest;
    private protected AreaCursorMode CursorMode => _cursor.CursorMode;
    private protected void SyncCursorArt() => _cursor.SyncCursorArt();
    private protected AreaCursorContent? CursorContent() => _cursor.CursorContent();

    private protected (int Under, int Over) _ringArts => _hoverRing._ringArts;
    private protected AreaHoverRingContent? HoverRingContent() => _hoverRing.HoverRingContent();
}
