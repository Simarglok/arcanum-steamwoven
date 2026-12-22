using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaFateView"/>; kept out of the player's game.</summary>
internal static class AreaFateViewProbes
{
    internal static int? HoveredForSelfTest(this AreaFateView self) => self._buttons.Hovered;

    internal static bool DownForSelfTest(this AreaFateView self, int kind) => self._buttons.IsOn(kind);

    internal static Vector2 ButtonCentreForSelfTest(this AreaFateView self, int kind)
    {
        var (x, y) = AreaFateLayout.ButtonAt(kind);
        var (width, height) = self.ButtonSize();
        return self.GetGlobalTransform() * new Vector2(x + width / 2f, y + height / 2f);
    }

    internal static Rect2 WindowRectForSelfTest(this AreaFateView self) => new(self.GlobalPosition, self.Size * self.Scale);

    internal static int FrameForSelfTest(this AreaFateView self, int kind) => AreaGameBarLayout.Frame(self._buttons.Look(kind), self.ButtonFrames());

    internal static IReadOnlyList<(int Art, HdInterfaceTexture Texture)> TexturesForSelfTest(this AreaFateView self, IEnumerable<int> arts) =>
        [.. arts.Where(self._art.ContainsKey).SelectMany(number => self._art[number].OfType<HdInterfaceTexture>().Select(texture => (number, texture)))];

    /// <summary>ARC-UI-5230: the kit faces the view's face layer draws (one for each button the set holds the idle face of).</summary>
    internal static IReadOnlyList<AreaKitFaceLayer.Item> KitFacesForSelfTest(this AreaFateView self) => self._kitFaces._items;
}
