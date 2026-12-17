using Arcanum.Presentation.Hud;
using Arcanum.Presentation;
using Arcanum.Scripting.Dialog;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaConversationPanel"/>; kept out of the player's game.</summary>
internal static class AreaConversationPanelProbes
{
    /// <summary>ARC-UI-2023: which diagnostic parts draw now (a label or an art paragraph is visible): header, outcome, effects, hint, Leave.</summary>
    internal static (bool Header, bool Outcome, bool Effects, bool Hint, bool Leave) ChromeShownForSelfTest(this AreaConversationPanel self) =>
        (self._header.Visible || self._headerArt.Visible, self._outcome.Visible || self._outcomeArt.Visible, self._effects.Visible || self._effectsArt.Visible, self._hint.Visible || self._hintArt.Visible, self._leave.Visible);

    internal static IReadOnlyList<Button> ButtonsForSelfTest(this AreaConversationPanel self) => self._buttons;

    /// <summary>The conversation's current NPC line (held, not drawn here: it is a bubble over the NPC).</summary>
    internal static string NpcLineForSelfTest(this AreaConversationPanel self) => self._conversation?.NpcLine?.Text ?? string.Empty;

    internal static string OutcomeForSelfTest(this AreaConversationPanel self) => self._outcome.Text;

    /// <summary>ARC-UI-2025: the reply stack's width (the band's) and whether row i draws lit now.</summary>
    internal static int BandWidthForSelfTest(this AreaConversationPanel self) => (int)self._band.Size.X;

    /// <summary>ARC-UI-2022: the band's place in the view ((left, top, width, height)), whether it is shown and the shade's blend mode name.</summary>
    internal static (int X, int Y, int W, int H) BandRectForSelfTest(this AreaConversationPanel self) => ((int)self._band.Position.X, (int)self._band.Position.Y, (int)self._band.Size.X, (int)self._band.Size.Y);

    /// <summary>ARC-UI-2022: whether the framed diagnostic panel draws (with the chrome hidden it holds nothing and does not).</summary>
    internal static bool PanelShownForSelfTest(this AreaConversationPanel self) => self._panel.Visible;

    internal static bool BandShownForSelfTest(this AreaConversationPanel self) => self._band.Visible && self._originalRows && self.IsOpen;

    /// <summary>ARC-UI-2022: whether the reply stack lives in the band (Original) rather than in the panel.</summary>
    internal static bool StackInBandForSelfTest(this AreaConversationPanel self) => self._options.GetParent() == self._band;

    internal static string BandShadeForSelfTest(this AreaConversationPanel self) => $"{self._bandShade.Color.R8},{self._bandShade.Color.G8},{self._bandShade.Color.B8}|{(self._bandShade.Material as CanvasItemMaterial)?.BlendMode}";

    /// <summary>ARC-UI-2022: the text colour of reply row i (the main paragraph's, or the button's font colour without the original's fonts).</summary>
    internal static (byte R, byte G, byte B)? RowColourForSelfTest(this AreaConversationPanel self, int row) => row < 0 || row >= self._buttons.Count ? null
        : self._buttons[row].GetNodeOrNull<AreaArtParagraph>(AreaConversationPanel.ArtName) is { } art ? art.Colour
        : ((byte)(self._buttons[row].GetThemeColor("font_color").R8), (byte)self._buttons[row].GetThemeColor("font_color").G8, (byte)self._buttons[row].GetThemeColor("font_color").B8);

    /// <summary>ARC-UI-2022: whether row i has its drop shadow paragraph, and where (relative to the row).</summary>
    internal static Vector2? RowShadowForSelfTest(this AreaConversationPanel self, int row) => row < 0 || row >= self._buttons.Count ? null : self._buttons[row].GetNodeOrNull<AreaArtParagraph>(AreaConversationPanel.ShadowName)?.Position;

