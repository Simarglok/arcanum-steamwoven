using Arcanum.Presentation.Hud;
using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaHeroGauges"/>; kept out of the player's game.</summary>
internal static class AreaHeroGaugesProbes
{
    /// <summary>The drawn fills (the vials' rows in the bars, the compact columns' rows otherwise), the numbers and the poison.</summary>
    internal static (int Health, int Fatigue, string HealthText, string FatigueText, string? PoisonText, bool Poisoned) ValuesForSelfTest(this AreaHeroGauges self)
    {
            if (self._compact.Visible)
            {
                var c = self._compact.ValuesForSelfTest();
                return (c.Health.Rows, c.Fatigue.Rows, c.HealthText, c.FatigueText, c.PoisonText, c.Poisoned);
            }
            return (self._health.Filled, self._fatigue.Filled, self._healthNumber.Text, self._fatigueNumber.Text, self._poison.Visible ? self._poison.Text : null, self._life.Poisoned);
        }

    internal static bool ShownForSelfTest(this AreaHeroGauges self) => self.Visible;

    /// <summary>Whether the gauges sit in the interface bar's vials, and the health and fatigue gauges' window rectangles (the
    /// compact panel's rectangle twice without the bars).</summary>
    internal static (bool InBars, Rect2 Health, Rect2 Fatigue) PlacementForSelfTest(this AreaHeroGauges self) =>
        self._compact.Visible ? (false, self._compact.GetGlobalRect(), self._compact.GetGlobalRect()) : (true, self._health.GetGlobalRect(), self._fatigue.GetGlobalRect());

    /// <summary>The vials' fill art numbers drawn (null for a plain fill) and whether both draw the empty vial art.</summary>
    internal static (int? Health, int? Fatigue, bool Empty) VialArtForSelfTest(this AreaHeroGauges self) => (self._health.FillArt, self._fatigue.FillArt, self._health.EmptyArt && self._fatigue.EmptyArt);

    /// <summary>The bar font now drawing the numbers (null: the stand-in).</summary>
    internal static AreaArtFontFace? FontForSelfTest(this AreaHeroGauges self) => self._healthNumber.Face;
}
