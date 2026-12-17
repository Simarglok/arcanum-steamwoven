using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaKitFaceLayer"/>; kept out of the player's game.</summary>
internal static class AreaKitFaceLayerProbes
{
    /// <summary>The faces the layer shows now, in the order given, for the self-test.</summary>
    internal static IReadOnlyList<AreaKitFaceLayer.Item> ShownForSelfTest(this AreaKitFaceLayer self) => self._items;
}
