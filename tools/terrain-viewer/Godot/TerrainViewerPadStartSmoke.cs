using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Movies;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // A movie of one grey picture that ends only when it is skipped.
    private sealed class PadStillMovie : IMovieSource, IMovieStream
    {
        public MovieInfo Info { get; } = new(64, 48, 15, MovieInfo.UnknownFrameCount, 0);
        public byte[]? Audio => null;
        public MovieOpenResult Open(string path, int track) => new(MovieOpenStatus.Opened, this, "still");
        public MovieFramePoll PollFrame(byte[] destination) { Array.Fill(destination, (byte)90); return MovieFramePoll.Frame; }
        public void Dispose() { }
    }

    // The prompts as they are drawn cover neither of the round buttons of the picture, nor the mark of the focus round them, and stand inside the frame where they stand in the message window.
    private void PromptsOffButtons(Control picture, Action<bool, string> require, string what)
    {
        var (scale, left, top) = PadPicture.Place(GetViewport().GetVisibleRect().Size.X, GetViewport().GetVisibleRect().Size.Y);
        var at = picture.GetGlobalTransformWithCanvas();
        Rect2 Drawn(float x, float y, float width, float height) => at * new Rect2(x, y, width, height);
        var prompts = _pad.Canvas!.Marks.Where(mark => mark.Kind == PadMarkKind.Fill || mark.Part?.Name == "prompt")
            .Select(mark => new Rect2((float)(left + mark.Box.X * scale), (float)(top + mark.Box.Y * scale), (float)(mark.Box.Width * scale), (float)(mark.Box.Height * scale))).ToArray();
        require(prompts.Length > 0, $"{what}: the prompts are drawn");
        require(_pad.Canvas.Marks.Any(mark => mark.Part?.Name == "prompt"), $"{what}: the prompts are drawn in the chosen theme");
        foreach (var (name, button) in new[] { ("Back", Drawn(55, 483, 84, 84)), ("Accept", Drawn(660, 483, 84, 84)) })
            require(!prompts.Any(prompt => prompt.Intersects(button)), $"{what}: no prompt covers {name} at {button}: {string.Join(" ", prompts)}");
        var window = Drawn(205, 500, 390, 92);
        require(!prompts.Any(prompt => prompt.Intersects(window)) || prompts.All(window.Encloses), $"{what}: the prompts stand in the message window {window} or beside it: {string.Join(" ", prompts)}");
        GD.Print($"prompts off the buttons: {what}, {(prompts.All(window.Encloses) ? "in the message window" : "in their line")}, {prompts.Length}");
    }

    // The light of the new character's window: a trembling pointer over another row's button leaves it on the row in focus, the mouse in hand takes it.
    private async Task NewCharacterLightAsync(AreaNewCharacterArtView art, Action<bool, string> require, Func<int, Task> frames, Action<double> wait, Func<Task> takePad, Func<string, Task> picture)
    {
        var row = AreaNewCharacterArtLayout.Focused(_mainMenu!.CreationRow).Order().ToArray();
        var other = Enum.GetValues<AreaNewCharacterArtButton>().First(button => !row.Contains(button));
        var (number, x, y) = AreaNewCharacterArtLayout.Button(other);
        var size = art._art[number][0].GetSize();
        var at = art.ScreenPointForSelfTest(x + size.X / 2, y + size.Y / 2);
        async Task Move(float by) { GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at, Relative = new(by, 0) }, inLocalCoords: true); await frames(2); }
        void Lit(string what, bool pad, params AreaNewCharacterArtButton[] expected)
        {
            var lit = Enum.GetValues<AreaNewCharacterArtButton>()
                .Where(button => art.FrameForSelfTest(button) != AreaCharacterArtDraw.Frame(art._art[AreaNewCharacterArtLayout.Button(button).Art].Length, false, false, false)).Order().ToArray();
            require(art.Marked == (pad ? _mainMenu!.CreationRow : null), $"{what}: the mark is on {art.Marked}");
            require(_pad.Plays == pad && lit.SequenceEqual(expected), $"{what}: lit {string.Join(",", lit)}, expected {string.Join(",", expected)}, pad {_pad.Plays}");
        }
        require(row.Length > 0, "the row in focus has buttons");
        Lit("the window opened", true, row);
        await Move(2);
        require(art._hovered == other, $"the pointer is over {other}: {art._hovered}");
        await picture("new-character-trembled");
        Lit("the pointer trembled", true, row);
        wait(2.5);
        await Move(40);
        wait(.3);
        await frames(2);
        Lit("the mouse in hand", false, other);
        await takePad();
        Lit("the pad in hand again", true, row);
        // Beside the picture the mouse takes the mark too.
        wait(2.5);
        GetViewport().PushInput(new InputEventMouseMotion { Position = new(2, 2), GlobalPosition = new(2, 2), Relative = new(40, 0) }, inLocalCoords: true);
        wait(.3);
        await frames(2);
        require(!_pad.Plays && art.Marked is null, $"the mouse beside the picture: the mark is on {art.Marked}, pad {_pad.Plays}");
        // The arrow keys go the same way with the same mark.
        var (row0, portrait) = (_mainMenu!.CreationRow, _mainMenu.Creation!.Portrait);
        async Task Key(Key key) { foreach (var down in new[] { true, false }) GetViewport().PushInput(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = down }); await frames(2); }
        await Key(Godot.Key.Enter);
        require(!_pad.Plays && art.Marked == row0 && _mainMenu!.Creation!.Portrait == portrait, $"the first key only shows the mark: {art.Marked}");
        foreach (var expected in AreaNewCharacterArtLayout.Rows.Skip(1).Append(AreaNewCharacterArtLayout.Rows[0]))
        {
            await Key(Godot.Key.Down);
            require(!_pad.Plays && _mainMenu!.CreationRow == expected && art.Marked == expected, $"the key Down goes to {expected}: row {_mainMenu!.CreationRow}, mark {art.Marked}");
        }
        var before = _mainMenu!.Creation!.Portrait;
        await Key(Godot.Key.Right);
        require(_mainMenu.Creation.Portrait != before, "the key Right gives the next portrait");
        await Key(Godot.Key.Left);
        require(_mainMenu.Creation.Portrait == before, "the key Left gives it back");
        await Key(Godot.Key.Down); await Key(Godot.Key.Enter);
        require(_mainMenu.Creation.TypingName, "the key Enter opens the name");
        await Key(Godot.Key.Down);
        require(_mainMenu.CreationRow == AreaNewCharacterRow.Name, "while the name is typed the focus stays");
        await Key(Godot.Key.Enter); await Key(Godot.Key.Up);
        require(!_mainMenu.Creation.TypingName && _mainMenu.CreationRow == AreaNewCharacterRow.Portrait, "Enter ends the typing");
        await takePad();
        GD.Print("pad-start smoke PASS the light of the new character's window");
    }

    /// <summary>
    /// The native stage "pad-start" (start map, with --main-menu true): the way of a player who has nothing but a gamepad and has set no option. Movies, the main menu, the ready heroes, a new character
    /// with a name, points and the opening shop, and the first step; then the hero's death by the rules Steamwoven, which ask, and Original, which do not. ARC_PAD_START_CAPTURE=PREFIX saves the pictures,
    /// ARC_PAD_START_SIZE=1920x1080 lays the game out for a size, ARC_PAD_START_HD=1 draws the interface in HD.
    /// </summary>
    private async Task RunPadStartStageAsync()
    {
        static void Require(bool value, string why) { if (value) return; GD.Print("pad-start smoke FAIL " + why); throw new InvalidOperationException("PAD_START_SMOKE_FAILED: " + why); }
        const int pad = SimulatedPadId;
        var (settings, focused, simulated, clock) = (_gameSettings, _worldFocused, _worldFocusSimulationForSelfTest, 9000.0);
        var (forTest, pathFor, tableFor, sourceFor) = (_moviesForSelfTest, _moviePathForSelfTest, _movieTableForSelfTest, _movieSourceForSelfTest);
        var window = GetWindow();
        var (mode, aspect, content) = (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize);
        var capture = System.Environment.GetEnvironmentVariable("ARC_PAD_START_CAPTURE");
        var saves = ViewerAutomatedStorage.TempFolder("pad-start-");
        var layers = _pad.Layers;
        async Task Frames(int count) { for (var i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        async Task Button(JoyButton button, bool down) { GetViewport().PushInput(new InputEventJoypadButton { ButtonIndex = button, Pressed = down, Device = pad }); clock += .3; await Frames(2); }
        async Task Press(params JoyButton[] buttons) { foreach (var button in buttons) { await Button(button, true); await Button(button, false); } }
        async Task Mouse() { clock += 2.5; GetViewport().PushInput(new InputEventMouseMotion { Position = new(400, 300), GlobalPosition = new(400, 300), Relative = new(40, 0) }); clock += .3; await Frames(2); }
        string Prompts() => _pad.Canvas is { Visible: true } ? string.Join(", ", layers.Prompts(GlyphFamily.Xbox).Select(prompt => prompt.Line)) : "none";
        string State() => $"screen {layers.Top.Layer.Id}, prompts '{Prompts()}', window {_mainMenu?.Window}, row {_mainMenu?.Focus}, notice {_mainMenu?.Notice}, death {_heroDeath.Stage}, plays {_pad.Plays}, stack {StackText()}";
        async Task Until(Func<bool> done, string what) { for (long until = 0; !done() && SmokeWaiting(ref until);) await Frames(1); Require(done(), $"{what}: {State()}"); }
        void Shows(AreaMenuWindow at, string prompts) => Require(MainMenuOpen && _mainMenu!.Window == at && Prompts() == prompts, $"{at} with '{prompts}': {State()}");
        async Task Picture(string name)
        {
            if (string.IsNullOrEmpty(capture)) return;
            await Frames(60); // frames: pictures are decoded off the main thread
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            var path = System.IO.Path.GetFullPath($"{capture}-{name}.png");
            Require(image.SavePng(path) == Error.Ok, "saved " + path);
            GD.Print("pad-start capture " + path);
        }
        var stamp = 41_000_000L;
        void World(float x) { TickAreaClock(stamp += 50); WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(new Vec2(x, 0)) }, .05); }
        async Task Stick(float x) { World(x); await Frames(1); }
        // To an element of the page with the cross alone, as a player goes there.
        async Task Walk(string id)
        {
            PadBox Box(string? of) => layers.Top.Elements().Single(element => element.Id == of).Box;
            var (last, across) = ((string?)null, false);
            // frames: counts presses of the cross
            for (var i = 0; i < 60 && layers.Focus != id; i++)
            {
                var (at, to) = (Box(layers.Focus), Box(id));
                var (x, y) = (to.CentreX - at.CentreX, to.CentreY - at.CentreY);
                // The longer way first; the other one when that press moved nothing.
                across = layers.Focus == last ? !across : Math.Abs(x) > Math.Abs(y);
                last = layers.Focus;
                await Press(across ? x > 0 ? JoyButton.DpadRight : JoyButton.DpadLeft : y > 0 ? JoyButton.DpadDown : JoyButton.DpadUp);
            }
            Require(layers.Focus == id, $"the cross reaches {id}, not {layers.Focus}: {State()}");
        }
        ResetControllersForSelfTest();
        try
        {
            Require(_arguments?.MainMenu == true && MainMenuOpen && _mainMenu!.Window == AreaMenuWindow.Main, "the main menu is open (run with --main-menu true)");
            _saveLibraryForSelfTest = new(saves);
            (_controllerClockForSelfTest, _worldFocusSimulationForSelfTest, _worldFocused) = (() => clock, true, true);
            SelectSimulatedPadForSelfTest();
            _gameSettings = AreaGameSettings.Defaults with { HdInterface = System.Environment.GetEnvironmentVariable("ARC_PAD_START_HD") == "1", PadPreferences = PadLookForCaptures(PadPreferences.Default) };
            ConfigureControllers(); SyncInterfaceHd();
            if (System.Environment.GetEnvironmentVariable("ARC_PAD_START_SIZE")?.Split('x').Select(int.Parse).ToArray() is [var wide, var high])
                (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize) = (Window.ContentScaleModeEnum.Viewport, Window.ContentScaleAspectEnum.Ignore, new(wide, high));
            await Frames(5);

            // With the mouse nothing of the pad shows; the press that takes the pad in hand brings the prompts and does nothing else.
            await Mouse();
            Require(Prompts() == "none" && !_pad.Plays, "with the mouse in hand no prompts: " + State());
            await Press(JoyButton.LeftStick);
            Shows(AreaMenuWindow.Main, "A Choose");
            Require(_mainMenuPanel!._art._hovered == _mainMenu!.Focus, "the line in focus is lit, though the mouse had moved: " + _mainMenuPanel._art._hovered);
            await Picture("main-menu");
            _gameSettings = _gameSettings with { Control = ControlChoice.Original }; ConfigureControllers(); await Frames(2);
            Shows(AreaMenuWindow.Main, "A Choose");
            _gameSettings = _gameSettings with { Control = ControlChoice.Gamepad }; ConfigureControllers();
            await Press(JoyButton.B, JoyButton.Start);
            Shows(AreaMenuWindow.Main, "A Choose");

            // One press, one movie; the menu under them hears none of it.
            (_moviesForSelfTest, _movieSourceForSelfTest, _movieTableForSelfTest, _moviePathForSelfTest) = (true, new PadStillMovie(), AreaMovieTable.From(_ => "00000.bik", "synthetic table"), (_, _) => "still");
            // The start-up movies play before the world's frames run: the first press of the pad skips one of them, and a held or later button no other.
            await Mouse();
            var (startupDone, skipSource, loads) = (_startupMoviesDone, _startupMoviesSkip, 0);
            (_startupMoviesDone, _startupMoviesSkip) = (false, null);
            Require(PlayStartupMovies(() => { loads++; return Task.CompletedTask; }), "the start-up movies start: " + MovieRefusal());
            await Until(() => _moviePlayback is { FramesShown: > 0 }, "a start-up movie plays");
            Require(!_pad.Plays && loads == 0, "the loading has not begun: " + State());
            var skipped = _moviesSkipped;
            await Button(JoyButton.A, true); await Frames(5);
            Require(_moviesSkipped == skipped + 1 && _pad.Plays, $"the first press skips one movie ({_moviesSkipped - skipped}): {State()}");
            await Button(JoyButton.A, false); await Frames(5);
            Require(_moviesSkipped == skipped + 1 && MovieCovering, "its release skips none");
            for (long until = 0; MovieCovering && SmokeWaiting(ref until);) if (((IViewerPadMenuHost)this).MovieRuns) await Press(JoyButton.A); else await Frames(1);
            Require(!MovieCovering && loads == 1, $"every movie is skipped and the loading ran once ({loads})");
            (_startupMoviesDone, _startupMoviesSkip) = (startupDone, skipSource);
            Shows(AreaMenuWindow.Main, "A Choose");

            Require(PlayMovies([1, 7], 0, () => { RenderMainMenu(); }, "pad smoke"), "the movies start: " + MovieRefusal());
            _mainMenuPanel!.CloseView();
            var played = _moviesSkipped;
            foreach (var button in new[] { JoyButton.A, JoyButton.B })
            {
                await Until(() => _moviePlayback is { FramesShown: > 0 }, "a movie plays");
                Require(Prompts() == "A Skip" && _pad.Canvas!.Layer > _moviePanel!.Layer, "the movie has its prompt over it: " + State());
                if (button == JoyButton.A) await Picture("movie");
                await Press(button);
                played++;
                await Until(() => _moviesSkipped == played, $"{button} skips one movie, not two ({_moviesSkipped})");
            }
            await Until(() => MainMenuOpen && !MovieCovering, "the menu is back");
            Shows(AreaMenuWindow.Main, "A Choose");
            (_moviesForSelfTest, _movieSourceForSelfTest, _movieTableForSelfTest, _moviePathForSelfTest) = (forTest, sourceFor, tableFor, pathFor);

            await Press(JoyButton.A); Shows(AreaMenuWindow.SinglePlayer, "A Choose, B Back");
            await Press(JoyButton.B); Shows(AreaMenuWindow.Main, "A Choose");
            await Press(JoyButton.A, JoyButton.A); Shows(AreaMenuWindow.NewGame, "A Choose, B Back");
            await Until(() => _mainMenu!.NewGameRefusal is null && !_menuAwaitsScene, "the start map is there");

            // The ready heroes.
            await Press(JoyButton.A); Shows(AreaMenuWindow.PickCharacter, "A Start, B Back");
            await Press(JoyButton.DpadRight, JoyButton.DpadRight, JoyButton.DpadLeft);
            Require(_mainMenu!.Hero == 1, "right and left go through the heroes: " + _mainMenu.Hero);
            PromptsOffButtons(_mainMenuPanel!._premadeArt, Require, "the ready heroes");
            await Picture("ready-heroes");
            await Press(JoyButton.B, JoyButton.DpadDown, JoyButton.A);
            await Until(() => _mainMenu!.Window == AreaMenuWindow.NewCharacter, "the window of a new character");

            // Both ways through a value, a name by the letters, then the editor and the shop.
            Shows(AreaMenuWindow.NewCharacter, "A Next, B Back");
            // A finger beside every button leaves the row lit that A acts on.
            var art = _mainMenuPanel!._newCharacterArt;
            Require(art.Marked == AreaNewCharacterRow.Portrait, "the top row is marked: " + art.Marked);
            await NewCharacterLightAsync(art, Require, Frames, seconds => clock += seconds, () => Press(JoyButton.LeftStick), Picture);
            // Down the window row by row: each mark lies lower than the one before, or at the same height for the two buttons at the bottom.
            var last = float.MinValue;
            foreach (var row in AreaNewCharacterArtLayout.Rows)
            {
                Require(art.Marked == row && _mainMenu!.CreationRow == row, $"the mark is on {row}, not on {art.Marked}: " + State());
                var (x, y, width, height) = AreaNewCharacterArtLayout.Mark(row);
                foreach (var button in AreaNewCharacterArtLayout.Focused(row))
                {
                    var (number, atX, atY) = AreaNewCharacterArtLayout.Button(button);
                    Require(new Rect2(x, y, width, height).Encloses(new(new(atX, atY), art._art[number][0].GetSize())), $"the mark of {row} goes round {button}");
                }
                var place = (float)art.ScreenPointForSelfTest(x, y).Y;
                Require(place >= last, $"{row} at {place} stands under the row before at {last}");
                last = place;
                PromptsOffButtons(art, Require, "the row " + row);
                await Picture("row-" + row);
                if (row == AreaNewCharacterRow.Accept)
                {
                    // Without a name the game says so in the message window; the prompts stand under the words.
                    await Press(JoyButton.A);
                    Require(_mainMenu!.Window == AreaMenuWindow.NewCharacter && _mainMenuPanel.StripScreen is { Tells: true }, "without a name the window tells it: " + State());
                    PromptsOffButtons(art, Require, "the missing name");
                    await Picture("no-name");
                }
                await Press(JoyButton.DpadDown);
            }
            Require(art.Marked == AreaNewCharacterArtLayout.Rows[0], "and round to the top: " + State());
            var corner = art.GetGlobalTransformWithCanvas() * new Vector2(5, 5);
            var (scale, left, top) = PadPicture.Place(GetViewport().GetVisibleRect().Size.X, GetViewport().GetVisibleRect().Size.Y);
            await PadFingerAsync((corner.X - left) / scale, (corner.Y - top) / scale, Frames);
            Require(art.Marked == AreaNewCharacterRow.Portrait && _pad.Plays, "and still after a finger: " + State());
            var creation = _mainMenu!.Creation!;
            var race = creation.Race;
            await Press(JoyButton.DpadDown, JoyButton.DpadDown, JoyButton.DpadDown, JoyButton.DpadRight); Require(creation.Race != race, "right gives the next race");
            await Press(JoyButton.DpadLeft); Require(creation.Race == race, "left gives the one before");
            await Press(JoyButton.DpadUp, JoyButton.DpadUp, JoyButton.DpadUp);
            var portrait = creation.Portrait;
            await Press(JoyButton.DpadRight); Require(creation.Portrait != portrait, "right gives the next portrait");
            await Picture("new-character");
            await Press(JoyButton.DpadLeft); Require(creation.Portrait == portrait, "left gives the portrait before");
            await Press(JoyButton.DpadDown); Shows(AreaMenuWindow.NewCharacter, "A Type a name, B Back");
            await Press(JoyButton.A);
            Require(creation.TypingName && layers.Top is PadTypingPage, "the letters lie over the window: " + State());
            await Picture("name");
            foreach (var letter in new[] { "D", "a" })
            {
                var key = layers.Top.Elements().First(element => element.TakesFocus && string.Equals(element.Text, letter, StringComparison.OrdinalIgnoreCase));
                await Walk(key.Id); await Press(JoyButton.A);
            }
            await Walk(PadTypingPage.Done); await Press(JoyButton.A);
            Require(!creation.TypingName && string.Equals(creation.NameText(), "Da", StringComparison.OrdinalIgnoreCase), "the name is typed: " + creation.NameText());
            await Press(JoyButton.DpadDown, JoyButton.DpadDown, JoyButton.DpadDown, JoyButton.DpadDown); Shows(AreaMenuWindow.NewCharacter, "A Choose, B Back");
            await Press(JoyButton.A);
            Require(_mainMenu.Window == AreaMenuWindow.CharacterEditor && layers.Top is PadCharacterPage, "the editor is the page of the character: " + State());
            await Walk("stat 2"); await Press(JoyButton.A);
            Require(creation.Presses.Count == 1, "a point is spent: " + State());
            await Picture("editor");
            await Walk(PadCharacterPage.Accept); await Press(JoyButton.A);
            Require(_mainMenu.Window == AreaMenuWindow.Shop, "the opening shop: " + State());
            await Until(() => layers.Top is PadTradePage { Layer.Id: PadPages.Shop }, "the shop is the trade screen");
            await Picture("shop");
            await Press(JoyButton.Y);
            Require(layers.Top is PadQuestionPage, "the start asks: " + State());
            await Walk(PadQuestionPage.First); await Press(JoyButton.A);
            await Until(() => !MainMenuOpen && _mainMenu is null && _areaSession?.QueryHero() is not null, "the game begins");
            await Frames(3);

            // No setting was touched: the pad has its page of the world, and the new game is turn-based though nobody chose it.
            Require(_pad.Plays && layers.Top is PadWorldPage, "the page of the world: " + State());
            Require(_turnBasedSetting && _gameSettings is { TurnBased: true, FastTurnBased: false, CombatModeChosen: false }, $"the new game is turn-based: {_turnBasedSetting}, {_gameSettings}");
            var from = ActorCell();
            _worldTestTime = WorldTime; // to the end of this process: the frames below run ahead of the live clock, which may not go back
            // The world takes the stick only after it has seen it at rest.
            for (var i = 0; i < 10; i++) await Stick(0);
            // frames: the clock of these frames steps with each of them; the other way when the first is blocked
            for (var i = 0; i < 240 && ActorCell() == from; i++) await Stick(i / 60 % 2 == 0 ? 1 : -1);
            var walked = ActorCell();
            for (var i = 0; i < 20; i++) await Stick(0);
            Require(walked != from, $"the first step from {from}, gate {_worldGate.IsOpen}, modal {WorldModal}: " + State());

            foreach (var rules in new[] { RuleMode.Steamwoven, RuleMode.Original }) await Die(rules);
            GD.Print("native-smoke pad-start PASS movies, menu, heroes, character, shop, step, death in both rule modes");
        }
        finally
        {
            if (MovieCovering) AbortMovies();
            if (HeroDeathCovering) StopHeroDeath();
            _heroDeathForSelfTest = false; _mainMenuExitForSelfTest = null;
            if (_mainMenu is not null) EndMainMenu("pad-start smoke end");
            (_moviesForSelfTest, _movieSourceForSelfTest, _movieTableForSelfTest, _moviePathForSelfTest) = (forTest, sourceFor, tableFor, pathFor);
            (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize) = (mode, aspect, content);
            (_gameSettings, _worldFocused, _worldFocusSimulationForSelfTest, _saveLibraryForSelfTest) = (settings, focused, simulated, null);
            SyncInterfaceHd(); ReleaseSimulatedPadForSelfTest(); ResetControllersForSelfTest();
            try { System.IO.Directory.Delete(saves, recursive: true); }
            catch (Exception exception) when (exception is System.IO.IOException or UnauthorizedAccessException) { GD.Print("pad-start smoke: temporary saves not removed: " + exception.GetType().Name); }
        }

        async Task Die(RuleMode rules)
        {
            await Press(JoyButton.LeftStick);
            var game = _areaSession!;
            Require(game.SelectRules(rules) != GameSessionDisposition.Rejected, $"the rules {rules}");
            if (rules == RuleMode.Steamwoven) Require(SaveGame(GameSaveLibrary.AutoName, GameSaveLibrary.AutoDescription, null, "smoke ") is not null, "a save of the hero: " + _quickSaveStatus);
            _heroDeathForSelfTest = true; await Frames(2);
            Require(game.Kill(game.Version, SessionLifeTarget.Hero).Disposition == GameSessionDisposition.Changed, "the hero dies");
            await Until(() => { if (!HeroDeathCovering) World(0); return HeroDeathCovering; }, "the death screen");
            await Frames(2);
            Require(_heroDeath.Stage == AreaDeathStage.FadeOut && Prompts().Length == 0, "a fade names no button: " + State());
            if (rules == RuleMode.Original)
            {
                await Until(() => _heroDeath.Stage == AreaDeathStage.Slide, "the slide shows");
                Require(Prompts() == "A Next, B Leave" && _heroDeathPanel!.Asks is null, "the slide has its prompts and nothing is asked: " + State());
                await Picture("slide");
                await Press(JoyButton.B);
                await Until(() => MainMenuOpen && _heroDeath.Stage == AreaDeathStage.Watching, "the main menu");
                await Press(JoyButton.LeftStick);
                Shows(AreaMenuWindow.Main, "A Choose");
                await Press(JoyButton.B);
                Shows(AreaMenuWindow.Main, "A Choose");
                // B as the very press that takes the pad in hand, polled as the machine's pads are, at a menu that Escape would leave for the desktop.
                await Mouse();
                var ends = 0;
                _mainMenuExitForSelfTest = () => ends++;
                World(0);
                TickAreaClock(stamp += 50);
                WorldFrameForSelfTest(new(-1, default), new[] { new RawInputFrame(pad, default, Cancel: true) }, .05);
                Require(_mainMenu!.Reopened && ends == 0, $"B with the mouse in hand does not end the program ({ends})");
                // The credits lie over that window: there the same first press leaves the show.
                MainMenuCommand(() => new(AreaMenuCommandKind.Credits));
                await Until(() => _heroDeath.Stage == AreaDeathStage.Slide, "a slide of the credits");
                await Mouse();
                World(0); World(0); // the show closed the way to the pad, which opens after two frames at rest
                TickAreaClock(stamp += 50);
                WorldFrameForSelfTest(new(-1, default), new[] { new RawInputFrame(pad, default, Cancel: true) }, .05);
                Require(!_pad.Plays && _heroDeath.Stage != AreaDeathStage.Slide, "B with the mouse in hand leaves the credits: " + State());
                World(0);
                await Until(() => MainMenuOpen && _heroDeath.Stage == AreaDeathStage.Watching, "the menu after the credits");
                Require(ends == 0, "and ends nothing else");
                _mainMenuExitForSelfTest = null;
                // And a ready hero begins the game.
                await Press(JoyButton.LeftStick, JoyButton.A, JoyButton.A, JoyButton.A);
                Shows(AreaMenuWindow.PickCharacter, "A Start, B Back");
                await Press(JoyButton.A);
                await Until(() => _mainMenu is null && !MainMenuOpen && _areaSession?.QueryHeroLife()?.Status.IsDead == false, "the game begins with a ready hero");
                return;
            }
            await Until(() => _heroDeath.Stage == AreaDeathStage.Asking, "the question");
            await Frames(2);
            Require(layers.Top is PadQuestionPage && layers.Focus == PadQuestionPage.First && layers.Top.Elements().Single(element => element.Id == "text").Text.StartsWith(AreaHeroDeath.LoadQuestion, StringComparison.Ordinal)
                && _heroDeathPanel!._dialog.GetParent<Control>().Modulate.A == 0, "the pad's own box asks and the game's stands back: " + State());
            await Picture("death");
            await Mouse();
            Require(_heroDeathPanel!._dialog.GetParent<Control>().Modulate.A == 1 && _pad.Canvas is not { Visible: true }, "with the mouse the game's box stands there: " + State());
            await Press(JoyButton.LeftStick, JoyButton.A);
            await Until(() => _heroDeath.Stage == AreaDeathStage.Watching && _areaSession?.QueryHeroLife()?.Status.IsDead == false, "the save is loaded and the hero lives");
        }
    }
}
