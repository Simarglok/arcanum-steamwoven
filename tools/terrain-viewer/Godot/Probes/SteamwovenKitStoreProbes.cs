using Arcanum.Presentation.Steamwoven;
using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="SteamwovenKitStore"/>; kept out of the player's game.</summary>
internal static class SteamwovenKitStoreProbes
{
    /// <summary>How many textures are resident now, for the self-test (SWI-RUN-5).</summary>
    internal static IReadOnlyList<string> ResidentForSelfTest() => [.. SteamwovenKitStore.Textures.Where(pair => pair.Value is not null).Select(pair => pair.Key)];
}
