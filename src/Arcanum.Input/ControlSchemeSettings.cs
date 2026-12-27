namespace Arcanum.Input;

/// <summary>ARC-GPAD-1373, concept §0.1: the controller scheme a pad drives. The original mouse and keyboard are always active
/// and are not a value here (KM-01), so no setting can switch them off.</summary>
public enum PadScheme { Off, Direct, Pointer }

/// <summary>Touch scheme: <see cref="TouchPad"/> is scheme C (touch for the world and windows, pad for walking and hotkeys).</summary>
public enum TouchScheme { Off, TouchPad }

/// <summary>ARC-GPAD-1463: the one Options line "Controls": the original alone, or one of the three experimental schemes. The original mouse and
/// keyboard stay live in every value. <see cref="TouchPad"/> is scheme C, which uses the pad itself for walking and hotkeys, so it is chosen
/// instead of a pad scheme, not beside one.</summary>
public enum ControlChoice { Original, Direct, Pointer, TouchPad }

/// <summary>Which button glyph family prompts show; <see cref="Auto"/> follows the connected pad (§0.3).</summary>
public enum PromptStyle { Auto, Xbox, PlayStation, Nintendo, SteamDeck }

/// <summary>User-level choice of experimental schemes (concept §0.1). Defaults are Off: the test script chooses a scheme.
/// A run-time switch replaces the record; nothing in it needs a restart. Storage belongs to the host: the viewer saves
/// it as the game option lines (<c>AreaGameOptions</c>).</summary>
public sealed record ControlSchemeSettings(int Version = 1, PadScheme Pad = PadScheme.Off, TouchScheme Touch = TouchScheme.Off,
    PromptStyle Prompts = PromptStyle.Auto)
{
    public const int CurrentVersion = 1;
    public static ControlSchemeSettings Default => new();

    /// <summary>The pause, hold and stick switches of whichever scheme is chosen.</summary>
    public PadPreferences Preferences { get; init; } = PadPreferences.Default;

    /// <summary>Whether <paramref name="device"/> plays by a chosen scheme: a pad by scheme A, B or C, the touch screen by C. The mouse and keyboard never do.</summary>
    public bool PlaysWith(ActiveDevice device) => device switch
    {
        ActiveDevice.Pad => Choice != ControlChoice.Original,
        ActiveDevice.Touch => Touch == TouchScheme.TouchPad,
        _ => false
    };

    /// <summary>The one Options line's value: a touch scheme wins (a settings file with both on reads as scheme C), else the pad scheme.</summary>
    public ControlChoice Choice => Touch == TouchScheme.TouchPad ? ControlChoice.TouchPad : Pad switch
    {
        PadScheme.Direct => ControlChoice.Direct,
        PadScheme.Pointer => ControlChoice.Pointer,
        _ => ControlChoice.Original
    };

    /// <summary>The settings for a choice of the line; the prompt style is not part of it and stays.</summary>
    public ControlSchemeSettings WithChoice(ControlChoice choice) => choice switch
    {
        ControlChoice.Direct => this with { Pad = PadScheme.Direct, Touch = TouchScheme.Off },
        ControlChoice.Pointer => this with { Pad = PadScheme.Pointer, Touch = TouchScheme.Off },
        ControlChoice.TouchPad => this with { Pad = PadScheme.Off, Touch = TouchScheme.TouchPad },
        _ => this with { Pad = PadScheme.Off, Touch = TouchScheme.Off }
    };

    /// <summary>The original mouse and keyboard stay live whatever else is chosen.</summary>
    public bool OriginalActive => true;

    /// <summary>A copy with every field inside its enum range; a foreign version gives the defaults.</summary>
    public ControlSchemeSettings Validated() => Version != CurrentVersion ? Default : this with
    {
        Pad = Enum.IsDefined(Pad) ? Pad : PadScheme.Off,
        Touch = Enum.IsDefined(Touch) ? Touch : TouchScheme.Off,
        Prompts = Enum.IsDefined(Prompts) ? Prompts : PromptStyle.Auto,
        Preferences = Preferences.Validated()
    };
}
