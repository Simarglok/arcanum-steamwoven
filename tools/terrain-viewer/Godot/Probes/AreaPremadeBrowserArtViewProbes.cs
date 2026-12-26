using Arcanum.Presentation.Steamwoven;
using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaPremadeBrowserArtView"/>; kept out of the player's game.</summary>
internal static class AreaPremadeBrowserArtViewProbes
{
    internal static AreaPremadeBrowserView? ViewForSelfTest(this AreaPremadeBrowserArtView self) => self.Visible ? self._view : null;

    internal static bool PortraitForSelfTest(this AreaPremadeBrowserArtView self) => self.Visible && self._portrait is not null;

    /// <summary>ARC-UI-3039: the kit's three draws of the screen as of the last draw (top strip, body, bottom strip), null while the screen draws its own art.</summary>
    internal static IReadOnlyList<SteamwovenKitDraw>? KitScreenForSelfTest(this AreaPremadeBrowserArtView self) => self._kit.DrawsForSelfTest();

    /// <summary>ARC-UI-3039: true when the kit part drawn for <paramref name="index"/> (0 top, 1 body, 2 bottom) is sampled nearest (its draw is exact).</summary>
    internal static bool KitSampledNearestForSelfTest(this AreaPremadeBrowserArtView self, int index) => self._kit.SampledNearestForSelfTest(index);

    internal static int FrameForSelfTest(this AreaPremadeBrowserArtView self, AreaPremadeBrowserButton button) => self.Frame(button);

    /// <summary>The window position of a screen point of the 800 × 600 screen.</summary>
    internal static Vector2 ScreenPointForSelfTest(this AreaPremadeBrowserArtView self, double x, double y) => self.GetGlobalTransform() * new Vector2((float)x, (float)y);

    /// <summary>The buttons the last redraw drew from the kit, for the self-test.</summary>
    internal static IReadOnlyList<int> RingsShownForSelfTest(this AreaPremadeBrowserArtView self) => [.. self._rings._shown, .. self._faces._items.Select(item => item.Art).Distinct()];
}
