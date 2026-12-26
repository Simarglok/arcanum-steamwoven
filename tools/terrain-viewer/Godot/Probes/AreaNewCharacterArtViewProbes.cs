using Arcanum.Presentation.Steamwoven;
using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaNewCharacterArtView"/>; kept out of the player's game.</summary>
internal static class AreaNewCharacterArtViewProbes
{
    internal static AreaNewCharacterView? ViewForSelfTest(this AreaNewCharacterArtView self) => self.Visible ? self._view : null;

    internal static bool PortraitForSelfTest(this AreaNewCharacterArtView self) => self.Visible && self._portrait is not null;

    internal static AreaCharacterDescription? DescriptionForSelfTest(this AreaNewCharacterArtView self) => self.Visible && self._view is { } view ? AreaNewCharacterArtLayout.Description(view, self._hover) : null;

    /// <summary>ARC-UI-3040: the kit's three draws of the screen as of the last draw (top strip, body, bottom strip), null while the screen draws its own art.</summary>
    internal static IReadOnlyList<SteamwovenKitDraw>? KitScreenForSelfTest(this AreaNewCharacterArtView self) => self._kit.DrawsForSelfTest();

    /// <summary>ARC-UI-3040: true when the kit part drawn for <paramref name="index"/> (0 top, 1 body, 2 bottom) is sampled nearest (its draw is exact).</summary>
    internal static bool KitSampledNearestForSelfTest(this AreaNewCharacterArtView self, int index) => self._kit.SampledNearestForSelfTest(index);

    internal static int FrameForSelfTest(this AreaNewCharacterArtView self, AreaNewCharacterArtButton button) => self.Frame(button);

    /// <summary>The window position of a screen point of the 800 × 600 screen.</summary>
    internal static Vector2 ScreenPointForSelfTest(this AreaNewCharacterArtView self, double x, double y) => self.GetGlobalTransform() * new Vector2((float)x, (float)y);

    /// <summary>ARC-UI-3347: the buttons the last redraw drew from the kit, for the self-test.</summary>
    internal static IReadOnlyList<int> RingsShownForSelfTest(this AreaNewCharacterArtView self) => [.. self._rings._shown, .. self._faces._items.Select(item => item.Art).Distinct()];
}
