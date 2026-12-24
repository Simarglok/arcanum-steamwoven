using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-UI-3348: what the smoke stages read from <see cref="AreaKitRoundPartsLayer"/>; kept out of the player's game.</summary>
internal static class AreaKitRoundPartsLayerProbes
{
    /// <summary>The arts whose shadow the layer draws now, each with the offset and the sigma (units) its shader holds.</summary>
    internal static IReadOnlyList<(int Art, float Offset, float Sigma)> ShadowsForSelfTest(this AreaKitRoundPartsLayer self) =>
    [
        .. self._shown.Select((art, i) => (Art: art, Node: self._shadows[i])).Where(row => row.Node.Visible)
            .Select(row => (row.Art, row.Node._material.GetShaderParameter("shadow").AsVector2().X, row.Node._material.GetShaderParameter("shadow_shape").AsVector2().X)),
    ];

    /// <summary>Puts one offset and sigma under every shadow of the layer until the view draws its parts again: the picture of the fixed shadow of before ARC-UI-3348.</summary>
    internal static void UseOneShadowForSelfTest(this AreaKitRoundPartsLayer self, float offset, float sigma)
    {
        foreach (var node in self._shadows)
        {
            node._material.SetShaderParameter("shadow", new Vector2(offset, offset));
            node._material.SetShaderParameter("shadow_shape", new Vector2(sigma, AreaKitRoundParts.ShadowStrength));
        }
    }
}
