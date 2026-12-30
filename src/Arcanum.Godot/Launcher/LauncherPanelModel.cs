using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Launcher;
using Godot;

namespace Arcanum.TerrainViewer;

// What the screen knows, in the form the model of the pages is made from, and the question before an installation is stopped, which has its words from there. (ARC-UI-6743)
public partial class LauncherPanel
{
    internal LauncherQuestionBox _question = null!;
    private LauncherScreen? _launcherScreen;

    /// <summary>The device in hand: the pad while its signs are shown, else what made the last press.</summary>
    private LauncherHand Hand => Pad() is not null ? LauncherHand.Pad : _pressedWith is { } hand && hand != LauncherHand.Pad ? hand : LauncherHand.Mouse;

    /// <summary>Everything the pages are made from, as it is now; null before the screen was shown.</summary>
    internal LauncherState? State => _launcherScreen is not { } screen ? null : new(screen, AreaGameSettings.Defaults with
    {
        HdInterface = _hd.Hd, HdPackSource = _hd.Pack, WorldZoomStep = _hd.WorldZoom, HdScreen = _hd.Screen, HdEffects = _hd.Effects ?? HdEffects.Defaults,
    })
    {
        Hand = Hand, Pad = Pad() ?? Arcanum.Input.GlyphFamily.Xbox, Monitors = _monitors, Window = ViewerFullscreen.Line(screen.Settings.Display, OS.GetName()), WorldZoomCap = _hd.WorldZoomCap,
        HdReads = _hd.Reads, HdProblem = _hd.Problem, Archive = _hdArchiveScreen, Update = _update, Build = ViewerBuild.Current, Fonts = _fonts.Choices, Folders = _folderPage.List,
        ThreadIgnored = RenderThreadRestart.Ignored(OperatingSystem.IsMacOS(), RenderingServer.GetCurrentRenderingDriverName()),
    };

    /// <summary>Asks before the work under way is stopped; the box goes by itself when the work ends or comes to the part that is not cut off.</summary>
    /// <param name="kind">Null for whatever holds the whole screen: the unpacking, the copy or the game data.</param>
    internal void AskStop(LauncherWorkKind? kind, Action stop)
    {
        if (Running() is not { CanStop: true } work) return;
        _question.Ask(work.Question, stop, () => Running() is { CanStop: true } now && now.Kind == work.Kind);

        LauncherWork? Running() => _launcherScreen is not { } screen ? null
            : LauncherWork.UnderWay(screen, _hdArchiveScreen, _update).FirstOrDefault(work => kind is null ? screen.Busy : work.Kind == kind);
    }
}
