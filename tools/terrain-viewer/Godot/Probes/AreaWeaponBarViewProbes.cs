using Arcanum.Presentation.Hud;
using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaWeaponBarView"/>; kept out of the player's game.</summary>
internal static class AreaWeaponBarViewProbes
{
    internal static Vector2? ButtonCentreForSelfTest(this AreaWeaponBarView self) => self._button.Visible ? self._button.GetGlobalRect().GetCenter() : null;

    internal static Vector2? ButtonPositionForSelfTest(this AreaWeaponBarView self) => self._button.Visible ? self._button.Position : null;

    internal static Vector2? SlotCentreForSelfTest(this AreaWeaponBarView self, int slot) => slot >= 0 && slot < self._slots.Length && self._slots[slot].Visible ? self._slots[slot].GetGlobalRect().GetCenter() : null;

    internal static Vector2? SlotPositionForSelfTest(this AreaWeaponBarView self, int slot) => slot >= 0 && slot < self._slots.Length && self._slots[slot].Visible ? self._slots[slot].Position : null;

    internal static Control SlotControlForSelfTest(this AreaWeaponBarView self, int slot) => self._slots[slot];

    internal static Texture2D? ButtonArtForSelfTest(this AreaWeaponBarView self) => self._button.Visible ? self._button.Texture : null;

    internal static Texture2D? BackgroundForSelfTest(this AreaWeaponBarView self) => self._background.Visible ? self._background.Texture : null;

    internal static Texture2D? SlotArtForSelfTest(this AreaWeaponBarView self, int slot) => slot >= 0 && slot < self._slots.Length && self._slots[slot].Visible ? self._slots[slot].Texture : null;

    internal static IReadOnlyList<int> ShownSlotsForSelfTest(this AreaWeaponBarView self) => self._look is { PaneShown: true } look ? look.Slots.Select(slot => slot.Slot).ToArray() : [];
}
