using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaLogbookArtView"/>; kept out of the player's game.</summary>
internal static class AreaLogbookArtViewProbes
{
    internal static Vector2 WindowPointForSelfTest(this AreaLogbookArtView self, double x, double y) => self.GetGlobalTransform() * new Vector2((float)x, (float)y);
}
