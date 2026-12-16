using Arcanum.Input;
using Arcanum.TerrainViewer.Core;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerControllers.cs; the game names none of them.
public partial class ViewerToolsApp
{
    internal string PromptStripForSelfTest => _promptShown;

    internal bool PromptStripDrawnForSelfTest => _promptPanel is { Visible: true };

    internal AreaArtTextBlock? PromptArtForSelfTest => _promptArt;

    /// <summary>A test's end: the foundation (its tracker holds the test clock's times) is made again from the settings at its next use, and no stale strip stays.</summary>
    private void ResetControllersForSelfTest()
    {
        _controllers = null; _controllerClockForSelfTest = null; _padIdentityForSelfTest = null;
        _promptShown = string.Empty; _promptFonts = null; _textFontsForSelfTest = null;
        if (_promptPanel is not null) _promptPanel.Visible = false;
    }
}
