using Arcanum.Presentation.Movies;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>A start-up movie of one blue picture, half a second long; opening it takes <paramref name="openMs"/> on the calling thread, as the decoder programs do on a slow machine.</summary>
    private sealed class StartScreenMovie(Func<string, int> openMs) : IMovieSource
    {
        public MovieOpenResult Open(string path, int track) { Thread.Sleep(openMs(path)); return new(MovieOpenStatus.Opened, new Stream(), "blue"); }

        private sealed class Stream : IMovieStream
        {
            private int _left = 8;
            public MovieInfo Info { get; } = new(64, 48, 15, 8, 0);
            public byte[]? Audio => null;
            public MovieFramePoll PollFrame(byte[] destination)
            {
                if (_left-- <= 0) return MovieFramePoll.End;
                for (var i = 0; i < destination.Length; i += 4) (destination[i], destination[i + 1], destination[i + 2], destination[i + 3]) = (0, 0, 200, 255);
                return MovieFramePoll.Frame;
            }
            public void Dispose() { }
        }
    }

    /// <summary>What every drawn frame showed: the kinds in a row with their number, and the samples of each frame that was none of the known pictures.</summary>
    private sealed class StartScreenRecord
    {
        public readonly List<(string Kind, int Frames, ulong At)> Runs = [];
        public readonly List<(byte[] Samples, ulong At)> Others = [];

        /// <param name="shown">What is on the screen where the game's own movie or picture stands there, whose colours say nothing.</param>
        public void Add(Image image, string? shown)
        {
            const int across = 32, down = 24;
            var samples = new byte[across * down * 3];
            var (black, grey) = (0, 0);
            for (var y = 0; y < down; y++)
                for (var x = 0; x < across; x++)
                {
                    var colour = image.GetPixel((x * 2 + 1) * image.GetWidth() / (across * 2), (y * 2 + 1) * image.GetHeight() / (down * 2));
                    var at = (y * across + x) * 3;
                    (samples[at], samples[at + 1], samples[at + 2]) = ((byte)colour.R8, (byte)colour.G8, (byte)colour.B8);
                    if (colour.R8 < 8 && colour.G8 < 8 && colour.B8 < 8) black++;
                    if (Math.Abs(colour.R8 - 77) < 4 && Math.Abs(colour.G8 - 77) < 4 && Math.Abs(colour.B8 - 77) < 4) grey++;
                }
            var middle = image.GetPixel(image.GetWidth() / 2, image.GetHeight() / 2);
            var kind = shown is not null ? shown : black == across * down ? "black" : grey > across * down / 20 ? "GREY" : middle is { R8: < 8, G8: < 8, B8: > 190 } ? "movie" : middle is { R8: < 8, G8: > 150, B8: < 8 } ? "picture" : "menu";
            var now = Time.GetTicksMsec();
            if (kind == "menu") Others.Add((samples, now));
            if (Runs.Count > 0 && Runs[^1].Kind == kind) Runs[^1] = Runs[^1] with { Frames = Runs[^1].Frames + 1 };
            else
            {
                Runs.Add((kind, 1, now));
                if (System.Environment.GetEnvironmentVariable("ARC_START_SCREEN_CAPTURE") is { Length: > 0 } prefix) image.SavePng($"{prefix}-{Runs.Count:00}-{kind}.png");
            }
        }

        public override string ToString() => string.Join(" ", Runs.Select(run => $"{run.Kind}x{run.Frames}@{run.At}"));
    }

    private StartScreenRecord? _startScreenRecord;
    private Callable _startScreenDraw;
    private Task? _startScreenCases;

    /// <summary>The stage "start-screen" begins before the start: blue movies and a green picture stand in for the game's, and from the first frame on every drawn frame is looked at. With
    /// ARC_START_SCREEN_REAL=1 the game's own movies and picture are shown and only the step times and the grey are of use; ARC_START_SCREEN_SKIP=1 skips each of them by a key, ARC_START_SCREEN_CAPTURE=PREFIX saves the
    /// first frame of every screen as PREFIX-NN-KIND.png.</summary>
    private void ArmStartScreenStage()
    {
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_MAP_SMOKE_ONLY")?.Split(',', StringSplitOptions.TrimEntries).Contains("start-screen") != true) return;
        _moviesForSelfTest = _smokeHoldsStartLoad = true;
        var real = System.Environment.GetEnvironmentVariable("ARC_START_SCREEN_REAL") == "1";
        if (!real) StartScreenStandIns(workMs: 3000);
        _startScreenDraw = Callable.From(() =>
        {
            if (_startScreenRecord is not { } record) return;
            using var image = GetViewport().GetTexture().GetImage();
            record.Add(image, !real ? null : _moviePlayback is { FramesShown: > 0 } ? "movie" : _pictureShowing ? "picture" : null);
        });
        _startScreenRecord = new();
        RenderingServer.Singleton.Connect(RenderingServer.SignalName.FramePostDraw, _startScreenDraw);
        _startScreenCases = RunStartScreenCasesAsync(real);
    }

    /// <summary>The stand-ins, and work on the menu's pictures for <paramref name="workMs"/> that begins with movie 8 (the movie that comes after the loading), as a slow machine would still be at.</summary>
    private void StartScreenStandIns(int workMs)
    {
        _movieSourceForSelfTest = new StartScreenMovie(path => path == "8" ? 1000 : 0);
        _movieTableForSelfTest = AreaMovieTable.From(_ => "00000.bik", "synthetic table");
        _moviePathForSelfTest = (number, path) =>
        {
            if (number == AreaMovieTable.StartupMovie) InterfaceHd.OnDirectWorker(() => Thread.Sleep(workMs), () => { });
            return path ?? number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        };
        var green = SyntheticStartupBitmap(800, 400);
        _startupPictureForSelfTest = new StartupPictureCheck(["art/splash/a.bmp"], _ => green, 0);
    }

    private static void RequireStartScreen(bool value, string why)
    {
        if (value) return;
        GD.Print("start-screen smoke FAIL " + why);
        throw new InvalidOperationException("START_SCREEN_SMOKE_FAILED: " + why);
    }

    /// <summary>The first start of the process, then the same start again over the same menu with movies skipped by a key, switched off, without a decoder, without movie 8 and without a picture.</summary>
    private async Task RunStartScreenCasesAsync(bool real)
    {
        async Task Frames(int count) { for (var i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        async Task Case(string name, string expected, bool skip, int pictureMs)
        {
            var keyed = 0;
            for (long until = 0; (!_startupMoviesDone || MovieCovering) && SmokeWaiting(ref until);)
            {
                await Frames(1);
                if (!(_pictureShowing ? keyed++ < 3 : skip && _moviePlayback is { FramesShown: > 1 })) continue;
                // A key ends a movie and never the picture.
                var picture = _pictureShowing;
                HandleMovieInput(new InputEventKey { Pressed = true, Keycode = Key.Space }); HandleMovieInput(new InputEventKey { Pressed = false, Keycode = Key.Space });
                RequireStartScreen(_pictureShowing == picture, name + ": a key ended the loading picture");
            }
            await Frames(10); // frames: the menu has settled
            var record = _startScreenRecord!;
            _startScreenRecord = null;
            GD.Print($"start-screen {name}: {record}");
            RequireStartScreen(MainMenuOpen && !MovieCovering, name + ": the main menu stands");
            if (real) { RequireStartScreen(record.Runs.All(run => run.Kind != "GREY"), $"{name}: a grey frame was seen: {record}"); return; }
            var seen = string.Join(" ", record.Runs.Where(run => run.Kind != "black").Select(run => run.Kind));
            RequireStartScreen(seen == expected, $"{name}: seen '{seen}', not '{expected}': {record}");
            var last = record.Others[^1].Samples;
            RequireStartScreen(record.Others.All(other => other.Samples.Zip(last).Count(pair => Math.Abs(pair.First - pair.Second) > 24) < last.Length / 50), $"{name}: every frame of the menu is the whole menu");
            // What the last movie left to do ran under the picture.
            if (pictureMs > 0) RequireStartScreen(record.Runs[^1].At - record.Runs[^2].At >= (ulong)pictureMs, $"{name}: the picture stood {record.Runs[^1].At - record.Runs[^2].At} ms before the menu, not {pictureMs}");
        }
        void Again(string? skipped = null)
        {
            EndMainMenu("start-screen smoke");
            (_mainMenuShown, _startupMoviesDone, _startupMoviesSkip) = (false, false, skipped);
            _startScreenRecord = new();
            RequireStartScreen(PlayStartupMovies(() => { OpenEarlyMainMenu(); return Task.CompletedTask; }), "the start runs again");
        }
        try
        {
            await Case("first start", "movie movie picture movie picture menu", System.Environment.GetEnvironmentVariable("ARC_START_SCREEN_SKIP") == "1", 1500);
            if (real) return;
            StartScreenStandIns(workMs: 2000);
            Again(); await Case("movies skipped by a key", "movie movie picture movie picture menu", true, 500);
            StartScreenStandIns(workMs: 0);
            Again(); await Case("no work left", "movie movie picture movie menu", false, 0);
            Again("smoke"); await Case("movies switched off", "picture menu", false, 0);
            _movieSourceForSelfTest = new FfmpegMovieSource(null);
            Again(); await Case("no decoder", "picture menu", false, 0);
            StartScreenStandIns(workMs: 1000);
            var path = _moviePathForSelfTest!;
            _moviePathForSelfTest = (number, name) => number == AreaMovieTable.StartupMovie ? null : path(number, name);
            Again(); await Case("no movie 8", "movie movie picture menu", false, 0);
            StartScreenStandIns(workMs: 1000);
            _startupPictureForSelfTest = new StartupPictureCheck([], _ => null, 0);
            Again(); await Case("no picture", "movie movie movie menu", false, 0);
        }
        finally
        {
            _startScreenRecord = null;
            RenderingServer.Singleton.Disconnect(RenderingServer.SignalName.FramePostDraw, _startScreenDraw);
            (_moviesForSelfTest, _movieSourceForSelfTest, _movieTableForSelfTest, _moviePathForSelfTest, _startupPictureForSelfTest, _startupMoviesSkip) = (false, null, null, null, null, null);
            // The smoke's stages run over the published start map, this one's verdict too.
            _smokeHoldsStartLoad = false;
            if (_startLoadPending) SmokeOpenNewGameWindow();
        }
    }

    private async Task RunStartScreenStageAsync()
    {
        await _startScreenCases!;
        GD.Print("native-smoke start-screen PASS");
    }
}
