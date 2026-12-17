using Arcanum.Presentation.Steamwoven;
using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="SteamwovenKitView"/>; kept out of the player's game.</summary>
internal static class SteamwovenKitViewProbes
{
    /// <summary>The parts drawn now, for the self-test.</summary>
    internal static IReadOnlyList<SteamwovenKitDraw> DrawsForSelfTest(this SteamwovenKitView self) => [.. self._items.Select(item => item.Draw)];
}
