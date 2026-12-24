using Arcanum.Presentation;
using Arcanum.Simulation.Technology;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaSchematicWindowView"/>; kept out of the player's game.</summary>
internal static class AreaSchematicWindowViewProbes
{
    internal static Vector2 PointForSelfTest(this AreaSchematicWindowView self, double x, double y) => self.GetGlobalTransform() * new Vector2((float)x, (float)y);

    internal static int? HoveredForSelfTest(this AreaSchematicWindowView self) => self._hovered is { } hit ? (int)hit.Kind * 100 + hit.A : null;

    /// <summary>ARC-DEV-3749: the arts of the buttons the pointer lights and holds now (the native smoke; a slot region has no button art).</summary>
    internal static (int? Hovered, int? Held) PointerArtsForSelfTest(this AreaSchematicWindowView self) => (self._hovered is { Kind: not AreaSchematicWindowView.Kind.Slot } hit ? self.Place(hit).Art : null, self._press.Held is { } held ? self.Place(held).Art : null);

    /// <summary>ARC-UI-3341: the kit faces the window's page arrows show now (the native smoke).</summary>
    internal static IReadOnlyList<AreaKitFaceLayer.Item> KitFacesForSelfTest(this AreaSchematicWindowView self) => self._kitFaces.ShownForSelfTest();

    /// <summary>ARC-UI-4230: the layers the last draw laid, bottom to top (paper, record ink, ruling), for the self-test; the ink is empty when the record is drawn from its original art.</summary>
    internal static (IReadOnlyList<AreaKitBlendLayer.Piece> Paper, IReadOnlyList<AreaKitBlendLayer.Piece> Ink, IReadOnlyList<AreaKitBlendLayer.Piece> Ruling) SheetLayersForSelfTest(this AreaSchematicWindowView self) => (self._paper.ShownForSelfTest(), self._recordInk.ShownForSelfTest(), self._ruling.ShownForSelfTest());

    /// <summary>ARC-UI-4230: the blend modes of the three layers, bottom to top, for the self-test.</summary>
    internal static (CanvasItemMaterial.BlendModeEnum Paper, CanvasItemMaterial.BlendModeEnum Ink, CanvasItemMaterial.BlendModeEnum Ruling) SheetBlendModesForSelfTest(this AreaSchematicWindowView self) => (self._paper.Mode, self._recordInk.Mode, self._ruling.Mode);

    /// <summary>ARC-UI-3341: the page arrows the last draw painted from their arts' own frames (the native smoke).</summary>
    internal static IReadOnlyList<int> OwnFaceArtsForSelfTest(this AreaSchematicWindowView self) => self._ownFaceArts;
}
