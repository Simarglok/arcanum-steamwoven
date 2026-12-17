using Arcanum.Presentation.Hud;
using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaBarCounterView"/>; kept out of the player's game.</summary>
internal static class AreaBarCounterViewProbes
{
    internal static Texture2D? IconForSelfTest(this AreaBarCounterView self) => self._icon.Visible ? self._icon.Texture : null;

    internal static Vector2? IconPositionForSelfTest(this AreaBarCounterView self) => self._icon.Visible ? self._icon.Position : null;

    internal static string? Counter3ForSelfTest(this AreaBarCounterView self) => self._counter3.Visible ? self._counter3.Text : null;

    internal static string? Counter4ForSelfTest(this AreaBarCounterView self) => self._counter4.Visible ? self._counter4.Text : null;

    internal static AreaArtFontFace? FontForSelfTest(this AreaBarCounterView self) => self._counter3.Face;

    internal static (int X, int Y)? Counter3PlacementForSelfTest(this AreaBarCounterView self) => self._counter3.Visible ? self._counter3.PlacementForSelfTest : null;

    internal static Rect2? Counter3RectForSelfTest(this AreaBarCounterView self) => self._counter3.Visible ? new Rect2(self._counter3.Position, self._counter3.Size) : null;

    internal static Rect2? Counter4RectForSelfTest(this AreaBarCounterView self) => self._counter4.Visible ? new Rect2(self._counter4.Position, self._counter4.Size) : null;
}
