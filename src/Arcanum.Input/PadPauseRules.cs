namespace Arcanum.Input;

/// <summary>What is open that the player of a pad has to look at (concept §0.6).</summary>
[Flags]
public enum PadPauseSurface { None = 0, Radial = 1, TargetPick = 2, Window = 4 }

/// <summary>When a pad scheme stops real time. The host adds the answer to its one pause; nothing here moves a clock.</summary>
public static class PadPauseRules
{
    /// <summary>True while a surface is open, the scheme's own device is in hand and the player left the setting on. The mouse and keyboard never pause (the
    /// original's rule), and a turn-based round already waits for the player.</summary>
    public static bool Holds(ControlSchemeSettings settings, ActiveDevice device, PadPauseSurface open, bool inRound)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return open != PadPauseSurface.None && !inRound && settings.Preferences.PauseRealTime && settings.PlaysWith(device);
    }
}
