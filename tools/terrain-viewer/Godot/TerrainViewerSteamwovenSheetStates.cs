using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // With ARC_STEAMWOVEN_SHEET_STATES=1 the steamwoven window pass also captures the character sheet with the small plus and minus (arts 23, 24, 770, 771) held one by one and, as on a sheet
    // that only shows, with none, as PREFIX-hud-steamwoven-TAG-sheet-state-STATE.png: the buttons' looks in their sockets beside the original's. The states are given to the view with no input, so no point is spent (ARC-UI-7121).
    private static bool SheetStatesWanted => System.Environment.GetEnvironmentVariable("ARC_STEAMWOVEN_SHEET_STATES") == "1";

    private async Task CaptureSheetButtonStatesAsync(string tag, Func<int, Task> frames)
    {
        if (!SheetStatesWanted || _sheetPanel?._artView is not { } view) return;
        var (hovered, readOnly) = (view._hovered, view.ReadOnly);
        foreach (var (state, hit) in new (string, AreaCharacterSheetArtView.Hit)[]
        {
            ("large-minus-pressed", new(AreaCharacterSheetArtView.Kind.Minus, 0)), ("large-plus-pressed", new(AreaCharacterSheetArtView.Kind.Plus, 0)),
            ("minus-pressed", new(AreaCharacterSheetArtView.Kind.Minus, 2)), ("plus-pressed", new(AreaCharacterSheetArtView.Kind.Plus, 2)),
        })
        {
            view._hovered = hit;
            view._press.Press(hit, 0);
            view.QueueRedraw();
            await frames(3);
            await CaptureHudAsync($"steamwoven-{tag}-sheet-state-{state}", frames);
            view._press.Drop();
        }
        view._hovered = null;
        view.ReadOnly = true;
        view.QueueRedraw();
        await frames(3);
        await CaptureHudAsync($"steamwoven-{tag}-sheet-state-none", frames);
        (view._hovered, view.ReadOnly) = (hovered, readOnly);
        view.QueueRedraw();
        await frames(2);
    }
}
