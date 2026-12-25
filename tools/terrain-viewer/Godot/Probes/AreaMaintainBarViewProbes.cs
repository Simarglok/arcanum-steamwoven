using Arcanum.Presentation;
using Arcanum.Simulation.Magic;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaMaintainBarView"/>; kept out of the player's game.</summary>
internal static class AreaMaintainBarViewProbes
{
    internal static Vector2 SlotCentreForSelfTest(this AreaMaintainBarView self, int slot) => self._slots[slot].GetGlobalRect().GetCenter();

    internal static Texture2D? SlotArtForSelfTest(this AreaMaintainBarView self, int slot) => self._slots[slot].Texture;

    /// <summary>ARC-UI-3189: the arts the kit draws on the bar now, slots first, then plugs.</summary>
    internal static AreaKitFaceLayer.Item[] KitFacesForSelfTest(this AreaMaintainBarView self) => [.. self._kitFaces._items];

    internal static bool PluggedForSelfTest(this AreaMaintainBarView self, int slot) => self._plugs[slot].Visible && self._plugs[slot].Texture is not null;
}
