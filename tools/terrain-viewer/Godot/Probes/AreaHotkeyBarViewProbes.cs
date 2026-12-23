using Arcanum.Presentation.Hud;
using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaHotkeyBarView"/>; kept out of the player's game.</summary>
internal static class AreaHotkeyBarViewProbes
{
    internal static Vector2 SlotCentreForSelfTest(this AreaHotkeyBarView self, int entry) => self._slots[entry].GetGlobalRect().GetCenter();

    internal static Vector2 RecentCentreForSelfTest(this AreaHotkeyBarView self, int index) => self._recent[index].GetGlobalRect().GetCenter();

    internal static Texture2D? IconForSelfTest(this AreaHotkeyBarView self, int entry) => self._icons[entry].Visible ? self._icons[entry].Texture : null;

    internal static string CountForSelfTest(this AreaHotkeyBarView self, int entry) => self._counts[entry].Visible ? self._counts[entry].Text : "";

    internal static string StandInForSelfTest(this AreaHotkeyBarView self, int entry) => self._standIns[entry].Visible ? self._standIns[entry].Text : "";

    internal static Texture2D? SlotArtForSelfTest(this AreaHotkeyBarView self, int entry) => self._slots[entry].Texture;

    internal static Control RecentControlForSelfTest(this AreaHotkeyBarView self, int index) => self._recent[index];

    internal static Texture2D? RecentArtForSelfTest(this AreaHotkeyBarView self, int index) => self._recent[index].Texture;

    internal static bool GhostShownForSelfTest(this AreaHotkeyBarView self) => self._ghost.Visible;

    internal static int LampArtForSelfTest(this AreaHotkeyBarView self) => self._lampArt;

    internal static bool LampFromKitForSelfTest(this AreaHotkeyBarView self) => self._lampFace is { _items.Length: 1 } && self._light!.Texture is null;

    /// <summary>ARC-UI-5240: the drawn lamp's centre in window pixels: the kit lens's rectangle, else the art's.</summary>
    internal static Vector2 LampCentreForSelfTest(this AreaHotkeyBarView self) => self._lampFace is { _items: [var item] } face
        ? face.GetGlobalTransformWithCanvas() * item.Rect.GetCenter() : self._light!.GetGlobalTransformWithCanvas() * (self._light.Size / 2);

    internal static int RecentButtonsForSelfTest(this AreaHotkeyBarView self) => self._recent.Count(button => button is not null) + (self._light is null ? 0 : 1);
}
