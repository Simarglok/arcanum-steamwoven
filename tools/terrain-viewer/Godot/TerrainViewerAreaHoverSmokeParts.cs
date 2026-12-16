using Arcanum.Session;
using Arcanum.Data.Area;
using Arcanum.Data.Messages;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerAreaHover.cs; the game names none of them.
public partial class ViewerToolsApp
{
    internal AreaHoverAction HoverActionForSelfTest => _hoverAction;

    internal string? HoverTextForSelfTest => _hoverPanel?.Visible == true ? _hoverText : null;

    internal Godot.Input.CursorShape HoverCursorForSelfTest => _hoverCursor;

    internal AreaObjectKey? HoverKeyForSelfTest => _hoverKey;

    internal void HoverNamesForSelfTest(ObjectDescriptionCatalog catalog)
    {
        if (!SelfTestBootstrap && !_nativeSmoke) throw new InvalidOperationException("Explicit test launch required.");
        _hoverNamesTask = null; _hoverNames = new(AreaNamesStatus.Ready, catalog, "synthetic");
        _hoverIndex = null; _hoverStamp = null;
    }

    /// <summary>Places the test pointer over the world, or (null) outside the window; <paramref name="overGui"/> stands
    /// for a native control (HUD, palette) under the pointer.</summary>
    internal void HoverAtForSelfTest(Vector2? screen, bool overGui = false)
    {
        if (!SelfTestBootstrap && !_nativeSmoke) throw new InvalidOperationException("Explicit test launch required.");
        _hoverPointerForSelfTest = screen; _pointerInWindow = screen is not null; _hoverOverGuiForSelfTest = overGui; _hoverStamp = null;
        UpdateAreaHover();
    }

    internal void HoverReleaseForSelfTest() { _hoverPointerForSelfTest = null; _pointerInWindow = true; _hoverOverGuiForSelfTest = false; _hoverStamp = null; }
}
