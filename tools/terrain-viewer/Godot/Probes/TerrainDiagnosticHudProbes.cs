using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="TerrainDiagnosticHud"/>; kept out of the player's game.</summary>
internal static class TerrainDiagnosticHudProbes
{
    internal static void AddOverflowProbeForSelfTest(this TerrainDiagnosticHud self)
    {
        if (self._detail is null) return;
        // Exercise the production label/container range with real wrapped
        // content. This is self-test-only diagnostic text, never a normal
        // launch claim or source-data observation.
        for (var line = 0; line < 48; line++)
            self._detail.Text += $"\nWrapped diagnostic overflow probe {line}: viewport layout must preserve the sticky policy summary.";
        self._detail.CustomMinimumSize = new Vector2(0, 2000);
    }

    /// <summary>Self-test (ARC-UI-1994): the shown panel's left inset; a hidden panel's is the one last set by <see cref="SetLeftInset"/>.</summary>
    internal static float LeftInsetForSelfTest(this TerrainDiagnosticHud self) => self._panel is { Visible: true } panel ? panel.OffsetLeft - 16 : self._leftInset;
}
