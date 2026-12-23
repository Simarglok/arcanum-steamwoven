using Arcanum.Data.Written;
using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaReadingArtView"/>; kept out of the player's game.</summary>
internal static class AreaReadingArtViewProbes
{
    internal static IReadOnlyList<AreaReadingLine> LinesForSelfTest(this AreaReadingArtView self) => self.Lines();

    /// <summary>ARC-UI-5216: the kit faces the view's face layer draws (the book arrows).</summary>
    internal static IReadOnlyList<AreaKitFaceLayer.Item> KitFacesForSelfTest(this AreaReadingArtView self) => self._kitFaces._items;
}
