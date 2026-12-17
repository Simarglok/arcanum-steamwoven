using Arcanum.Presentation.Steamwoven;
using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaMainMenuPanel"/>; kept out of the player's game.</summary>
internal static class AreaMainMenuPanelProbes
{
    /// <summary>ARC-DEV-334: the window position of the quit box's Yes (true) or No button's centre, or null.</summary>
    internal static Vector2? QuitButtonCentreForSelfTest(this AreaMainMenuPanel self, bool yes) => self.QuitInArt ? self._dialog.ButtonCentreForSelfTest(yes) : null;

    internal static Vector2? ButtonCentreForSelfTest(this AreaMainMenuPanel self, int index) => self.ArtMode ? self._art.ButtonCentreForSelfTest(index) :
        self._buttons.Visible && self._buttons.GetChildren().OfType<Button>().ElementAtOrDefault(index) is { } button ? button.GetGlobalRect().GetCenter() : null;

    internal static IReadOnlyList<string> ButtonsForSelfTest(this AreaMainMenuPanel self) => self.ArtMode ? self._art.LabelsForSelfTest() : self._buttons.Visible ? self._buttons.GetChildren().OfType<Button>().Select(button => button.Text).ToArray() : [];

    internal static string HeroForSelfTest(this AreaMainMenuPanel self) => self._browser.Visible ? self._hero.Text : "";

    internal static string NoteForSelfTest(this AreaMainMenuPanel self) => self._note.Text;

    internal static string NoticeForSelfTest(this AreaMainMenuPanel self) => self._notice.Text;

    internal static string HeaderForSelfTest(this AreaMainMenuPanel self) => self._header.Text;

    /// <summary>The diagnostic window is shown (ARC-UI-066: the browser's, when its art is not drawn).</summary>
    internal static bool PanelVisibleForSelfTest(this AreaMainMenuPanel self) => self.Visible && self._panel.Visible;

    internal static string ArtNoteForSelfTest(this AreaMainMenuPanel self) => self._artNote.Text;

    /// <summary>ARC-UI-013: the options window's controls as "label: value" (ARC-UI-061: the art's when it draws them).</summary>
    internal static IReadOnlyList<string> ControlsForSelfTest(this AreaMainMenuPanel self) => self._optionsArt ? self._art.ControlsForSelfTest() : self._controls.Visible
        ? self._controls.GetChildren().OfType<HBoxContainer>().Select(row => row.GetChildren().OfType<Label>().ToArray()).Select(labels => $"{labels[0].Text}: {labels[1].Text}").ToArray() : [];

    /// <summary>ARC-UI-030: the new-character window's rows as "label: value", then the background text.</summary>
    internal static IReadOnlyList<string> CreationForSelfTest(this AreaMainMenuPanel self) => self._creation.Visible
        ? [.. self._creation.GetChildren().OfType<HBoxContainer>().Where(row => row.Name.ToString().StartsWith("Creation", StringComparison.Ordinal))
            .Select(row => row.GetChildren().OfType<Label>().ToArray())
            .Select(labels => $"{labels[0].Text}: {(labels.Length > 1 ? labels[1].Text : self.NameFieldText)}"), self._creationText.Text] : [];

    /// <summary>ARC-UI-036: the opening shop's kit text (empty outside the shop).</summary>
    internal static string ShopForSelfTest(this AreaMainMenuPanel self) => self._shop.Visible ? self._shopText.Text : "";

    /// <summary>ARC-UI-2891: for the self-test: the black around the plate and whether it shows.</summary>
    internal static (SteamwovenColumnSidesView Sides, bool Shown) ColumnSidesForSelfTest(this AreaMainMenuPanel self) => (self._sides, self._sides.Visible);
}
