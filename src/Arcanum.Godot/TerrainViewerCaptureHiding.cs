using Godot;

namespace Arcanum.TerrainViewer;

// ARC-UI-5327: a capture of the game view (the load and save window's lens picture, ARC-UI-3510) holds the world only: the viewer's diagnostic palette and its text,
// the Esc menu, the save list and the other windows stand outside the picture for the frame it is taken.
public partial class TerrainViewerApp
{
    /// <summary>Seam for the smoke: called inside <see cref="HideViewerOverlaysForCapture"/> after the overlays were hidden and redrawn, before the frame is read.</summary>
    private protected Action? CaptureHidingProbe { get; set; }

    private static bool IsShown(Node node) => node is CanvasLayer { Visible: true } || node is CanvasItem { Visible: true };

    private static void SetShown(Node node, bool shown) { if (node is CanvasLayer layer) layer.Visible = shown; else if (node is CanvasItem item) item.Visible = shown; }

    /// <summary>Takes the diagnostic layer, the Esc menu, the save list and the game's windows out of the frame on screen until the result is disposed, with the interface
    /// source overlay (<see cref="HideSourceOverlayForCapture"/>). The result is never null.</summary>
    private IDisposable HideViewerOverlaysForCapture()
    {
        var source = HideSourceOverlayForCapture();
        var hidden = new List<Node>();
        foreach (var node in new Node?[] { _hud, _mainMenuPanel, _saveListPanel, _logbookPanel, _sheetPanel, _schematicsPanel, _worldMapPanel, _readingPanel, _sleepPanel, _sleepPanel?._fadeLayer, // the cover outlives the closed window while it fades in
                     _fateView, _conversationPanel, _inventoryPanel, _barterPanel, _servicePanel, _perfPanel, _gameBarPanel?._backdropLayer })
            if (node is not null && IsShown(node))
            {
                // A CanvasLayer's Visible reaches no nested CanvasLayer (a window's round view, a fade layer): those are hidden on their own.
                var nested = node.FindChildren("*", "CanvasLayer", true, false).Where(IsShown).ToList();
                SetShown(node, false); hidden.Add(node);
                foreach (var layer in nested) { SetShown(layer, false); hidden.Add(layer); }
            }
        // Always drawn again: the Esc menu's path closes its panel just before the capture, so the last drawn frame still holds it.
        RenderingServer.ForceDraw(false);
        CaptureHidingProbe?.Invoke();
        return new Restore(source, hidden);
    }

    private sealed class Restore(IDisposable? source, List<Node> hidden) : IDisposable
    {
        public void Dispose()
        {
            foreach (var node in hidden) if (GodotObject.IsInstanceValid(node) && !node.IsQueuedForDeletion()) SetShown(node, true);
            source?.Dispose();
        }
    }
}
