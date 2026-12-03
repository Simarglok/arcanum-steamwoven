using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-UI-3623: F10 hides and shows the interface bar of an AREA session (ledger IB1, IB2): on the release of a press the viewer saw,
// never with Ctrl, Alt or Command (the original sends no key message then; Ctrl+Shift+F10 is the diagnostic panel's). Without an AREA
// session the key stays reserved.
public partial class TerrainViewerApp
{
    private bool _barToggleArmed;

    private bool HandleBarToggleKey(InputEventKey input)
    {
        var key = input.Keycode != Key.None ? input.Keycode : input.PhysicalKeycode;
        if (key != Key.F10 || _areaSession is null || _readyMode != TerrainViewerMode.Area || PaletteOpen) return false;
        if (input.CtrlPressed || input.AltPressed || input.MetaPressed)
        {
            // No key of the original: nothing toggles, nothing is named reserved, and a press seen before is forgotten.
            _barToggleArmed = false;
            return !(input.CtrlPressed && input.ShiftPressed);
        }
        if (input.Echo) return true;
        if (input.Pressed) { _barToggleArmed = true; return true; }
        if (!_barToggleArmed) return true;
        _barToggleArmed = false;
        _interfaceWindows.Bar.Toggle();
        // ARC-UI-3740: showing the bar destroys the compact interface with its popup at once (0x568C90).
        SyncMessagePopup();
        GD.Print($"ARC-UI-3623 interface bar hidden={_interfaceWindows.Bar.Hidden} (stack {StackText()})");
        return true;
    }
}
