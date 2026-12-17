using Arcanum.Presentation.Hud;
using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaMapNoteEntryView"/>; kept out of the player's game.</summary>
internal static class AreaMapNoteEntryViewProbes
{
    internal static Texture2D? BackgroundForSelfTest(this AreaMapNoteEntryView self) => self._background.Visible ? self._background.Texture : null;

    internal static Vector2? ButtonCentreForSelfTest(this AreaMapNoteEntryView self, MapNoteAction action) => self._buttons[(int)action].Visible ? self._buttons[(int)action].GetGlobalRect().GetCenter() : null;

    internal static Vector2? MarkerCentreForSelfTest(this AreaMapNoteEntryView self, int type) => self._markers[type].Visible ? self._markers[type].GetGlobalRect().GetCenter() : null;

    /// <summary>ARC-UI-3347: the buttons drawn from the kit now, for the self-test.</summary>
    internal static IReadOnlyList<int> RingsShownForSelfTest(this AreaMapNoteEntryView self) => self._rings._shown;
}
