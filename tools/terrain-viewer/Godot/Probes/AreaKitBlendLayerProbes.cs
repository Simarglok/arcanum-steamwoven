using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaKitBlendLayer"/>; kept out of the player's game.</summary>
internal static class AreaKitBlendLayerProbes
{
    /// <summary>What the layer lays now, in order, for the self-test.</summary>
    internal static IReadOnlyList<AreaKitBlendLayer.Piece> ShownForSelfTest(this AreaKitBlendLayer self) => self._pieces;
}
