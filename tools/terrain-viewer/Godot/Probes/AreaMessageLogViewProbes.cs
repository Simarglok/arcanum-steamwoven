using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaMessageLogView"/>; kept out of the player's game.</summary>
internal static class AreaMessageLogViewProbes
{
    /// <summary>The texts drawn now (a text with at least one line on screen), joined by line breaks ("" when nothing is drawn).</summary>
    internal static string ShownTextForSelfTest(this AreaMessageLogView self) => self.Visible && self._clear.Visible ? string.Join("\n", self.DrawnTexts().Select(text => text.Text)) : "";

    /// <summary>How many of the drawing's texts have at least one line on screen.</summary>
    internal static int DrawnTextsForSelfTest(this AreaMessageLogView self) => self.Visible && self._clear.Visible ? self.DrawnTexts().Count() : 0;

    /// <summary>Whether the original's font art draws the texts (false: the viewer's font).</summary>
    internal static bool ArtFontsForSelfTest(this AreaMessageLogView self) => self._fonts is not null;

    /// <summary>The hover text drawn now ("" when the window shows no hover text).</summary>
    internal static string HoverTextForSelfTest(this AreaMessageLogView self) => self._log.Shown is { Kind: AreaMessageKind.Hover } && self.Visible && self._clear.Visible ? self.ShownTextForSelfTest() : "";

    /// <summary>ARC-UI-035: the kind of the drawing shown now (null when nothing is drawn), the colour of its first text, the icon drawn
    /// and the name a hover wrote into a pane's text area ("" none).</summary>
    internal static AreaMessageKind? ShownKindForSelfTest(this AreaMessageLogView self) => self.Visible && self._clear.Visible ? self._log.Shown?.Kind : null;

    internal static Color FirstTextColourForSelfTest(this AreaMessageLogView self) => self._fonts is not null ? (self._artTexts.Count > 0 ? AreaMessageLogView.Colour(self._artTexts[0].Colour) : Colors.White) : self._labels[0].Modulate;

    /// <summary>ARC-UI-124: the numbers of the combat panel's arts drawn now (the bullseye first), empty without a panel.</summary>
    internal static IReadOnlyList<int> PanelArtsForSelfTest(this AreaMessageLogView self) => self.Visible && self._clear.Visible ? [.. self._panelArtNumbers] : [];

    internal static int? IconForSelfTest(this AreaMessageLogView self) => self._icon.Visible && self._icon.Texture is not null ? self._iconNumber : null;

    internal static string PaneNameForSelfTest(this AreaMessageLogView self) => self.Visible && self._paneShown ? self._paneText : "";

    internal static bool IconShownForSelfTest(this AreaMessageLogView self) => self._icon.Visible && self._icon.Texture is not null;

    internal static bool BackgroundShownForSelfTest(this AreaMessageLogView self) => self._background.Visible && self._background.Texture is not null;

    /// <summary>ARC-UI-1200: the message mode's background texture while it shows (the native window-art smoke).</summary>
    internal static Texture2D? BackgroundForSelfTest(this AreaMessageLogView self) => self._background.Visible ? self._background.Texture : null;

    internal static Vector2 OlderCentreForSelfTest(this AreaMessageLogView self) => self._older.GetGlobalRect().GetCenter();

    internal static Vector2 NewerCentreForSelfTest(this AreaMessageLogView self) => self._newer.GetGlobalRect().GetCenter();
}
