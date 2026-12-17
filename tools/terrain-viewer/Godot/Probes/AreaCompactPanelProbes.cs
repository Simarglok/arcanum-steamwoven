using Arcanum.Presentation.Hud;
using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaCompactPanel"/>; kept out of the player's game.</summary>
internal static class AreaCompactPanelProbes
{
    internal static ((int Top, int Rows) Health, (int Top, int Rows) Fatigue, string HealthText, string FatigueText, string? PoisonText, bool Poisoned) ValuesForSelfTest(this AreaCompactPanel self) =>
        (self._health, self._fatigue, self._healthNumber.Text, self._fatigueNumber.Text, self._poison.Visible ? self._poison.Text : null, self._poisoned);
}
