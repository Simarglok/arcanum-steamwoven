using Arcanum.Presentation.Hud;
using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaSkillBarView"/>; kept out of the player's game.</summary>
internal static class AreaSkillBarViewProbes
{
    internal static Vector2? ButtonCentreForSelfTest(this AreaSkillBarView self, int button) => self._buttons[button].Visible ? self._buttons[button].GetGlobalRect().GetCenter() : null;

    internal static Control ButtonControlForSelfTest(this AreaSkillBarView self, int button) => self._buttons[button];

    internal static Texture2D? ButtonArtForSelfTest(this AreaSkillBarView self, int button) => self._buttons[button].Visible ? self._buttons[button].Texture : null;

    internal static Texture2D? BackgroundForSelfTest(this AreaSkillBarView self) => self._background.Visible ? self._background.Texture : null;
}
