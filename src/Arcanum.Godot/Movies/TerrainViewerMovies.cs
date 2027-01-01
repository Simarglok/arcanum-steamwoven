using Arcanum.Presentation;
using Arcanum.Presentation.Movies;
using Arcanum.Session;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-RENDER-1170 (owner decision 2026-11-12, docs/research/bink-movies.md): the original's movie player (0x531530) in the viewer. A movie
// is the installed Bink file of the movie table (movies\movies.mes) decoded by a separate ffmpeg program, the package's own (FfmpegMovieSource, O1, ARC-DEV-5788);
// nothing of the movie is written to disk, and without a decoder or a table nothing plays and nothing waits (the failed open of the
// original: the caller goes on). It covers the whole window, ends on any key press (every shipped movie is skippable, section 2), and the
// world stands still under it as it does under the death slides (TL25: a movie does not ping). The callers: the start-up (the Sierra and
// the Troika logo by path, 0x404810, then movie 8, 0x401000: before the first menu), the main menu's View Intro (movies 1 and 7), a new
// game's start (movies 1 and 7, the request's flags 0x45) and (ARC-SCRIPT-1241) the script action 103 fade, whose movies 2 to 6 the dialog, use, tile, sector and dying scripts hand over after
// jumping the game clock (SyncScriptFades). Movies play only in the game build (a packaged build, ARC-RENDER-1242, owner
// 2026-11-12) and in the dedicated `movies` smoke stage (the three start-up movies can be skipped there too, ARC-UI-3453); the viewer of a source run and every other automated run play none. Sound (ARC-UI-3604, SN10, SN40): the session's sound is locked for a
// movie queue as the original locks it around a movie (0x41C610, 0x41C660), the scene's and the menu's sounds stop and nothing starts
// under it; combat music keeps playing, and the pair the unlock requests starts afresh.
public partial class TerrainViewerApp
{
    private protected AreaMoviePanel? _moviePanel;
    private protected MoviePlayback? _moviePlayback;
    private protected readonly Queue<MovieItem> _movieQueue = new();
    private protected bool _startupMoviesDone;
    // ARC-UI-3604: the running queue holds a movie (not the loading picture alone), and the session whose sound it locked.
    private bool _movieLocksSound;
    private ObjectMark? _movieLockedSession;
    // ARC-UI-3453: why the start-up movies are skipped (the command line or the launcher settings), null to play them.
    private protected string? _startupMoviesSkip;

