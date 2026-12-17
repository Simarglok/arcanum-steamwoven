using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaArtTip"/>; kept out of the player's game.</summary>
internal static class AreaArtTipProbes
{
    /// <summary>The hint now shown, "" none (a self-test).</summary>
    internal static string ShownForSelfTest(SceneTree tree) => tree.Root.GetNodeOrNull<AreaArtTipPopup>(AreaArtTipPopup.NodeName)?.Shown ?? "";
}
