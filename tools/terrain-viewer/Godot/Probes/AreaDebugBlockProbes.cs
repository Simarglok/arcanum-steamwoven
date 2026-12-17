using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaDebugBlock"/>; kept out of the player's game.</summary>
internal static class AreaDebugBlockProbes
{
    internal static string KeyTextForSelfTest(this AreaDebugBlock self) => self._key.Visible ? self._key.Text : string.Empty;

    internal static string MessageTextForSelfTest(this AreaDebugBlock self) => self._message.Visible ? self._message.Text : string.Empty;
}
