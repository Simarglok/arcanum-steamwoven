using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    private string[] PadMenuLines => [.. _mainMenu!.Shown.Select(button => _mainMenu.Texts.Text(button.Message))];
    private int PadMenuFocus => _mainMenu!.Shown[_mainMenu.Focus].Message;
    private bool PadQuestionDrawn(string text) => _pad.Canvas is { Visible: true, Layer: > 22 } canvas && canvas.Marks.Any(mark => mark.Kind == PadMarkKind.Text && mark.Text == text);

    private bool PadWritten(string text) => _pad.Canvas is { Visible: true } canvas && canvas.Marks.Any(mark => mark.Kind == PadMarkKind.Text && mark.Text == text);

    /// <summary>
    /// The part of the stage "pad" for the menus: the Menu button opens the game menu over the world and over a window, the short one over the map, the trade and a talk, and closes it; the options change and
    /// turn their pages; the quick save, a save without a name, writing over, deleting and loading a save; the game's questions as one layer. In both rule modes, with HD on and off, on saves of its own.
    /// </summary>
    private async Task PadMenusAsync(Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<Task> mouse)
    {
        var folder = ViewerAutomatedStorage.TempFolder("pad-menu-");
        var (library, wanted, ends) = (_saveLibraryForSelfTest, _quitForSelfTest, new List<string>());
        _saveLibraryForSelfTest = new(folder);
        var saves = _saveLibraryForSelfTest;
        async Task Until(Func<bool> done, string what) { for (long until = 0; !done() && SmokeWaiting(ref until);) await frames(1); require(done(), what); }
        async Task Presses(params JoyButton[] buttons) { foreach (var button in buttons) await press(button); }
        var pictures = System.Environment.GetEnvironmentVariable("ARC_PAD_MENU_CAPTURE");
        async Task Picture(string name)
        {
            if (pictures is not { Length: > 0 }) return;
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            var path = System.IO.Path.GetFullPath($"{pictures}-{name}.png");
            require(image.SavePng(path) == Error.Ok, "saved " + path);
        }
        // The line in focus is lit, also after the pointer trembled beside the lines: too little to take the pad from the hand.
        async Task Lit(string what, string? picture = null)
        {
            var art = _mainMenuPanel!._art;
            var at = art.GetGlobalTransform() * new Vector2(20, 300);
            GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at, Relative = new(2, 0) });
            await frames(2);
            if (picture is not null) await Picture(picture);
            require(_pad.Plays && art._hovered >= 0 && art._hovered == _mainMenu!.Focus, $"{what}: the line in focus is lit: {art._hovered} for {_mainMenu!.Focus}, pad {_pad.Plays}");
        }
        void Places(string what, int first)
        {
            var tops = _mainMenuPanel!._art._buttons.Select(line => line.Y).ToArray();
            require(tops.SequenceEqual(Enumerable.Range(0, tops.Length).Select(line => first + 50 * line)), $"{what}: the lines stand from {first} on: {string.Join(",", tops)}");
        }
        try
        {
            await PadMenuOverWindowsAsync(require, frames, press);
            foreach (var (hd, rules) in new[] { (true, RuleMode.Steamwoven), (false, RuleMode.Original), (true, RuleMode.Original), (false, RuleMode.Steamwoven) })
            {
                _gameSettings = _gameSettings with { HdInterface = hd }; SyncInterfaceHd();
                require(_areaSession!.SelectRules(rules) != GameSessionDisposition.Rejected, $"the rules {rules} are chosen");
                await frames(3);
                var look = $"{(hd ? "HD" : "Original look")}, rules {rules}";

                await press(JoyButton.Start);
                require(MainMenuOpen && !PaletteOpen && PadMenuLines.Length == 6, $"{look}: the Menu button opens the menu, not the palette: {StackText()}");
                require(_mainMenuPanel!.StandsBack && _mainMenuPanel._art.Modulate.A == 0 && PadMenuFocus == AreaMainMenuTexts.QuickSaveLine && PadWritten("Quick Save") && _pad.Layers.Top is PadPlayMenuPage { Layer.CoversWorld: false }, $"{look}: the menu is a page of the pad over the shaded world and begins at the quick save, with the pad's line and prompts");
                await Lit($"{look}: the menu opened", $"{(hd ? "hd" : "original")}-{rules}-pad");
                Places($"{look}, the pad's six", 118);
                await Presses(JoyButton.DpadDown, JoyButton.DpadDown);
                var line = PadMenuFocus;
                await mouse();
                await Picture($"{(hd ? "hd" : "original")}-{rules}-mouse");
                Places($"{look}, the mouse's five", 143);
                require(!_mainMenuPanel._art.Modulate.A.Equals(0f) && MainMenuOpen && PadMenuLines.Length == 5 && _mainMenuPanel._art._labels.Count == 5 && _pad.Canvas is not { Visible: true }, $"{look}: with the mouse the menu has the original's lines");
                require(PadMenuFocus == line, $"{look}: with the mouse the focus is on the same line: {PadMenuFocus} for {line}");
                await press(JoyButton.LeftStick);
                require(PadMenuLines.Length == 6, $"{look}: with the pad the line is back");
                Places($"{look}, the six again", 118);
                require(PadMenuFocus == line, $"{look}: the focus stays on its line: {PadMenuFocus} for {line}");
                await Lit($"{look}: the pad taken in hand again");
                await Presses(JoyButton.DpadUp, JoyButton.DpadUp);

                // The options: a value there and back, the pages, one step back.
                await Presses(JoyButton.DpadDown, JoyButton.DpadDown, JoyButton.DpadDown, JoyButton.A);
                require(_mainMenu!.Window == AreaMenuWindow.Options, $"{look}: the options are open: {_mainMenu.Window}");
                var difficulty = _mainMenu.Options!.Difficulty;
                await press(JoyButton.DpadRight);
                require(_mainMenu.Options!.Difficulty != difficulty, $"{look}: right changes the difficulty");
                await press(JoyButton.DpadLeft);
                require(_mainMenu.Options!.Difficulty == difficulty, $"{look}: left changes it back");
                // The mark goes round the control in focus, on no other one and on no label; with the mouse in hand there is none.
                var options = _mainMenuPanel._art;
                for (var i = 0; i < _mainMenu.Controls.Count; i++)
                {
                    var (x, y) = AreaOptionsControlLayout.Place(i);
                    require(_mainMenu.OptionsFocus == i && options.MarkedControl is { } mark && (mark.X, mark.Y) == (x - 5, y - 5), $"{look}: the mark is round the control {i}: {options.MarkedControl}");
                    await press(JoyButton.DpadDown);
                }
                require(options.MarkedControl is null && _mainMenu.OptionsFocus == _mainMenu.Controls.Count + _mainMenu.Shown.Count - 1, $"{look}: under the controls is Done: {_mainMenu.OptionsFocus}");
                await press(JoyButton.DpadUp);
                await Picture($"{(hd ? "hd" : "original")}-{rules}-options-pad");
                await mouse();
                require(options.MarkedControl is null, $"{look}: with the mouse no mark: {options.MarkedControl}");
                foreach (var down in new[] { true, false }) GetViewport().PushInput(new InputEventKey { Keycode = Key.Up, PhysicalKeycode = Key.Up, Pressed = down });
                await frames(2);
                require(options.MarkedControl is not null, $"{look}: the keys have the mark too");
                await press(JoyButton.LeftStick);
                require(options.MarkedControl is not null, $"{look}: with the pad the mark is back");
                await press(JoyButton.LeftShoulder);
                require(_mainMenu.Page == AreaOptionsPage.Gamepad, $"{look}: LB turns the page: {_mainMenu.Page}");
                await press(JoyButton.RightShoulder);
                require(_mainMenu.Page == AreaOptionsPage.Game, $"{look}: RB turns it back: {_mainMenu.Page}");
                await press(JoyButton.B);
                require(MainMenuOpen && _mainMenu.Window == AreaMenuWindow.InPlay && PadMenuFocus == 32, $"{look}: B leads back to the menu: {_mainMenu.Window}");
                await Lit($"{look}: back from the options");

                // The line of the quick save, then a new save without a name.
                await Presses(JoyButton.DpadUp, JoyButton.DpadUp, JoyButton.DpadUp, JoyButton.A);
                await Until(() => _mainMenu is null && saves.List().Entries.Any(entry => entry.IsAuto), $"{look}: the quick save is made and the menu ended: {_quickSaveStatus}");
                // The line closes a target cursor over the world before it saves, as F7 does (R6914-6).
                System.IO.File.Delete(saves.AutoSlot.Path);
                require(OpenTargetMode(InterfaceMode.SkillTarget) && TargetCursorOpen, $"{look}: a target cursor is open: {StackText()}");
                await frames(3); // the pad's layer of the choice comes with the next frames
                await press(JoyButton.Start);
                require(MainMenuOpen && TargetCursorOpen, $"{look}: the menu leaves the cursor: menu {MainMenuOpen}, {StackText()}, {_mainMenuStatus}, layer {_pad.Layers.Top.GetType().Name}");
                // frames: counts presses, one line of the menu each, not time
                for (var i = 0; i < 6 && PadMenuFocus != AreaMainMenuTexts.QuickSaveLine; i++) await press(JoyButton.DpadDown);
                await press(JoyButton.A);
                await Until(() => _mainMenu is null && saves.AutoSlot.Exists, $"{look}: the quick save over a cursor is made: {_quickSaveStatus}");
                require(!TargetCursorOpen && StackText() == "Game", $"{look}: the quick save closed the cursor: {StackText()}");
                // A full window that the menu leaves open closes the same way (R6918-1).
                System.IO.File.Delete(saves.AutoSlot.Path);
                OpenSheet();
                await frames(3);
                await press(JoyButton.Start);
                require(MainMenuOpen && SheetOpen, $"{look}: the menu leaves the sheet: menu {MainMenuOpen}, {StackText()}, {_mainMenuStatus}, layer {_pad.Layers.Top.GetType().Name}");
                // frames: counts presses, one line of the menu each, not time
                for (var i = 0; i < 6 && PadMenuFocus != AreaMainMenuTexts.QuickSaveLine; i++) await press(JoyButton.DpadDown);
                await press(JoyButton.A);
                await Until(() => _mainMenu is null && saves.AutoSlot.Exists, $"{look}: the quick save over the sheet is made: {_quickSaveStatus}");
                require(!SheetOpen && StackText() == "Game", $"{look}: the quick save closed the sheet: {StackText()}");
                var before = saves.List().Entries.Count;
                await Presses(JoyButton.Start, JoyButton.DpadDown, JoyButton.A);
                await Until(() => SaveListOpen, $"{look}: the list to save is open");
                await Presses(JoyButton.DpadUp, JoyButton.DpadUp);
                require(_saveList!.Selected == 0 && _saveList.Description.Length == 0, $"{look}: the row of the new save is reached");
                await Picture($"{(hd ? "hd" : "original")}-{rules}-saves-new");
                await press(JoyButton.A);
                require(!SaveListOpen && _mainMenu is null && saves.List().Entries.Count == before + 1, $"{look}: a save without a name is made: {_quickSaveStatus}");

                // Writing over it and deleting it ask first.
                await Presses(JoyButton.Start, JoyButton.DpadDown, JoyButton.A);
                await Until(() => SaveListOpen, $"{look}: the list to save is open again");
                // frames: counts presses, one row of the list each, not time
                for (var i = 0; i < saves.List().Entries.Count && _saveList!.SelectedEntry is not { IsAuto: false }; i++) await press(JoyButton.DpadDown);
                var chosen = _saveList!.SelectedEntry!;
                require(_pad.Layers.Top is PadSavesPage && PadWritten(AreaSaveList.Title(chosen)) && _pad.Canvas!.Marks.Any(mark => mark.Kind == PadMarkKind.Picture && _pad.Canvas.Picture(mark.Text) is not null), $"{look}: the chosen save is shown with its picture");
                await Picture($"{(hd ? "hd" : "original")}-{rules}-saves");
                await press(JoyButton.A);
                require(_saveList.Prompt == AreaSavePrompt.ConfirmOverwrite && PadQuestionDrawn("Overwrite") && PadQuestionDrawn("Keep it"), $"{look}: the question is the pad's layer");
                require(_saveListPanel!._dialog.Modulate.A == 0, $"{look}: the original's box is not seen under it");
                await mouse();
                require(_saveListPanel._dialog is { Visible: true, Modulate.A: 1 } && _pad.Canvas is not { Visible: true }, $"{look}: with the mouse the original's box asks");
                await press(JoyButton.LeftStick);
                await press(JoyButton.Start);
                require(_saveList.Prompt == AreaSavePrompt.ConfirmOverwrite && SaveListOpen, $"{look}: the Menu button does nothing in a question");
                await press(JoyButton.B);
                require(SaveListOpen && _saveList.Prompt == AreaSavePrompt.None, $"{look}: B keeps the save");
                await Presses(JoyButton.X, JoyButton.A);
                require(SaveListOpen && saves.List().Entries.Any(entry => entry.Name == chosen.Name), $"{look}: X and then A by habit keeps it too");
                // Asked with the mouse: A by habit only takes the pad in hand, and the focus of the last question is gone.
                await Presses(JoyButton.X, JoyButton.DpadLeft);
                await mouse();
                SaveListCommand(() => _saveList!.Answer(false)); await frames(2);
                SaveListCommand(() => _saveList!.RequestDelete()); await frames(2);
                await press(JoyButton.A);
                require(_saveList.Prompt == AreaSavePrompt.ConfirmDelete && _pad.Plays, $"{look}: the A that takes the pad in hand deletes nothing");
                await press(JoyButton.A);
                require(_saveList.Prompt == AreaSavePrompt.None && saves.List().Entries.Any(entry => entry.Name == chosen.Name), $"{look}: and the next one keeps the save");
                await Presses(JoyButton.X, JoyButton.DpadLeft, JoyButton.A);
                require(SaveListOpen && saves.List().Entries.All(entry => entry.Name != chosen.Name), $"{look}: the first answer deletes it");
                await press(JoyButton.B);
                require(!SaveListOpen && MainMenuOpen, $"{look}: B leads back to the menu");
                await Lit($"{look}: back from the saves");
                await press(JoyButton.Start);
                require(_mainMenu is null && !AnyWindowOpen, $"{look}: the Menu button closes the menu");

                // The two questions the pad must not leave: to the main menu and out of the program.
                await Presses(JoyButton.Start, JoyButton.DpadUp, JoyButton.DpadUp, JoyButton.A);
                require(_mainMenu!.QuitPending && PadQuestionDrawn("Go on") && _mainMenuPanel._dialog.Modulate.A == 0, $"{look}: the menu asks before it quits");
                await Presses(JoyButton.B, JoyButton.B);
                require(_mainMenu is null, $"{look}: B goes on and closes the menu");
                _quitForSelfTest = ends.Add;
                HandleCloseRequest(); await frames(2);
                require(QuitAsking && PadQuestionDrawn("Quit") && PadQuestionDrawn("Go on"), $"{look}: the question of the closed window is the pad's layer");
                await press(JoyButton.B);
                require(!QuitAsking && ends.Count == 0, $"{look}: B goes on");
                HandleCloseRequest(); await frames(2);
                await press(JoyButton.A);
                require(!QuitAsking && ends.Count == 0, $"{look}: A by habit goes on");
                HandleCloseRequest(); await frames(2);
                await Presses(JoyButton.DpadLeft, JoyButton.A);
                require(!QuitAsking && ends.SequenceEqual(["yes"]), $"{look}: the first answer quits: {string.Join(",", ends)}");
                ends.Clear(); _quitGate.Answered(); // the program would have ended here
                _hdPackProblemQuitForSelfTest = () => ends.Add("closed");
                ShowHdPackProblem("The pack cannot be used."); await frames(2);
                require(PadQuestionDrawn("Continue") && PadQuestionDrawn("The pack cannot be used."), $"{look}: the box of the HD pack is the pad's layer");
                await press(JoyButton.A);
                require(_hdPackProblemPanel is { IsOpen: false } && ends.Count == 0 && !MainMenuOpen, $"{look}: A goes on");
                ShowHdPackProblem("again"); await frames(2);
                await press(JoyButton.B);
                require(ends.SequenceEqual(["closed"]), $"{look}: B closes the game");
                ends.Clear();
            }

            // The press that takes the pad in hand opens nothing, the palette neither; with the original's windows the button and the boxes are what they were.
            await mouse();
            await press(JoyButton.Start);
            require(!PaletteOpen && !MainMenuOpen && _pad.Plays, "the first press only takes the pad in hand");
            _gameSettings = _gameSettings with { Control = ControlChoice.Original }; ConfigureControllers();
            await press(JoyButton.Start);
            require(PaletteOpen && !MainMenuOpen, "with the original's windows the button opens the palette");
            ToggleWorldSettings();
            HandleCloseRequest(); await frames(2);
            require(QuitAsking && _quitPanel!._dialog.GetParent<Control>().Modulate.A == 1 && _pad.Canvas is not { Visible: true }, "and the box of the quit question is seen");
            await press(JoyButton.B);
            require(!QuitAsking && ends.Count == 0, "and takes B itself");
            _gameSettings = _gameSettings with { Control = ControlChoice.Gamepad }; ConfigureControllers();
            await press(JoyButton.LeftStick);

            // The mouse in hand: the original's box is on screen, so it answers the first press.
            await mouse();
            HandleCloseRequest(); await frames(2);
            require(QuitAsking && !_pad.Plays, "the question is asked with the mouse in hand");
            await press(JoyButton.A);
            require(QuitAsking && ends.Count == 0 && _pad.Plays, "the A that takes the pad in hand does not quit");
            await mouse();
            require(QuitAsking && !_pad.Plays, "the question stands with the mouse in hand");
            await press(JoyButton.B);
            require(!QuitAsking && ends.Count == 0, "the first press answers the box that is seen");
            await press(JoyButton.LeftStick);

            // A quick save the game refuses says why in the menu.
            await press(JoyButton.Start);
            _worldResetPending = true;
            try { MainMenuCommand(() => _mainMenu!.Confirm()); } finally { _worldResetPending = false; }
            require(MainMenuOpen && _mainMenu!.Notice is { Length: > 0 }, "a refused quick save leaves the menu and says why");
            await press(JoyButton.Start);

            // The bug report over a question: the pad answers nothing behind it.
            await Presses(JoyButton.Start, JoyButton.DpadDown, JoyButton.A);
            await Until(() => SaveListOpen, "the list to save is open under the report");
            await press(JoyButton.X);
            require(_saveList!.Prompt == AreaSavePrompt.ConfirmDelete, "a save is to be deleted");
            var listed = saves.List().Entries.Count;
            await PadReportAsync(frames);
            require(BugReportOpen, "the bug report is open");
            await Presses(JoyButton.LeftStick, JoyButton.A);
            require(_saveList.Prompt == AreaSavePrompt.ConfirmDelete && saves.List().Entries.Count == listed && _pad.Canvas is not { Visible: true }, "the pad answers no question behind the report");
            EndBugReport("pad smoke");
            await Presses(JoyButton.LeftStick, JoyButton.B, JoyButton.Start);
            require(!SaveListOpen && _mainMenu is null, "after it the question is there again: " + StackText());

            // A load goes the way of the list too.
            await Presses(JoyButton.Start, JoyButton.DpadDown, JoyButton.DpadDown, JoyButton.A);
            require(SaveListOpen && _saveList!.Mode == AreaSaveListMode.Load && _pad.Layers.Prompts(GlyphFamily.Xbox).Any(prompt => prompt.Line == "A Load"), "the list to load is open");
            var session = _areaSession;
            await press(JoyButton.A);
            await Until(() => !SaveListOpen && _mainMenu is null && !ReferenceEquals(session, _areaSession) && !MenuInputBlockedForSmoke, "the save is loaded: " + _quickSaveStatus);
        }
        finally
        {
            if (BugReportOpen) EndBugReport("pad smoke");
            if (SaveListOpen) EndSaveList();
            EndMainMenu("pad smoke"); _quitPanel?.Dismiss(); _hdPackProblemPanel?.CloseView();
            (_saveLibraryForSelfTest, _quitForSelfTest, _hdPackProblemQuitForSelfTest) = (library, wanted, null);
            _quickKeys.Reset();
            if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder, recursive: true);
        }
    }

    // The menu, the options, the list of saves and a question as the player sees them with the pad.
    private async Task PadMenuCapturesAsync(string prefix, Func<int, Task> frames, Func<JoyButton, Task> press, Action<bool, string> require)
    {
        var (library, folder) = (_saveLibraryForSelfTest, ViewerAutomatedStorage.TempFolder("pad-menu-"));
        async Task Shot(string part)
        {
            await frames(2);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            require(image.SavePng($"{prefix}-{part}.png") == Error.Ok, "saved " + part);
        }
        // The same window without the pad's interface.
        async Task Before(string part)
        {
            _gameSettings = _gameSettings with { Control = ControlChoice.Original }; ConfigureControllers();
            await Shot(part + "-before");
            _gameSettings = _gameSettings with { Control = ControlChoice.Gamepad }; ConfigureControllers();
        }
        try
        {
            _saveLibraryForSelfTest = new(folder);
            SaveGame(null, "Before the bridge", CaptureSaveThumbnail(), "pad smoke ");
            await press(JoyButton.Start); await press(JoyButton.A);
            for (long until = 0; _mainMenu is not null && SmokeWaiting(ref until);) await frames(1);
            require(_mainMenu is null, "the quick save of the menu is made");
            await press(JoyButton.Start); await frames(20); await Shot("menu"); await press(JoyButton.DpadDown);
            await press(JoyButton.DpadDown); await press(JoyButton.DpadDown); await press(JoyButton.A); await press(JoyButton.LeftShoulder); await Shot("options-gamepad"); await press(JoyButton.LeftShoulder); await Shot("options"); await Before("options"); await press(JoyButton.LeftStick);
            await press(JoyButton.B); await press(JoyButton.DpadUp); await press(JoyButton.DpadUp); await press(JoyButton.A);
            for (long until = 0; !SaveListOpen && SmokeWaiting(ref until);) await frames(1);
            require(SaveListOpen, "the list of saves is open");
            await Shot("saves");
            await press(JoyButton.X); await Shot("delete"); await Before("delete");
            await press(JoyButton.LeftStick); await press(JoyButton.B); await press(JoyButton.B); await Before("menu");
            await press(JoyButton.LeftStick); await press(JoyButton.Start);
        }
        finally
        {
            if (SaveListOpen) EndSaveList();
            EndMainMenu("pad smoke");
            _saveLibraryForSelfTest = library; _quickKeys.Reset();
            if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder, recursive: true);
        }
    }

    private async Task PadReportAsync(Func<int, Task> frames)
    {
        foreach (var pressed in new[] { true, false }) GetViewport().PushInput(new InputEventKey { Keycode = Key.B, PhysicalKeycode = Key.B, CtrlPressed = true, Pressed = pressed });
        await frames(3);
    }

    private bool MenuInputBlockedForSmoke => _transitionScreen.Covering;

    // Escape's rule: the bag and the trade close, the other windows stay; the map, the trade and a talk get the short menu.
    private async Task PadMenuOverWindowsAsync(Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press)
    {
        foreach (var (mode, open, limited, stays) in new (InterfaceMode, Action, bool, bool)[]
        {
            (InterfaceMode.Inventory, () => OpenInventory(), false, false), (InterfaceMode.Character, OpenSheet, false, true), (InterfaceMode.Logbook, OpenLogbook, false, true),
            (InterfaceMode.WorldMap, OpenWorldMap, true, true), (InterfaceMode.Barter, () => { if (SteamwovenBarter() is { } barter) OpenBarterWindow(barter); }, true, false),
        })
        {
            open(); await frames(2);
            require(WindowOpen(mode), $"{mode} opened: {StackText()}");
            await press(JoyButton.Start);
            require(MainMenuOpen && _mainMenu!.Window == (limited ? AreaMenuWindow.InPlayLimited : AreaMenuWindow.InPlay) && WindowOpen(mode) == stays, $"the menu over {mode}: {_mainMenu?.Window} {StackText()}");
            await press(limited ? JoyButton.B : JoyButton.Start);
            require(!MainMenuOpen && WindowOpen(mode) == stays, $"the menu closed over {mode}: {StackText()}");
            if (stays) await press(JoyButton.B);
            require(!AnyWindowOpen, $"{mode} is closed: {StackText()}");
        }
        if (_companionTemplates.FirstOrDefault(template => template.Home.RuntimeMap == CurrentAreaMap && !SpeakerDead(template.Speaker)) is not { } talker) return;
        _smokeTakesScriptedConversations = true;
        BeginConversation(talker.Speaker);
        AreaSmokeFramesUntilConversation();
        await frames(2);
        require(ConversationOpen, "the talk opened: " + _conversationNotice);
        RequirePadTalk("before the menu", require);
        await press(JoyButton.Start);
        require(MainMenuOpen && _mainMenu!.Window == AreaMenuWindow.InPlayLimited && ConversationOpen, "the short menu lies over the talk");
        await press(JoyButton.Start);
        require(!MainMenuOpen && ConversationOpen, "and the talk is there again");
        RequirePadTalk("after the menu", require);
        EndConversation();
        _floaters?.Bubbles.Remove(AreaConversationState.EntityId(talker.Speaker.Row));
    }
}
