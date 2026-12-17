using Arcanum.Data.Hd;
using Arcanum.Presentation.Steamwoven;
using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaMenuArtView"/>; kept out of the player's game.</summary>
internal static class AreaMenuArtViewProbes
{
    internal static IReadOnlyList<string> LabelsForSelfTest(this AreaMenuArtView self) => self.Visible ? self._labels : [];

    internal static IReadOnlyList<(int X, int Y, int Width, int Height)> ButtonsForSelfTest(this AreaMenuArtView self) => self.Visible ? self._buttons : [];

    /// <summary>The window position of a label's centre, or null.</summary>
    internal static Vector2? ButtonCentreForSelfTest(this AreaMenuArtView self, int index) => self.Visible && index >= 0 && index < self._buttons.Count
        ? self.GetGlobalTransform() * new Vector2(self._buttons[index].X + self._buttons[index].Width / 2f, self._buttons[index].Y + self._buttons[index].Height / 2f) : null;

    /// <summary>ARC-UI-061: the shown controls as "label: value" (a slider's value as value/top).</summary>
    internal static IReadOnlyList<string> ControlsForSelfTest(this AreaMenuArtView self) => self.Visible
        ? [.. self._controls.Select(control => $"{control.Label}: {control.ValueText}")] : [];

    /// <summary>ARC-UI-061: the points on the 800 × 600 screen where the last draw put the controls' backgrounds.</summary>
    internal static IReadOnlyList<(int X, int Y)> ControlPlacesForSelfTest(this AreaMenuArtView self) => self.Visible ? self._drawnPlaces : [];

    /// <summary>ARC-UI-061: an arrow's frame as drawn now (-1 none).</summary>
    internal static int ArrowFrameForSelfTest(this AreaMenuArtView self, int control, AreaOptionsArrow arrow) => self.Visible && self._controlArt is { } art && control >= 0 && control < self._controls.Count
        ? self.ArrowFrame(control * 2 + (int)arrow, arrow == AreaOptionsArrow.Less ? art.Less.Count : art.More.Count) : -1;

    /// <summary>ARC-UI-061: the window position of an arrow's centre, or null.</summary>
    internal static Vector2? ArrowCentreForSelfTest(this AreaMenuArtView self, int control, AreaOptionsArrow arrow) =>
        self.Visible && control * 2 + (int)arrow is var index && index >= 0 && index < self._arrows.Count
            ? self.GetGlobalTransform() * new Vector2(self._arrows[index].X + self._arrows[index].Width / 2f, self._arrows[index].Y + self._arrows[index].Height / 2f) : null;

    /// <summary>ARC-UI-3483: true while the window shown draws the pack's 16:9 plate, for the smokes (no black beside the composition then).</summary>
    internal static bool WidePlateForSelfTest(this AreaMenuArtView self) => self.WidescreenBackground() is not null;

    /// <summary>ARC-UI-2461: true when the kit plate drawn now is sampled nearest (its baked pixels are the device pixels), for the self-test.</summary>
    internal static bool KitPlateExactForSelfTest(this AreaMenuArtView self) => self.KitPlatePart() is { } kit && self.FullScreenPlan is { } plan && kit.Part.Width == plan.Zone.Width && kit.Part.Height == plan.Zone.Height;

    /// <summary>ARC-UI-2461: the id of the kit plate this menu draws now, for the self-test (null: the pack's or the original's plate).</summary>
    internal static string? KitPlateForSelfTest(this AreaMenuArtView self) => self.KitPlatePart()?.Part.Id;
}
