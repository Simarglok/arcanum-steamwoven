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

        public void Add(Image image)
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
            var kind = black == across * down ? "black" : grey > across * down / 20 ? "GREY" : middle is { R8: < 8, G8: < 8, B8: > 190 } ? "movie" : middle is { R8: < 8, G8: > 150, B8: < 8 } ? "picture" : "menu";
            var now = Time.GetTicksMsec();
            if (kind == "menu") Others.Add((samples, now));
            if (Runs.Count > 0 && Runs[^1].Kind == kind) Runs[^1] = Runs[^1] with { Frames = Runs[^1].Frames + 1 };
            else Runs.Add((kind, 1, now));
        }

        public override string ToString() => string.Join(" ", Runs.Select(run => $"{run.Kind}x{run.Frames}@{run.At}"));
    }

    private StartScreenRecord? _startScreenRecord;
    private bool _startScreenArmed;
    private Callable _startScreenDraw;

    /// <summary>The stage "start-screen" begins before the start: its movies and its picture stand in for the game's, and from the first frame on every drawn frame is looked at.</summary>
    private void ArmStartScreenStage()
    {
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_MAP_SMOKE_ONLY")?.Split(',', StringSplitOptions.TrimEntries).Contains("start-screen") != true) return;
        _startScreenArmed = true;
        _moviesForSelfTest = true;
        if (System.Environment.GetEnvironmentVariable("ARC_START_SCREEN_REAL") != "1")
        {
            _movieSourceForSelfTest = new StartScreenMovie(path => path == "8" ? 1500 : 0);
            _movieTableForSelfTest = AreaMovieTable.From(_ => "00000.bik", "synthetic table");
            _moviePathForSelfTest = (number, path) => path ?? number.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var green = SyntheticStartupBitmap(800, 400);
            _startupPictureForSelfTest = new StartupPictureCheck(["art/splash/a.bmp"], _ => green, 0);
        }
        _startScreenDraw = Callable.From(() =>
        {
            if (_startScreenRecord is not { } record) return;
            using var image = GetViewport().GetTexture().GetImage();
            record.Add(image);
        });
        _startScreenRecord = new();
        RenderingServer.Singleton.Connect(RenderingServer.SignalName.FramePostDraw, _startScreenDraw);
    }

    private async Task RunStartScreenStageAsync()
    {
        static void Require(bool value, string why) { if (value) return; GD.Print("start-screen smoke FAIL " + why); throw new InvalidOperationException("START_SCREEN_SMOKE_FAILED: " + why); }
        for (var i = 0; i < 10; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); // frames: the menu has settled
        var record = _startScreenRecord!;
        GD.Print("start-screen frames " + record);
        Require(record.Runs.All(run => run.Kind != "GREY"), "a grey frame was seen: " + record);
        GD.Print("native-smoke start-screen PASS");
    }
}
