using Arcanum.Data.Hd;
using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaArtFontFace"/>; kept out of the player's game.</summary>
internal static class AreaArtFontFaceProbes
{
    /// <summary>ARC-UI-2940: a face of 225 synthetic glyph cells (5 × 12, advance 6) for self-tests that run without a game folder; draws white blocks.</summary>
    internal static AreaArtFontFace SyntheticForSelfTest() =>
        new(Enumerable.Repeat(new AreaInterfaceFrame(5, 12, Enumerable.Repeat((byte)255, 5 * 12 * 4).ToArray(), 6), 225).ToArray());
}
