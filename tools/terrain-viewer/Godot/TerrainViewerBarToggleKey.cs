using System;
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

    /// <summary>ARC-UI-3741, ARC-UI-3928: a hidden bar's compact windows stay over any window but the screens of their own (the main
    /// menu, the save list, the palette) and a death or movie cover or the report box.</summary>
    private bool CompactWindowsShown => !MainMenuOpen && !SaveListOpen && !PaletteOpen && !HeroDeathCovering && !MovieCovering && !ReportModalOpen;

    /// <summary>ARC-UI-3741 (ledger IB6): M and K reach their panes while F10 has hidden the bar (the original's compact interface
    /// forwards the bar's key handler, 0x569060); not under the screens that take the keys.</summary>
    private bool PaneKeysReachHiddenBar => _interfaceWindows.Bar.Hidden && !MainMenuOpen && !SaveListOpen && !PaletteOpen;

    /// <summary>ARC-UI-3741 (ledger IB6): over a hidden bar the pane keys do nothing while another participant has the turn, so they
    /// cannot bring the bar back then.</summary>
    private bool PaneKeyRefusedOverHiddenBar => _interfaceWindows.Bar.Hidden && AnotherHasTheTurn;

    /// <summary>ARC-UI-3741 (ledger IB6): one M or K press of a pane: the open brings a hidden bar back before the pane is drawn in it,
    /// the same key's close hides it again after the pane is gone.</summary>
    private void PaneKey(bool opening, Action toggle)
    {
        if (opening) StepBarForPaneKey(true);
        toggle();
        if (!opening) StepBarForPaneKey(false);
    }

    private void StepBarForPaneKey(bool opened)
    {
        var hidden = _interfaceWindows.Bar.Hidden;
        _interfaceWindows.Bar.PaneKey(opened);
        if (hidden == _interfaceWindows.Bar.Hidden) return;
        // Showing destroys the compact interface with its popup (0x568C90); the strips follow at once, not a frame later.
        SyncMessagePopup();
        SyncGameBar();
        GD.Print($"ARC-UI-3741 interface bar hidden={_interfaceWindows.Bar.Hidden} (pane key, opened={opened})");
    }
}
