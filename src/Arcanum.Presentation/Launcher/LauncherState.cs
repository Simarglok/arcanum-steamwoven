using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Arcanum.Session.Launcher;

namespace Arcanum.Presentation.Launcher;

/// <summary>A place of the interface with the fonts it can be drawn in; the first is the general text. A fonts page that was never open knows no fonts yet.</summary>
/// <param name="Missing">The font that is wanted for the place and is not here, so that the chosen one of the list stands in for it; empty when it is.</param>
public sealed record LauncherFontChoice(string Name, IReadOnlyList<string> Offered, int Chosen, string Missing = "");

/// <summary>Everything the pages are made from, as the host knows it now. It is asked anew for every drawing.</summary>
/// <param name="Game">The settings of the game: HD and what belongs to it.</param>
public sealed record LauncherState(LauncherScreen Screen, AreaGameSettings Game)
{
    public LauncherHand Hand { get; init; } = LauncherHand.Mouse;
    /// <summary>The signs of the pad in hand.</summary>
    public GlyphFamily Pad { get; init; } = GlyphFamily.Xbox;
    /// <summary>Empty with one monitor: there is nothing to choose then.</summary>
    public LauncherMonitorList Monitors { get; init; } = LauncherMonitorList.Empty;
    /// <summary>The place of the window's mode in its line (<see cref="ViewerFullscreen.Line"/>).</summary>
    public int Window { get; init; }
    /// <summary>The largest world zoom this window offers.</summary>
    public int WorldZoomCap { get; init; } = SteamwovenWorldZoom.MaxStep;
    /// <summary>What the next start reads for the HD.</summary>
    public string HdReads { get; init; } = "";
    /// <summary>Why a choice of HD was not taken or not stored; empty when it was.</summary>
    public string HdProblem { get; init; } = "";
    /// <summary>Null for a run that installs no HD.</summary>
    public LauncherHdArchiveScreen? Archive { get; init; }
    /// <summary>Null for a run that looks for no build.</summary>
    public LauncherUpdateScreen? Update { get; init; }
    public ViewerBuildInfo Build { get; init; } = ViewerBuildInfo.Source;
    /// <summary>Why the separate drawing thread is not used on this system (<see cref="RenderThreadRestart.Refusal"/>); null where it is.</summary>
    public string? ThreadRefusal { get; init; }
    /// <summary>The device tells whether it is in dark mode (<see cref="PadThemeMode.Tells"/>).</summary>
    public bool DeviceTells { get; init; } = true;
    /// <summary>The launcher has no kit of parts, so it is drawn plainly whatever the theme.</summary>
    public bool Plain { get; init; }
    public IReadOnlyList<LauncherFontChoice> Fonts { get; init; } = [];
    /// <summary>The launcher's own list of folders while it is open.</summary>
    public LauncherFolderList? Folders { get; init; }

    /// <summary>SteamOS or another Linux: the game is installed there by Steam itself, by Heroic or Lutris, so the steps with Steam's console are not offered. (ARC-DEV-7040)</summary>
    public bool Linux { get; init; }

    internal bool WithKeys => Hand is LauncherHand.Keys or LauncherHand.Mouse;
}
