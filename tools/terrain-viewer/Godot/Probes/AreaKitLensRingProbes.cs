using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaKitLensRing"/>; kept out of the player's game.</summary>
internal static class AreaKitLensRingProbes
{
    /// <summary>The parts the windows on screen show as their lens ring now, for the self-test: a kit window with a lens has exactly one.</summary>
    internal static IReadOnlyList<string> ShownForSelfTest() => [.. AreaKitLensRing.OnScreen.Where(view => view.Part is not null).Select(view => view.Part!)];

    /// <summary>The windows on screen whose last draw used the old lens art's ring, for the self-test.</summary>
    internal static int ArtRingsForSelfTest() => AreaKitLensRing.OnScreen.Count(view => view.DrewArt);
}
