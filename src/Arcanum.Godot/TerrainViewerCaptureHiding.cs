using Godot;

namespace Arcanum.TerrainViewer;

// ARC-UI-5327: a capture of the game view (the load and save window's lens picture, ARC-UI-3510) holds the world only: the viewer's diagnostic palette and its text,
// the Esc menu and an open save list stand outside the picture for the frame it is taken.
public partial class TerrainViewerApp
{
    /// <summary>Seam for the smoke: called inside <see cref="HideViewerOverlaysForCapture"/> with the visibility of the diagnostic layer and the two window panels after they were hidden.</summary>
    private protected Action<bool, bool, bool>? CaptureHidingProbe { get; set; }

    /// <summary>Takes the diagnostic layer, the Esc menu and the save list out of the frame on screen until the result is disposed, with the interface source overlay
    /// (<see cref="HideSourceOverlayForCapture"/>). The result is never null.</summary>
    private IDisposable HideViewerOverlaysForCapture()
    {
        var source = HideSourceOverlayForCapture();
        var hidden = new List<CanvasLayer>();
        var hud = _hud is { Visible: true } layer ? layer : null;
        if (hud is not null) { hud.Visible = false; }
        foreach (var panel in new CanvasLayer?[] { _mainMenuPanel, _saveListPanel })
            if (panel is { Visible: true }) { panel.Visible = false; hidden.Add(panel); }
        var changed = hud is not null || hidden.Count > 0;
        if (changed) RenderingServer.ForceDraw(false);
        CaptureHidingProbe?.Invoke(_hud?.Visible == true, _mainMenuPanel?.Visible == true, _saveListPanel?.Visible == true);
        return new Restore(source, hud, hidden);
    }

    private sealed class Restore(IDisposable? source, CanvasLayer? hud, List<CanvasLayer> hidden) : IDisposable
    {
        public void Dispose()
        {
            if (hud is not null && GodotObject.IsInstanceValid(hud) && !hud.IsQueuedForDeletion()) hud.Visible = true;
            foreach (var panel in hidden) if (GodotObject.IsInstanceValid(panel) && !panel.IsQueuedForDeletion()) panel.Visible = true;
            source?.Dispose();
        }
    }
}
