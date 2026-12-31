using Arcanum.Presentation.Hud;
using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaWindowLifeBars"/>; kept out of the player's game.</summary>
internal static class AreaWindowLifeBarsProbes
{
    internal static (int Health, string HealthText, int Fatigue, string FatigueText, bool Poisoned)? ValuesForSelfTest(this AreaWindowLifeBars self) =>
        self.Visible ? (self._health.Filled, self._healthText.Text, self._fatigue.Filled, self._fatigueText.Text, self._health.FillColor == AreaLifeBar.PoisonedHealthColor) : null;

    /// <summary>The arts the bars are drawn from, the kit's or the art's own frames; none while the plain bars stand in. (ARC-UI-6793)</summary>
    internal static int[] ArtsForSelfTest(this AreaWindowLifeBars self) =>
        self._health.Visible || self._fatigue.Visible ? [] : [.. self._kitBars._items.Concat(self._artBars._items).Select(item => item.Art)];

    /// <summary>The arts of the original's hover window (0x553F70) for a life: full while anything is left, empty while anything is missing.</summary>
    internal static int[] ArtsOf(AreaLife life)
    {
        var (health, fatigue) = (LifeBarRules.Percent(life.Health, life.MaxHealth), LifeBarRules.Percent(life.Fatigue, life.MaxFatigue));
        var arts = new List<int>();
        if (health > 0) arts.Add(life.Poisoned ? 665 : 463);
        if (health < 100) arts.Add(life.Poisoned ? 666 : 464);
        if (fatigue > 0) arts.Add(465);
        if (fatigue < 100) arts.Add(466);
        return [.. arts];
    }
}
