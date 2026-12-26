using Arcanum.Presentation.Steamwoven;
using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaKitTwoStripLayer"/>; kept out of the player's game.</summary>
internal static class AreaKitTwoStripLayerProbes
{
    /// <summary>The kit's draws of the screen as of the last <see cref="Compose"/> (top strip, body, bottom strip, then the hardware layers over the strips, ARC-UI-3260); null while the screen draws its own art.</summary>
    internal static IReadOnlyList<SteamwovenKitDraw>? DrawsForSelfTest(this AreaKitTwoStripLayer self) => self._parts?.Select(item => item.Draw).ToList();

    /// <summary>True when the part drawn for <paramref name="index"/> (0 top, 1 body, 2 bottom) is sampled nearest (its draw is exact).</summary>
    internal static bool SampledNearestForSelfTest(this AreaKitTwoStripLayer self, int index) => self._parts is { } parts && index < parts.Count
        && self._sampled.Any(entry => ReferenceEquals(entry.Key.Texture, parts[index].Texture) && entry.Key.Exact == parts[index].Draw.Exact && entry.Value.TextureFilter == CanvasItem.TextureFilterEnum.Nearest);
}
