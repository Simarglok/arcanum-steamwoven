using Arcanum.Presentation.Steamwoven;
using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaSourceOverlayLayer"/>; kept out of the player's game.</summary>
internal static class AreaSourceOverlayLayerProbes
{
    /// <summary>The elements and the summary of the last reading, for the self-test.</summary>
    internal static IReadOnlyList<UiSourceElement> ElementsForSelfTest(this AreaSourceOverlayLayer self) => self._painter.Elements;

    internal static IReadOnlyList<string> SummaryForSelfTest(this AreaSourceOverlayLayer self) => self._painter.Lines;

    /// <summary>ARC-DEV-4216: every noted element of the last reading with its rectangle unrounded (viewport pixels) and its socket's shift in original units, for the centring capture.</summary>
    internal static IReadOnlyList<(UiElementSource Source, string Label, Rect2 Rect, Vector2 Shift)> UnroundedForSelfTest(this AreaSourceOverlayLayer self) => self._unrounded;
}
