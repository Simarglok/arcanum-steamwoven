using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="SteamwovenKitPieceView"/>; kept out of the player's game.</summary>
internal static class SteamwovenKitPieceViewProbes
{
    /// <summary>The size of the texture shown, for the self-test.</summary>
    internal static Vector2I PixelSizeForSelfTest(this SteamwovenKitPieceView self) => self.Texture is { } texture ? new Vector2I(texture.GetWidth(), texture.GetHeight()) : Vector2I.Zero;
}
