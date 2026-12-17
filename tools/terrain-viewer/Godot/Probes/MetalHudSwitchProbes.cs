using Arcanum.Presentation;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="MetalHudSwitch"/>; kept out of the player's game.</summary>
internal static class MetalHudSwitchProbes
{
    /// <summary>The window server's number of <paramref name="window"/> (an <c>NSWindow*</c>), for the smoke's capture of the HUD.</summary>
    internal static long WindowNumberForSelfTest(long window) => OperatingSystem.IsMacOS() && window != 0 ? (long)MetalHudSwitch.Send((IntPtr)window, MetalHudSwitch.Selector("windowNumber")) : 0;
}
