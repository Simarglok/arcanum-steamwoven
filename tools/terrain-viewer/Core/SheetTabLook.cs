using Arcanum.Presentation;

namespace Arcanum.TerrainViewer.Core;

/// <summary>ARC-UI-4560: a state of a tab of the character sheet that is not the shown page's.</summary>
public enum SheetTabState { Idle, Hover, Pressed }

/// <summary>ARC-UI-4560: whether a tab of the character sheet (arts 34, 35, 36) was drawn whole from the Steamwoven kit, read from what a redraw of the sheet laid down. Godot-free; the smoke stage <c>sheet-tabs</c> and the kit smoke ask it.</summary>
public static class SheetTabLook
{
    /// <summary>
    /// What is wrong with tab <paramref name="art"/> in <paramref name="state"/>, or null when it is the kit's: the sheet drew it from the kit and not from the pack's frame (<paramref name="kitTabs"/>), its face and symbol are among
    /// the parts of the redraw (<paramref name="drawn"/>), so is the overlay of its state and no other, and each kit tab has its own ring (<paramref name="rings"/>, the places the ring part was laid at).
    /// </summary>
    public static string? Fault(int art, SheetTabState state, IReadOnlyCollection<int> kitTabs, IReadOnlyCollection<string> drawn, int rings)
    {
        if (!SteamwovenKitTable.SheetTabs.TryGetValue(art, out var name)) return $"art {art} is no tab of the kit";
        if (!kitTabs.Contains(art)) return "it is the pack's frame, not the kit's parts";
        var layers = SteamwovenKitTable.SheetButtonLayers(name);
        if (!drawn.Contains(layers.Plate)) return $"its face {layers.Plate} is not drawn";
        if (!drawn.Contains(layers.Glyph)) return $"its symbol {layers.Glyph} is not drawn";
        foreach (var (overlay, of) in new[] { (layers.Hover, SheetTabState.Hover), (layers.Pressed, SheetTabState.Pressed) })
            if (drawn.Contains(overlay) != (state == of)) return $"its overlay {overlay} is {(state == of ? "not " : "")}drawn";
        return rings == kitTabs.Count ? null : $"the {kitTabs.Count} kit tabs have {rings} rings";
    }
}
