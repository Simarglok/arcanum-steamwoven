using Arcanum.Presentation.Movies;
using Arcanum.World;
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
        if (await PackagedMovieProblemAsync() is { } problem)
        {
            FailStartCheck("movie", problem);
            return;
        }
        GetTree().Quit(0);
    }

    /// <summary>ARC-DEV-5788: in a package that carries FFmpeg, the game finds that program before any other, and it opens the installed start-up
    /// movie (movie 8) with its sound and gives its first frame. Nothing is shown. Null: it did, or this build carries no program (then
    /// no PASS line is printed, which tools/local_dev/package.py asks for).</summary>
    private async Task<string?> PackagedMovieProblemAsync()
    {
        if (FfmpegLocator.PackageFolder(System.Environment.ProcessPath) is not { } folder || !Directory.Exists(folder)) return null;
        if (FfmpegLocator.Find() is not { } tools || System.IO.Path.GetDirectoryName(tools.Ffmpeg) != folder) return "the game does not use the package's FFmpeg";
        var cache = Directory.CreateTempSubdirectory("arc-start-movie-").FullName;
        try
        {
            if (MovieTable() is not { Loaded: true } table || _soundContent?.Stack is not { } stack
                || table.Path(stack, AreaMovieTable.StartupMovie, cache) is not { } path) return "the installed game has no movie 8";
            var opened = new FfmpegMovieSource(tools).Open(path, 0);
            if (!opened.Opened) return $"movie 8 did not open ({opened.Status}: {opened.Detail})";
            using var stream = opened.Stream!;
            if (stream.Audio is null) return "movie 8 gave no sound";
            var frame = new byte[stream.Info.FrameBytes];
            var end = DateTime.UtcNow.AddSeconds(20);
            MovieFramePoll poll;
            while ((poll = stream.PollFrame(frame)) == MovieFramePoll.NotYet && DateTime.UtcNow < end) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (poll != MovieFramePoll.Frame) return $"movie 8 gave no frame ({poll})";
            GD.Print($"ARC-DEV-5788 start check movie PASS program=package frame={stream.Info.Width}x{stream.Info.Height}");
            return null;
        }
        finally { try { Directory.Delete(cache, recursive: true); } catch (IOException) { } }
    }

    private void FailStartCheck(string part, string why)
    {
        GD.PrintErr($"ARC-DEV-4710 start check {part} FAILED: {why}");
        GetTree().Quit(1);
    }
}
