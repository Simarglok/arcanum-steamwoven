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

    /// <summary>ARC-UI-5666: puts the round-part shadow of the rule (ARC-UI-3348) under every part of the arts <paramref name="arts"/>, which the table draws without one, until the view draws its parts again: the picture of the choice in #3324.</summary>
    internal static void CastShadowsForSelfTest(this AreaKitRoundPartsLayer self, IReadOnlyCollection<int> arts)
    {
        for (var i = 0; i < self._shown.Count; i++)
        {
            if (!arts.Contains(self._shown[i]) || AreaKitRoundParts.Of(self._shown[i]) is not { } part) continue;
            self._shadows[i].Place(part with { Shadowless = false }, null, self._items[i].Rect, false);
        }
    }

    /// <summary>ARC-UI-5666: how many textures each part shown now is made of (one for a whole face, more for a face of layers) and where it stands, in the layer's coordinates.</summary>
    internal static IReadOnlyList<(int Art, int Layers, Rect2 Rect)> PartsForSelfTest(this AreaKitRoundPartsLayer self) =>
        self._shown.Count == 0 ? [] : [.. self._items.Select(item => (item.Art, 1 + (item.Over?.Count ?? 0), item.Rect))];
}