    /// <summary>One entry of a movie queue: a number of the movie table (0x40DE70), a movie by its path (0x40DEE0, the two logos) or the
    /// start-up loading picture (ARC-UI-3501).</summary>
    private protected readonly record struct MovieItem(int Number, string? VirtualPath, bool Picture = false)
    {
        public override string ToString() => Picture ? "picture" : VirtualPath ?? Number.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>The start-up sequence of the original (docs/research/bink-movies.md MV1, MV2, docs/research/startup-loading-picture.md):
    /// the two logos by path (the game only, no condition), the loading picture, then movie 8 (after the modules loaded and before the
    /// first menu; its only condition is its table row).</summary>
    private static IReadOnlyList<MovieItem> StartupMovieItems() =>
        [.. AreaMovieTable.LogoPaths().Select(path => new MovieItem(0, path)), new MovieItem(0, null, Picture: true), new MovieItem(AreaMovieTable.StartupMovie, null)];
    private protected bool _movieActive;
    // ARC-INPUT-2647: the key whose press skipped a movie; its release is taken by the movie cover too.
    private Key _movieSkipKey;
    private Action? _movieDone;
    private int _movieTrack;
    private IMovieSource? _movieSource;
    private AreaMovieTable? _movieTable;
    private string? _movieTableModule;
    private string? _movieCache;
    private protected IMovieSource? _movieSourceForSelfTest;
    private protected AreaMovieTable? _movieTableForSelfTest;
    private protected Func<int, string?, string?>? _moviePathForSelfTest;
    private protected bool _moviesForSelfTest;
    private protected string? _movieStatus;
    private protected int _moviesPlayed, _moviesSkipped, _moviesFailed;
    // ARC-SCRIPT-1241: the movies the scripts' fades asked for and the viewer has not started yet, in order (a run with two movie fades plays them one after the other).
    private protected readonly Queue<AreaScriptFade> _scriptFades = new();
    private protected int _scriptFadesPlayed;

    /// <summary>A movie covers the game: it owns the input and the world stands still under it.</summary>
    private protected bool MovieCovering => _movieActive;

    private IMovieSource MovieSource() => _movieSourceForSelfTest ?? (_movieSource ??= FfmpegMovieSource.Locate());

    /// <summary>The movie table of the shown module, read once a module (none in the self-test or without a game folder).</summary>
    private AreaMovieTable MovieTable()
    {
        if (_movieTableForSelfTest is { } synthetic) return synthetic;
        if (_arguments?.ModulePath is not { } module || SelfTestBootstrap) return AreaMovieTable.None("no game folder");
        if (_movieTable is { } cached && _movieTableModule == module) return cached;
        var table = AreaSoundCatalog() is not null && _soundContent?.Stack is { } stack ? AreaMovieTable.Load(stack)
            : AreaMovieTable.None("no content stack: " + (_soundContent?.Detail ?? "not opened"));
        GD.Print("ARC-RENDER-1170 movie table " + table.Detail);
        if (table.Loaded) { _movieTable = table; _movieTableModule = module; }
        return table;
    }

    /// <summary>Why movies cannot play (null: they can): not the game build, no decoder program, or no movie table in the shown module.</summary>
    private protected string? MovieRefusal() => AreaMovieRules.Refusal(MoviesEnabled,
        () => MovieSource() is FfmpegMovieSource { HasDecoder: false }, FfmpegLocator.EnvironmentVariable, MovieTable);

    internal const string NotGameBuildRefusal = AreaMovieRules.NotGameBuildRefusal;

    /// <summary><see cref="AreaMovieRules.Enabled"/>; the check that turns them on is the <c>movies</c> smoke stage.</summary>
    private bool MoviesEnabled => AreaMovieRules.Enabled(_moviesForSelfTest, AutomatedVisualRun, ViewerBuild.Current.IsPackage);

    /// <summary>Plays <paramref name="numbers"/> one after another on the movie screen, each ended by a key or by its last frame, then runs
    /// <paramref name="done"/>. False, and nothing started (the caller goes on at once), when movies cannot play or are off for this run.</summary>
    private protected bool PlayMovies(IReadOnlyList<int> numbers, int track, Action? done, string reason)
        => PlayMovieItems([.. numbers.Select(number => new MovieItem(number, null))], track, done, reason);

    private protected bool PlayMovieItems(IReadOnlyList<MovieItem> numbers, int track, Action? done, string reason)
    {
        if (AreaMovieRules.Refuses(_movieActive, MoviesEnabled, numbers.Any(item => !item.Picture), MovieRefusal))
        {
            if (MoviesEnabled && !_movieActive) GD.Print($"ARC-RENDER-1170 movies {string.Join(",", numbers)} not played ({reason}): {MovieRefusal()}");
            return false;
        }
        _movieQueue.Clear();
        foreach (var number in numbers) _movieQueue.Enqueue(number);
        _movieTrack = track; _movieDone = done; _movieActive = true;
        _movieStatus = $"playing {string.Join(",", numbers)} ({reason})";
        GD.Print($"ARC-RENDER-1170 movies {string.Join(",", numbers)} start ({reason})");
        // The scene's and the menu's sounds stand still for the movies; nothing starts under them (TickAudio).
        _movieLocksSound = numbers.Any(item => !item.Picture);
        _sound.SilenceForMovie(); LockMovieSound();
        (_moviePanel ??= NewMoviePanel()).Open();
        return true;
    }

    /// <summary>ARC-UI-3453: the start-up movies are not to play in this run (the first caller's source is the one named); the loading
    /// picture still shows (ARC-UI-3501).</summary>
    private protected void SkipStartupMovies(string source) => _startupMoviesSkip ??= source;

    /// <summary>The start-up sequence, once a run, before the first menu is used: the logos, the loading picture and movie 8 (the game build
    /// only); where the movies are skipped (ARC-UI-3453) or cannot play, the picture still shows. The menu opened under them is served at
    /// once when they end.</summary>
    /// <remarks>ARC-UI-3507: <paramref name="load"/> is the start-up loading; it runs once the loading picture has been presented, and the
    /// picture stays until the task it returns completes (no minimum time, no key ends it). <paramref name="prepare"/> runs just before the
    /// picture is picked (the HD pack choice). Where the picture does not show, the loading runs when the queue reaches its place. Returns
    /// false when nothing started: the caller then runs the loading itself.</remarks>
    private protected bool PlayStartupMovies(Func<Task>? load = null, Action? prepare = null)
    {
        if (_startupMoviesDone) return false;
        _startupMoviesDone = true;
        var items = StartupMovieItems();
        string? without = null;
        if (_startupMoviesSkip is { } source) without = $"ARC-UI-3453 start-up movies skipped ({source})";
        else if (MoviesEnabled && MovieRefusal() is { } refusal) without = $"ARC-UI-3501 start-up movies not played: {refusal}";
        if (without is not null)
        {
            GD.Print(without);
            items = [.. items.Where(item => item.Picture)];
        }
        _startup.Times.Step("movie table and decoder", StartupScreen());
        _startup.Begin(load, prepare);
        if (PlayMovieItems(items, 0, null, "start-up")) return true;
        _startup.End(); _startup.Times.Stop();
        return false;
    }

    /// <summary>The start-up loading, the picture over it and the step times of the start.</summary>
    private protected readonly StartupCover _startup = new();

    /// <summary>A failure of the start-up loading ends the start with its own screen.</summary>
    private void StartupLoadFailed(Exception error)
    {
        GD.PrintErr($"ARC-UI-3507 start-up loading FAILED: {error.GetType().Name}: {error.Message}");
        ShowFailure("Diagnostic mode unresolved | failure stage=StartUp code=StartFailed | terrain 0/0/0 | static census 0/admitted 0/outside-scope 0");
        if (_nativeSmoke) GetTree().Quit(1);
    }

    private StartupMenuState StartupMenu() => MainMenuOpen ? InterfaceHd.DirectPending == 0 ? StartupMenuState.Whole : StartupMenuState.Unfinished
        : _readyMode is null && _lastLoad is { IsCompleted: false } ? StartupMenuState.Loading : StartupMenuState.None;

    /// <summary>What the player sees now, for the start's step times.</summary>
    private string StartupScreen() => _pictureShowing ? "picture" : _moviePlayback is not null ? "movie" : _movieActive ? "black" : MainMenuOpen ? "menu" : "nothing";

    /// <summary>Locks the shown session's sound for the movies, once (0x41C610): scheme requests are dropped until the unlock.</summary>
    private void LockMovieSound()
    {
        if (!_movieLocksSound || _areaSession is not { } session || session.QuerySound().LockDepth > 0) return;
        if (session.LockSound(session.Version).Disposition == GameSessionDisposition.Changed) _movieLockedSession = ObjectMark.Of(session);
    }

    /// <summary>The movies ended (0x41C660). A session the scene dropped or replaced meanwhile is gone with its lock.</summary>
    private void UnlockMovieSound()
    {
        var locked = _movieLockedSession;
        (_movieLocksSound, _movieLockedSession) = (false, null);
        if (_areaSession is { } session && ReferenceEquals(locked, ObjectMark.Of(session))) session.UnlockSound(session.Version);
    }

    private AreaMoviePanel NewMoviePanel()
    {
        var panel = new AreaMoviePanel();
        AddChild(panel);
        return panel;
    }

    /// <summary>Per frame, on the frame's real time: starts the next queued movie when none plays and moves the playing one on.</summary>
    private protected void TickMovies(double milliseconds)
    {
        _startup.Times.Frame(StartupScreen());
        if (!_movieActive) return;
        // A map opened under the movies (the scene loading behind the first menu) reset the lock or brought a new session.
        LockMovieSound();
        try
        {
            // The movie's own time is real time; a frame that took long (a hiccup) drops frames, it does not stretch the movie.
            if (_pictureShowing)
            {
                if (_startup.Holds(_movieQueue.Count > 0, StartupMenu, milliseconds, StartupLoadFailed)) return;
                _startup.Times.Step("menu drawn under the picture", StartupScreen());
                // The picture itself stays on the panel until a movie's first frame takes its place or the panel closes.
                _startup.PictureShowing = false;
                GD.Print("ARC-UI-3501 start-up picture done");
            }
            if (_moviePlayback is null && !OpenNextMovie())
            {
                // Work is left after the last movie: the same picture stands again until the menu is whole.
                if (_startup.Active && _startup.Holds(false, StartupMenu, milliseconds, StartupLoadFailed)) _startup.PictureShowing = _moviePanel!.RestoreStill();
                else EndMovies();
                return;
            }
            if (_moviePlayback is not { } playback) return;
            _startup.Watch(StartupMenu);
            playback.Advance(milliseconds);
            if (playback.Running) return;
            var end = playback.End;
            if (end == MovieEnd.Skipped) _moviesSkipped++; else if (end == MovieEnd.Failed) _moviesFailed++; else _moviesPlayed++;
            GD.Print($"ARC-RENDER-1170 movie ended {end} frames={playback.FramesShown}");
            _startup.Times.Step("movie ended " + end, "movie");
            playback.Dispose(); _moviePlayback = null;
            // Black, not the last frame, while the next movie opens or the picture is read.
            if (_movieQueue.Count > 0) _moviePanel!.Blacken();
        }
        catch (Exception error)
        {
            // A movie must never lock the game: whatever went wrong, the screen closes and the caller goes on.
            GD.Print($"ARC-RENDER-1170 movie failed: {error.GetType().Name} {error.Message}");
            _moviesFailed++;
            EndMovies();
        }
    }

    /// <summary>Opens the next movie of the queue that opens; a movie that does not (no number, no file, no decode) is passed over, as the
    /// original's failed open returns to its caller. False when the queue is empty.</summary>
    private bool OpenNextMovie()
    {
        while (_movieQueue.Count > 0)
        {
            var item = _movieQueue.Dequeue();
            if (item.Picture)
            {
                _startup.Prepare();
                _startup.Times.Step("HD pack and look", StartupScreen());
                if (ShowStartupPicture()) { _startup.Times.Step("loading picture read", "black"); return true; }
                // No picture to show: the loading runs now, still before movie 8.
                _startup.Load(StartupLoadFailed);
                continue;
            }
            var number = item.ToString();
            var cache = _movieCache ??= System.IO.Path.Combine(System.IO.Path.GetTempPath(), "arcanum-steamwoven-movies-" + System.Environment.UserName);
            // A movie by path (the logos) does not need the table, only the content stack; a movie by number needs the table (0x40DE70).
            var path = _moviePathForSelfTest?.Invoke(item.Number, item.VirtualPath) ?? (item.VirtualPath is { } virtualPath
                ? (_soundContent?.Stack is { } logoStack ? AreaMovieTable.PathOf(logoStack, virtualPath, cache) : null)
                : MovieTable() is { } table && _soundContent?.Stack is { } stack ? table.Path(stack, item.Number, cache) : null);
            if (path is null) { _moviesFailed++; GD.Print($"ARC-RENDER-1170 movie {number}: no file, nothing plays"); continue; }
            var opened = MovieSource().Open(path, _movieTrack);
            if (!opened.Opened) { _moviesFailed++; GD.Print($"ARC-RENDER-1170 movie {number}: not opened ({opened.Status}: {opened.Detail})"); continue; }
            _moviePlayback = new MoviePlayback(opened.Stream!, _moviePanel!);
            var info = _moviePlayback.Info;
            _startup.Times.Step($"movie {number} opened", _moviePanel!.Shown is null ? "black" : "picture");
            GD.Print($"ARC-RENDER-1170 movie {number} opened {info.Width}x{info.Height} {info.FramesPerSecond:0.##} fps frames={info.FrameCount} audioTracks={info.AudioTracks} track={_movieTrack}");
            return true;
        }
        return false;
    }

    private void EndMovies()
    {
        // A queue that ended before the picture's turn (a movie failed, a check stopped it) still owes the start its loading, unless the game closes.
        if (_startup.Active && !_exiting) { _startup.Prepare(); _startup.Load(StartupLoadFailed); }
        _movieActive = false;
        _startup.End();
        _moviePlayback?.Dispose(); _moviePlayback = null;
        _movieQueue.Clear();
        _moviePanel?.Close();
        _movieStatus = null;
        // Before the continuation: it may open a map or start a game, whose sound requests must be heard.
        UnlockMovieSound();
        var done = _movieDone; _movieDone = null;
        GD.Print($"ARC-RENDER-1170 movies done played={_moviesPlayed} skipped={_moviesSkipped} failed={_moviesFailed}");
        done?.Invoke();
        // The menu's song stopped for the movies; it plays again when the main menu still stands (a started game ended the menu).
        if (_mainMenu is { Root: AreaMenuWindow.Main }) StartMenuMusic();
        _startup.Times.Shown(MainMenuOpen ? "menu shown" : "ended without a menu", StartupScreen());
    }

    /// <summary>
    /// ARC-SCRIPT-1241: the movies of the script fades (action 103) the dialog host and the use host collected, started one at a time: the clock jump was applied with the run's effects, the movie
    /// plays now (the original plays it inside the action and the run goes on after it; here the run has finished and the movie covers the game until it ends or a key skips it). A movie
    /// that cannot play (no decoder, no table, an automated run) is dropped at once, as the original's failed open returns to its caller.
    /// </summary>
    private protected void SyncScriptFades()
    {
        if (_readyMode != TerrainViewerMode.Area) { _scriptFades.Clear(); _endGameAsked = false; return; }
        if (AreaScriptFades.Take(_conversationHost?.Scripts, _useScriptHost?.Host, _scriptFades)) _endGameAsked = true;
        while (!_movieActive && _scriptFades.Count > 0)
        {
            var fade = _scriptFades.Dequeue();
            if (PlayMovies([fade.Movie], fade.Track, null, "script fade")) { _scriptFadesPlayed++; break; }
        }
        // ARC-RENDER-1171 (SS4, SS5): a script's end game comes after the movies of its run (the original plays them inside the script, the event 50 ms after it) and waits for any other show.
        if (_endGameAsked && !_movieActive && _scriptFades.Count == 0 && RequestEndGame()) _endGameAsked = false;
    }

    /// <summary>ARC-RENDER-1879: what a use-script run (a placed, dying or use script of the shown map) asked of the viewer: its fades' movies go on the queue and its end game (132) is remembered
    /// until the movies of the run have played (<see cref="SyncScriptFades"/>).</summary>
    private protected void AdoptScriptRun(AreaUseScriptHost host)
    {
        if (AreaScriptFades.Take(null, host, _scriptFades)) _endGameAsked = true;
    }

    /// <summary>The scene ended or the app closes: a movie in progress stops without its continuation.</summary>
    private protected void AbortMovies()
    {
        _scriptFades.Clear();
        _endGameAsked = false;
        if (!_movieActive) return;
        _movieDone = null;
        EndMovies();
    }

    /// <summary>Any input while a movie plays; true when it took it (it takes all). A key press ends the movie (a press, not an auto-repeat).</summary>
    private protected bool HandleMovieInput(InputEvent input)
    {
        // ARC-INPUT-2647: the menu under a movie (View Intro) acts on Escape's release, so the release of the key that skipped the
        // movie is taken here too, after the movie ended; one press never skips the movie and goes back in the menu.
        if (input is InputEventKey { Pressed: false } release && _movieSkipKey != Key.None
            && (release.Keycode != Key.None ? release.Keycode : release.PhysicalKeycode) == _movieSkipKey)
        {
            _movieSkipKey = Key.None;
            return true;
        }
        if (!MovieCovering) return false;
        // Until the start-up loading begins no pulse of the pad is read, and the layers have it only from the press after the one that took it in hand.
        if (_startup.LoadAwaited && !_pad.Played && input is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.A or JoyButton.B }) _moviePlayback?.Skip();
        if (input is InputEventKey { Pressed: true, Echo: false } skip)
        {
            _movieSkipKey = skip.Keycode != Key.None ? skip.Keycode : skip.PhysicalKeycode;
            // ARC-UI-3501: no key ends the loading picture (in the original it stays as long as the loading takes) or drops movie 8 behind it.
            if (_pictureShowing) return true;
            GD.Print("ARC-RENDER-1170 movie key skip");
            // Between two movies (none open yet) a key drops the rest of the queue.
            if (_moviePlayback is { } playback) playback.Skip();
            else
            {
                // ARC-UI-3507: the loading picture is not a movie a key drops: the start-up loading runs under it.
                var kept = _movieQueue.Where(item => item.Picture).ToArray();
                _movieQueue.Clear();
                foreach (var item in kept) _movieQueue.Enqueue(item);
            }
        }
        return true;
    }

    /// <summary>Controller: confirm or cancel is a key press.</summary>
    private void HandleMoviePulse(IntentFrame intent)
    {
        if ((intent.Confirm || intent.Cancel) && _moviePlayback is { } playback) playback.Skip();
    }
}
