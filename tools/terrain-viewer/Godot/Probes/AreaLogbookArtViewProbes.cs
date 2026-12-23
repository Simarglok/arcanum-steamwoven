using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaLogbookArtView"/>; kept out of the player's game.</summary>
internal static class AreaLogbookArtViewProbes
{
    internal static Vector2 WindowPointForSelfTest(this AreaLogbookArtView self, double x, double y) => self.GetGlobalTransform() * new Vector2((float)x, (float)y);

    /// <summary>ARC-UI-5216: the kit faces the view's face layer draws (the page arrows) and the arts whose own frame was drawn instead.</summary>
    internal static IReadOnlyList<AreaKitFaceLayer.Item> KitFacesForSelfTest(this AreaLogbookArtView self) => self._kitFaces._items;

    internal static IReadOnlyList<int> OwnFaceArtsForSelfTest(this AreaLogbookArtView self) => self._ownFaceArts;
}