    internal static bool RowLitForSelfTest(this AreaConversationPanel self, int row) => self._hover is { } hover && hover.IsLit(row);

    /// <summary>ARC-UI-2025: an event as the reply stack receives it (point relative to the band's top-left); true when the band took it.</summary>
    internal static bool BandInputForSelfTest(this AreaConversationPanel self, InputEvent input) => self.HandleBandInput(input);

    /// <summary>ARC-UI-2083: the width of the first line a band row would draw for <paramref name="text"/> broken at <paramref name="wrap"/>, in the original's fonts (0 without them).</summary>
    internal static int FirstLineWidthForSelfTest(this AreaConversationPanel self, string text, int wrap)
    {
        if (self._fonts is null) return 0;
        var lines = AreaPremadeBrowserArtLayout.Wrap(self._fonts.Text.Font, text, wrap);
        return lines.Count == 0 || lines[0].Count == 0 ? 0 : lines[0][^1].Glyph.Right(lines[0][^1].X);
    }

    /// <summary>
    /// ARC-UI-2083: lays the texts out as a new reply set of the band (the box back at its 400 px first, the rows widening it as the original's row drawer does) and
    /// returns the band's rectangle (the band's rows are used for the probe whatever the setting is); null without the original's fonts or an open panel.
    /// <see cref="RestoreRepliesForSelfTest"/> puts the setting and the conversation's own set back.
    /// </summary>
    internal static (int X, int Y, int W, int H)? ShowReplySetForSelfTest(this AreaConversationPanel self, IReadOnlyList<string> texts)
    {
        if (self._fonts is null || !self.IsOpen) return null;
        self._probedRows ??= self._originalRows;
        self._originalRows = true;
        self._bandWidth = DialogReplyBand.MinWidth;
        foreach (var button in self._buttons) { self._options.RemoveChild(button); button.QueueFree(); }
        self._buttons.Clear();
        self.ApplyRowGeometry();
        for (var row = 0; row < texts.Count; row++) self.AddReplyRow($"Probe{row}", texts[row], false, () => { });
        self._artDirty = true;
        self.ResizePanel();
        return self.BandRectForSelfTest();
    }

    /// <summary>ARC-UI-2083: draws the conversation's own reply set again after <see cref="ShowReplySetForSelfTest"/>.</summary>
    internal static void RestoreRepliesForSelfTest(this AreaConversationPanel self)
    {
        if (self._probedRows is { } rows) { self._originalRows = rows; self._probedRows = null; }
        self.Render(self._message);
    }

    /// <summary>Whether the original's font art draws the panel's texts (false: the viewer's font).</summary>
    internal static bool ArtFontsForSelfTest(this AreaConversationPanel self) => self._fonts is not null;

    /// <summary>The text a reply button shows, in either font.</summary>
    internal static string ReplyTextForSelfTest(Button button) => button.HasMeta(AreaConversationPanel.ReplyTextMeta) ? button.GetMeta(AreaConversationPanel.ReplyTextMeta).AsString() : button.Text;

    /// <summary>The panel's art-font paragraphs: (name, text, lines drawn, wrap width, visible).</summary>
    internal static IReadOnlyList<(string Name, string Text, int Lines, int Wrap, bool Visible)> ArtTextsForSelfTest(this AreaConversationPanel self)
    {
        var found = new List<(string, string, int, int, bool)>();
        foreach (var (name, art) in new[] { ("header", self._headerArt), ("outcome", self._outcomeArt), ("effects", self._effectsArt), ("hint", self._hintArt), ("leave", self._leaveArt) })
            found.Add((name, art.Text, art.LineCount, art.WrapWidth, art.Visible));
        foreach (var button in self._buttons)
            if (button.GetNodeOrNull<AreaArtParagraph>(AreaConversationPanel.ArtName) is { } reply) found.Add((button.Name, reply.Text, reply.LineCount, reply.WrapWidth, reply.Visible));
        return found;
    }
}
