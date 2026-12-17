using Arcanum.Presentation.Hud;
using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaQuantityPaneView"/>; kept out of the player's game.</summary>
internal static class AreaQuantityPaneViewProbes
{
    internal static Texture2D? ButtonArtForSelfTest(this AreaQuantityPaneView self, QuantityPaneAction action) => self._buttons[(int)action].Visible ? self._buttons[(int)action].Texture : null;

    internal static Texture2D? BackgroundForSelfTest(this AreaQuantityPaneView self) => self._background.Visible ? self._background.Texture : null;

    internal static Texture2D? IconForSelfTest(this AreaQuantityPaneView self) => self._icon.Visible ? self._icon.Texture : null;

    /// <summary>The digits the count draws (the cells' text, no leading zeros), empty without the font.</summary>
    internal static string CountTextForSelfTest(this AreaQuantityPaneView self) => self._count.Font is null ? string.Empty : new string(QuantityPaneRules.Cells(self._value).Where(c => c is not null).Reverse().Select(c => c!.Value).ToArray());

    /// <summary>ARC-UI-3347: the buttons drawn from the kit now, for the self-test.</summary>
    internal static IReadOnlyList<int> RingsShownForSelfTest(this AreaQuantityPaneView self) => self._rings._shown;
}
