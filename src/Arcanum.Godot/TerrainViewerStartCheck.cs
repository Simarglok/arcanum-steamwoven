using Godot;

namespace Arcanum.TerrainViewer;

public partial class TerrainViewerApp
{
    /// <summary>ARC-DEV-4710: the start check of the exported game, launcher part: the start without inputs opened the launcher with a
    /// game folder found, and Play starts the game. The main-menu part runs after the start map's load.</summary>
    private async Task RunStartCheckLauncherAsync()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (_launcher is not { CanPlay: true, Folder: not null } || _launcherPanel is not { IsOpen: true, PlayEnabledForSelfTest: true } panel)
        {
            FailStartCheck("launcher", "no game folder to play");
            return;
        }
        _prepareTask = null;
        panel.PlayForSelfTest();
        if (_prepareTask is { } preparing) await preparing;
        if (panel.IsOpen || _arguments?.GameRoot is null)
        {
            FailStartCheck("launcher", "Play did not start the game");
            return;
        }
        GD.Print("ARC-DEV-4710 start check launcher PASS");
    }

    /// <summary>The main menu is open with the game's own texts over the loaded start map, and a frame is drawn; then the game quits.</summary>
    private async Task RunStartCheckMenuAsync()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        if (!MainMenuOpen || _mainMenu?.Texts is not { FromGame: true })
        {
            FailStartCheck("main menu", "the menu is not open with the game's texts");
            return;
        }
        GD.Print("ARC-DEV-4710 start check main menu PASS");
        GetTree().Quit(0);
    }

    private void FailStartCheck(string part, string why)
    {
        GD.PrintErr($"ARC-DEV-4710 start check {part} FAILED: {why}");
        GetTree().Quit(1);
    }
}
