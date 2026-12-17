using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaSleepView"/>; kept out of the player's game.</summary>
internal static class AreaSleepViewProbes
{
    internal static Rect2 WindowRectForSelfTest(this AreaSleepView self) => new(self.GlobalPosition, self.Size * self.Scale);

    internal static int FrameForSelfTest(this AreaSleepView self, int row) => AreaGameBarLayout.Frame(self._buttons.Look(row), self.ButtonFrames());

    internal static IReadOnlyList<(int Art, HdInterfaceTexture Texture)> TexturesForSelfTest(this AreaSleepView self, IEnumerable<int> arts) =>
        [.. arts.Where(self._art.ContainsKey).SelectMany(number => self._art[number].OfType<HdInterfaceTexture>().Select(texture => (number, texture)))];

    /// <summary>A left click on a row's button as the pointer does it: it moves onto the button, presses and releases there (self-test and smoke).</summary>
    internal static void ClickForSelfTest(this AreaSleepView self, int row)
    {
        var (x, y) = AreaSleepLayout.ButtonAt(row);
        var (width, height) = self.ButtonSize();
        var at = new Vector2(x + width / 2f, y + height / 2f);
        self._GuiInput(new InputEventMouseMotion { Position = at });
        self._GuiInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = at });
        self._GuiInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = at });
    }

    /// <summary>The pointer moves onto a row's button (self-test and smoke).</summary>
    internal static void HoverForSelfTest(this AreaSleepView self, int row)
    {
        var (x, y) = AreaSleepLayout.ButtonAt(row);
        var (width, height) = self.ButtonSize();
        self._GuiInput(new InputEventMouseMotion { Position = new Vector2(x + width / 2f, y + height / 2f) });
    }

    internal static int ButtonFramesForSelfTest(this AreaSleepView self) => self.ButtonFrames();
}
