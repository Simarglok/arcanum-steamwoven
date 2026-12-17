using Arcanum.Data.Written;
using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaReadingPanel"/>; kept out of the player's game.</summary>
internal static class AreaReadingPanelProbes
{
    internal static string TextForSelfTest(this AreaReadingPanel self) => self._left.GetParsedText() + "\n" + self._right.GetParsedText();

    internal static string HeaderForSelfTest(this AreaReadingPanel self) => string.Join("  ·  ", self._masthead.GetChildren().OfType<Label>().Select(label => label.Text));

    internal static IReadOnlyList<int> HeaderSizesForSelfTest(this AreaReadingPanel self) => self._masthead.GetChildren().OfType<Label>().Select(label => label.GetThemeFontSize("font_size")).ToArray();
}
