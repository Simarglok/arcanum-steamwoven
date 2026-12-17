using Arcanum.Presentation.Hud;
using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaOrderLineView"/>; kept out of the player's game.</summary>
internal static class AreaOrderLineViewProbes
{
    internal static Texture2D? BackgroundForSelfTest(this AreaOrderLineView self) => self._background.Visible ? self._background.Texture : null;

    internal static string TextForSelfTest(this AreaOrderLineView self) => self._text.Shown;
}
