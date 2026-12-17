using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaKitStandIns"/>; kept out of the player's game.</summary>
internal static class AreaKitStandInsProbes
{
    /// <summary>The windows whose stand-ins were drawn since <see cref="ResetForSelfTest"/>, for the smoke (a window that draws none of its own art over the kit has passed here).</summary>
    internal static IReadOnlyCollection<SteamwovenKitWindow> DrawnForSelfTest() => [.. AreaKitStandIns.Drawn];

    internal static void ResetForSelfTest()
    { AreaKitStandIns.Drawn.Clear(); AreaKitStandIns.DrawnScreens.Clear(); }

    /// <summary>ARC-UI-3038: the two-strip screens whose stand-ins were drawn since <see cref="ResetForSelfTest"/>.</summary>
    internal static IReadOnlyCollection<SteamwovenKitScreen> DrawnScreensForSelfTest() => [.. AreaKitStandIns.DrawnScreens];
}
