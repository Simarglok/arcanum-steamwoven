using Arcanum.Presentation.Steamwoven;
using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaSaveListArtView"/>; kept out of the player's game.</summary>
internal static class AreaSaveListArtViewProbes
{
    /// <summary>The shown rows' texts as drawn (fitted), from the scroll top.</summary>
    internal static IReadOnlyList<string> ShownRowsForSelfTest(this AreaSaveListArtView self) => self.Visible && self._font is { } font
        ? [.. Enumerable.Range(self._top, Math.Clamp(self._rows.Count - self._top, 0, AreaSaveListArtLayout.ShownRows))
            .Select(row => AreaSaveListArtLayout.Fit(font, self._rows[row], AreaSaveListArtLayout.Row(0).Width))] : [];

    /// <summary>ARC-UI-3038: the kit's three draws of the screen as of the last draw (top strip, body, bottom strip), null while the screen draws its own art.</summary>
    internal static IReadOnlyList<SteamwovenKitDraw>? KitScreenForSelfTest(this AreaSaveListArtView self) => self._kit.DrawsForSelfTest();

    /// <summary>ARC-UI-3038: true when the kit part drawn for <paramref name="index"/> (0 top, 1 body, 2 bottom) is sampled nearest (its draw is exact).</summary>
    internal static bool KitSampledNearestForSelfTest(this AreaSaveListArtView self, int index) => self._kit.SampledNearestForSelfTest(index);

    internal static int FrameForSelfTest(this AreaSaveListArtView self, AreaSaveListArtButton button) => self.Frame(button);

    internal static int ToggleFrameForSelfTest(this AreaSaveListArtView self) => self.ToggleFrame();

    /// <summary>The info display's texts as drawn now (none while it is off or there is no info).</summary>
    internal static IReadOnlyList<AreaSaveInfoText> InfoTextsForSelfTest(this AreaSaveListArtView self) => self.Visible ? self.InfoTexts() : [];

    internal static bool PortraitDrawnForSelfTest(this AreaSaveListArtView self) => self.Visible && self._infoShown && self._info is { Portrait: > 0 } && !self._unread && self._portrait is not null;

    /// <summary>ARC-UI-3510 (MW34): whether the lens is filled black (no game behind the window) and whether it shows the picture of the world around the hero.</summary>
    internal static (bool Black, bool World) LensForSelfTest(this AreaSaveListArtView self) => (self.LensBlack, self.LensView is not null);

    /// <summary>The window position of a screen point of the 800 × 600 screen.</summary>
    internal static Vector2 ScreenPointForSelfTest(this AreaSaveListArtView self, double x, double y) => self.GetGlobalTransform() * new Vector2((float)x, (float)y);
}
