using Arcanum.Presentation.Steamwoven;
using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaShopArtView"/>; kept out of the player's game.</summary>
internal static class AreaShopArtViewProbes
{
    /// <summary>ARC-UI-3041: the kit's draws of the screen as of the last draw (top strip, body piece or pieces, bottom strip), null while the screen draws its own art.</summary>
    internal static IReadOnlyList<SteamwovenKitDraw>? KitScreenForSelfTest(this AreaShopArtView self) => self.Kit.DrawsForSelfTest();

    /// <summary>ARC-UI-3041: true when the kit part drawn for <paramref name="index"/> (0 top, then the body piece or pieces, last the bottom strip) is sampled nearest (its draw is exact).</summary>
    internal static bool KitSampledNearestForSelfTest(this AreaShopArtView self, int index) => self.Kit.SampledNearestForSelfTest(index);

    internal static int FrameForSelfTest(this AreaShopArtView self, AreaShopArtButton button) => self.Frame(button);

    /// <summary>The window position of a screen point of the 800 × 600 screen.</summary>
    internal static Vector2 ScreenPointForSelfTest(this AreaShopArtView self, double x, double y) => self.GetGlobalTransform() * new Vector2((float)x, (float)y);
}
