using Arcanum.Presentation.Hud;
using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaHoverLifeBars"/>; kept out of the player's game.</summary>
internal static class AreaHoverLifeBarsProbes
{
    internal static (int Health, string HealthText, int Fatigue, string FatigueText, bool Poisoned)? ValuesForSelfTest(this AreaHoverLifeBars self) =>
        self.Visible ? (self._health.Filled, self._healthText.Text, self._fatigue.Filled, self._fatigueText.Text, self._health.FillColor == AreaLifeBar.PoisonedHealthColor) : null;
}
