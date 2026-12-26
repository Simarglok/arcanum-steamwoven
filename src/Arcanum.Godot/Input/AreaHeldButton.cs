using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-UI-5430: the left mouse button's own state, which the views with held buttons ask besides the events they get.</summary>
internal static class AreaHeldButton
{
    /// <summary>The state a smoke gives in place of the device's; null in play.</summary>
    internal static bool? DownForSelfTest { get; set; }

    internal static bool Down => DownForSelfTest ?? Godot.Input.IsMouseButtonPressed(MouseButton.Left);
}
