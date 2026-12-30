namespace Arcanum.Input;

/// <summary>The Options line "Controls": what a pad in hand plays with, the gamepad interface or the original's windows. The mouse and keyboard always have
/// the original's and are no value here (KM-01).</summary>
public enum ControlChoice { Gamepad, Original }

/// <summary>Which button glyph family prompts show; <see cref="Auto"/> follows the connected pad (§0.3).</summary>
public enum PromptStyle { Auto, Xbox, PlayStation, Nintendo, SteamDeck }

/// <summary>The player's settings of the pad. A run-time switch replaces the record; nothing in it needs a restart. Storage belongs to the host: the viewer
/// saves it as the game option lines (<c>AreaGameOptions</c>).</summary>
public sealed record ControlSchemeSettings(ControlChoice Choice = ControlChoice.Gamepad, PromptStyle Prompts = PromptStyle.Auto)
{
    public static ControlSchemeSettings Default => new();

    /// <summary>The pause, hold and stick switches.</summary>
    public PadPreferences Preferences { get; init; } = PadPreferences.Default;

    /// <summary>Whether <paramref name="device"/> plays with the gamepad interface: only a pad does.</summary>
    public bool PlaysWith(ActiveDevice device) => device == ActiveDevice.Pad && Choice == ControlChoice.Gamepad;

    /// <summary>A copy with every field inside its enum range.</summary>
    public ControlSchemeSettings Validated() => this with
    {
        Choice = Enum.IsDefined(Choice) ? Choice : ControlChoice.Gamepad,
        Prompts = Enum.IsDefined(Prompts) ? Prompts : PromptStyle.Auto,
        Preferences = Preferences.Validated()
    };
}
