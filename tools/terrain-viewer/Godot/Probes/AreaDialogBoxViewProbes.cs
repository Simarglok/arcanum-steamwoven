using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaDialogBoxView"/>; kept out of the player's game.</summary>
internal static class AreaDialogBoxViewProbes
{
    internal static string TextForSelfTest(this AreaDialogBoxView self) => self.Visible ? self._text : "";

    internal static int LinesForSelfTest(this AreaDialogBoxView self) => self.Visible ? self._lines.Count : 0;

    /// <summary>The window position of a button's centre (true: yes), or null.</summary>
    internal static Vector2? ButtonCentreForSelfTest(this AreaDialogBoxView self, bool yes) => self.Visible && self._art is { } art && self.Index(yes) is var index and >= 0
        ? self.GetGlobalTransform() * new Vector2(self._buttons[index].X + self.ButtonSize(art, index).X / 2f, self._buttons[index].Y + self.ButtonSize(art, index).Y / 2f) : null;

    /// <summary>The frame a button shows now (-1 none).</summary>
    internal static int ButtonFrameForSelfTest(this AreaDialogBoxView self, bool yes) => self.Visible && self._art is { } art && self.Index(yes) is var index and >= 0 ? self.Frame(index, art.Buttons[self._buttons[index].Art].Count) : -1;

    /// <summary>ARC-UI-3347: the buttons the last redraw drew from the kit, for the self-test.</summary>
    internal static IReadOnlyList<int> RingsShownForSelfTest(this AreaDialogBoxView self) => self._rings._shown;

    /// <summary>ARC-UI-1819: the textures of the box (the background 822, then the frames of the buttons it shows) with their art numbers, for the native smoke.</summary>
    internal static IReadOnlyList<(int Art, HdInterfaceTexture Texture)> TexturesForSelfTest(this AreaDialogBoxView self) => self._art is not { } art ? [] :
    [
        .. new[] { (AreaDialogBoxLayout.BackgroundArt, art.Background) }.Concat(self._buttons.Select(button => button.Art).Distinct()
            .SelectMany(number => art.Buttons[number].Select(frame => (number, frame)))).Where(pair => pair.Item2 is HdInterfaceTexture)
            .Select(pair => (pair.Item1, (HdInterfaceTexture)pair.Item2)),
    ];
}
