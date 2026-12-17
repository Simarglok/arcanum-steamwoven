using Arcanum.Presentation;
using Arcanum.Simulation.Equipment;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaInventoryGridArea"/>; kept out of the player's game.</summary>
internal static class AreaInventoryGridAreaProbes
{
    /// <summary>ARC-UI-3370: the middle of a push button's art at its place in this window, in frame units (the self-test drives it).</summary>
    internal static Vector2 ButtonCentreForSelfTest(this AreaInventoryGridArea self, AreaWindowButton button)
    {
        (float X, float Y) at = button switch
        {
            AreaWindowButton.Arrange => (AreaInventoryArtLayout.ArrangeButton.X, AreaInventoryArtLayout.ArrangeButton.Y),
            AreaWindowButton.TakeAll => (AreaLootArtLayout.TakeAll.X, AreaLootArtLayout.TakeAll.Y),
            AreaWindowButton.CycleLeft => (AreaBarterArtLayout.CycleLeft.X, AreaBarterArtLayout.CycleLeft.Y),
            AreaWindowButton.CycleRight => (AreaBarterArtLayout.CycleRight.X, AreaBarterArtLayout.CycleRight.Y),
            AreaWindowButton.StatWeapon or AreaWindowButton.StatArmour => AreaStatHotSpots.ArtButton(self.LookMode, button == AreaWindowButton.StatWeapon),
            _ => throw new ArgumentOutOfRangeException(nameof(button), button, "a push button"),
        };
        var art = self.Look!.Art[AreaInventoryGridArea.ArtOf(button)];
        return new(at.X + art.GetWidth() / 2f, at.Y + art.GetHeight() / 2f);
    }

    /// <summary>ARC-UI-3370: the buttons the last redraw drew, each with the frame it took, for the self-test.</summary>
    internal static IReadOnlyDictionary<AreaWindowButton, int> ButtonsDrawnForSelfTest(this AreaInventoryGridArea self) => self._buttonsDrawn;

    /// <summary>A frame point on the screen (for the self-test).</summary>
    internal static Vector2 FrameToScreenForSelfTest(this AreaInventoryGridArea self, Vector2 frame) => self.GetGlobalTransformWithCanvas() * (frame * self._scale);

    /// <summary>ARC-DEV-306: the screen point of a frame point (for the native smoke, which pushes real pointer events).</summary>
    internal static Vector2 ScreenPointForSelfTest(this AreaInventoryGridArea self, Vector2 frame) => self.GetGlobalTransformWithCanvas() * (frame * self._scale);

    /// <summary>ARC-UI-3347: the buttons the last redraw drew from the kit, for the self-test.</summary>
    internal static IReadOnlyList<int> RingsShownForSelfTest(this AreaInventoryGridArea self) => self._rings._shown;
}
