using Arcanum.Presentation.Hud;
using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaSpellBarView"/>; kept out of the player's game.</summary>
internal static class AreaSpellBarViewProbes
{
    internal static Vector2? CollegeCentreForSelfTest(this AreaSpellBarView self, int college) => self._colleges[college].Visible ? self._colleges[college].GetGlobalRect().GetCenter() : null;

    internal static Vector2? SpellCentreForSelfTest(this AreaSpellBarView self, int spell) =>
        self._look?.Spells.Any(button => button.Number == spell) == true && spell % SpellPaneRules.Ranks is var rank && self._spells[rank].Visible
            ? self._spells[rank].GetGlobalRect().GetCenter() : null;

    internal static Control SpellControlForSelfTest(this AreaSpellBarView self, int spell) => self._spells[spell % SpellPaneRules.Ranks];

    internal static Texture2D? CollegeArtForSelfTest(this AreaSpellBarView self, int college) => self._colleges[college].Visible ? self._colleges[college].Texture : null;

    internal static Texture2D? SpellArtForSelfTest(this AreaSpellBarView self, int rank) => self._spells[rank].Visible ? self._spells[rank].Texture : null;

    internal static Texture2D? BackgroundForSelfTest(this AreaSpellBarView self) => self._background.Visible ? self._background.Texture : null;

    internal static IReadOnlyList<int> ShownCollegesForSelfTest(this AreaSpellBarView self) => self._look?.Colleges.Select(button => button.Number).ToArray() ?? [];

    internal static IReadOnlyList<int> ShownSpellsForSelfTest(this AreaSpellBarView self) => self._look?.Spells.Select(button => button.Number).ToArray() ?? [];
}
