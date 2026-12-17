using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaClockView"/>; kept out of the player's game.</summary>
internal static class AreaClockViewProbes
{
    /// <summary>The moon art the last draw used (null without a face).</summary>
    internal static int? MoonArtForSelfTest(this AreaClockView self) => self._face?.MoonArt;
}
