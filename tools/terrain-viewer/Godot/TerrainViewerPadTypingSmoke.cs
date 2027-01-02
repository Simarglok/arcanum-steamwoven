using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // The letters are drawn over everything, with this text in their field.
    private bool PadTypes(string text) => _pad.Layers.Top is PadTypingPage && _pad.Canvas is { Visible: true, Layer: > 22 } canvas && canvas.Marks.Any(mark => mark.Kind == PadMarkKind.Text && mark.Text == text);

    /// <summary>
    /// The part of the stage "pad" for typing: the name of a save, of a new hero and the note of a map, each with the pad and then with a key of a keyboard into the same field. In both rule modes, with HD on and off, on saves of its own.
    /// </summary>
    private async Task PadTypingAsync(Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<Task> shift, Func<Task> twice)
    {
        var folder = ViewerAutomatedStorage.TempFolder("pad-typing-");
        var library = _saveLibraryForSelfTest;
        _saveLibraryForSelfTest = new(folder);
        async Task On(string key) { _pad.Layers.SetFocus(key); await press(JoyButton.A); }
        // As the machine sends a key; it takes the keyboard in hand.
        async Task Key(Key key, char letter)
        {
            foreach (var pressed in new[] { true, false }) GetViewport().PushInput(new InputEventKey { Keycode = key, PhysicalKeycode = key, Unicode = pressed ? letter : 0, Pressed = pressed });
            await shift();
        }
        try
        {
            foreach (var (hd, rules) in new[] { (true, RuleMode.Steamwoven), (false, RuleMode.Original), (true, RuleMode.Original), (false, RuleMode.Steamwoven) })
            {
                _gameSettings = _gameSettings with { HdInterface = hd }; SyncInterfaceHd();
                require(_areaSession!.SelectRules(rules) != GameSessionDisposition.Rejected, $"the rules {rules} are chosen");
                await frames(3);
                var look = $"typing, {(hd ? "HD" : "Original look")}, rules {rules}";

                await PadSaveListAsync(frames, press, require);
                await press(JoyButton.Y);
                require(PadTypes("|") && _saveList!.Description.Length == 0, $"{look}: the letters lie over the list of saves");
                await press(JoyButton.A); await On(PadTypingPage.Alphabet); await On(PadTypingPage.Place(2, 5)); await press(JoyButton.Y);
                await On(PadTypingPage.Place(2, 5));
                require(_saveList!.Description == "Hр р" && PadTypes("Hр р|"), $"{look}: both alphabets and the space are typed: '{_saveList.Description}'");
                await press(JoyButton.X);
                await Key(Godot.Key.X, 'x');
                require(_saveList.Description == "Hр x" && _pad.Canvas is not { Visible: true } && SaveListOpen, $"{look}: a key types into the same field, and the window of the list is there: '{_saveList.Description}'");
                foreach (var button in new[] { JoyButton.A, JoyButton.B, JoyButton.DpadDown })
                {
                    await shift();
                    await press(button);
                    require(PadTypes("Hр x|") && SaveListOpen, $"{look}: {button}, which takes the pad in hand, only brings the letters back: {StackText()}");
                }
                await On(PadTypingPage.Alphabet); // it stays chosen for the next field
                await press(JoyButton.Start);
                require(SaveListOpen && PadTypes("Hр x|"), $"{look}: the Menu button does nothing here");
                await On(PadTypingPage.Done);
                require(!SaveListOpen && _saveLibraryForSelfTest.List().Entries.Any(entry => entry.Summary?.Description == "Hр x"), $"{look}: Save writes the save with its name: {_quickSaveStatus}");

                await PadHeroNameAsync(frames, require);
                require(PadTypes("|") && !_pad.Layers.Top.Elements().Any(element => element.Id == PadTypingPage.Alphabet), $"{look}: the letters of the hero's name, those its field takes");
                await press(JoyButton.A);
                await Key(Godot.Key.V, 'v');
                require(_mainMenu!.Creation is { TypingName: true } typed && typed.NameText() == "Hv" && _pad.Canvas is not { Visible: true }, $"{look}: a key types into the hero's name: '{_mainMenu.Creation?.NameText()}'");
                var row = _mainMenu.Focus;
                foreach (var button in new[] { JoyButton.B, JoyButton.DpadDown, JoyButton.A })
                {
                    await shift();
                    await press(button);
                    require(PadTypes("Hv|") && _mainMenu.Focus == row, $"{look}: {button} only brings the letters of the hero's name back");
                }
                // The second of two quick presses does not reach the window behind, whose row would open the name anew; a later one does.
                _pad.Layers.SetFocus(PadTypingPage.Done); await frames(2);
                await twice();
                require(_mainMenu.Creation is { TypingName: false } named && named.NameText() == "Hv" && _pad.Layers.Top is not PadTypingPage && _mainMenu.Focus == row, $"{look}: Done ends the typing, and a second quick A does nothing");
                await press(JoyButton.A);
                require(_mainMenu.Creation is { TypingName: true } && PadTypes("|"), $"{look}: an A after the wait opens the name again, empty as a click does: typing {_mainMenu.Creation?.TypingName}, row {_mainMenu.Focus}, name '{_mainMenu.Creation?.NameText()}', top {_pad.Layers.Top.Layer.Id}, refuses {_pad.Layers.RefusesA}");
                await On(PadTypingPage.Done);
                EndMainMenu("pad smoke"); await frames(2);

                var writes = await PadNoteAsync(frames, require);
                require(writes == (rules == RuleMode.Steamwoven), $"{look}: only the Steamwoven rules have a quill: {writes}");
                if (writes)
                {
                    var notes = _worldMapPanel!.ArtView.NotesForSelfTest(_worldMapPanel.ArtView.Kind)!;
                    var count = notes.Count;
                    require(PadTypes("|"), $"{look}: the letters of the note");
                    await press(JoyButton.A);
                    await Key(Godot.Key.H, 'h');
                    require(_mapNote.Text == "Hh" && _worldMapPanel.EditingNote && _pad.Canvas is not { Visible: true }, $"{look}: a key types into the note: '{_mapNote.Text}'");
                    await press(JoyButton.LeftStick);
                    await On(PadTypingPage.Done);
                    require(!_worldMapPanel.EditingNote && notes.Count == count + 1 && notes.Items[^1].Text == "Hh", $"{look}: Done keeps the note");
                    PadQuillPress(); await frames(2);
                    require(PadTypes("Hh|"), $"{look}: the note opens with its text");
                    await press(JoyButton.B);
                    require(!_worldMapPanel.EditingNote && notes.Count == count + 1 && WorldMapOpen, $"{look}: B leaves the note as it was");
                    PadQuillPress(); await frames(2);
                    await press(JoyButton.X); await press(JoyButton.X);
                    await On(PadTypingPage.Done);
                    require(notes.Count == count, $"{look}: an empty note is deleted");
                }
                EndWorldMapForPadSmoke(); await frames(2);
                require(!AnyWindowOpen && !MainMenuOpen, $"{look}: nothing is left open: {StackText()}");
            }
        }
        finally
        {
            EndWorldMapForPadSmoke();
            if (SaveListOpen) EndSaveList();
            EndMainMenu("pad smoke");
            _saveLibraryForSelfTest = library; _quickKeys.Reset();
            if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder, recursive: true);
        }
    }

    // The list to save, on the row of the new save.
    private async Task PadSaveListAsync(Func<int, Task> frames, Func<JoyButton, Task> press, Action<bool, string> require)
    {
        await press(JoyButton.Start); await press(JoyButton.DpadDown); await press(JoyButton.A);
        for (long until = 0; !SaveListOpen && SmokeWaiting(ref until);) await frames(1);
        require(SaveListOpen, "the list to save is open");
        SaveListCommand(() => { _saveList!.Select(0); return AreaSaveCommand.Nothing; }); await frames(2);
    }

    // The window of a new character, with its name being typed.
    private async Task PadHeroNameAsync(Func<int, Task> frames, Action<bool, string> require)
    {
        OpenMainMenu(MainMenuTexts(_arguments ?? _launchArguments!)); await frames(2);
        foreach (var letter in new[] { 10, 50, 421 })
        {
            var menu = _mainMenu!;
            MainMenuCommand(() => menu.Activate(Enumerable.Range(0, menu.Shown.Count).First(i => menu.Shown[i].Message == letter)));
            await frames(1);
        }
        for (long until = 0; _mainMenu!.Window != AreaMenuWindow.NewCharacter && SmokeWaiting(ref until);) await frames(1);
        require(_mainMenu.Window == AreaMenuWindow.NewCharacter, "the window of a new character is open: " + _mainMenu.Notice);
        // The window's own focus on the row of the name, where a press of A opens it.
        for (var i = 0; i < 10 && _mainMenu.CreationRow != AreaNewCharacterRow.Name; i++) MainMenuCommand(() => { _mainMenu.Move(1); return AreaMenuCommand.Nothing; });
        require(_mainMenu.CreationRow == AreaNewCharacterRow.Name, "the row of the name has the focus: " + _mainMenu.CreationRow);
        MainMenuCommand(() => { _mainMenu.BeginName(); return AreaMenuCommand.Nothing; }); await frames(2);
    }

    // A new note on the open map; false where the rules or the window know no quill.
    private async Task<bool> PadNoteAsync(Func<int, Task> frames, Action<bool, string> require)
    {
        OpenWorldMap();
        for (long until = 0; !WorldMapOpen && SmokeWaiting(ref until);) await frames(1);
        await frames(2);
        require(WorldMapOpen, "the map is open: " + StackText());
        PadQuillPress(); await frames(2);
        if (_worldMapPanel is { EditingNote: true }) return true;
        GD.Print($"ARC-GPAD-6623 pad typing: no note here, rules {_areaSession!.Rules.Mode}, quill {_worldMapPanel?.QuillActive}");
        return false;
    }

    private void PadQuillPress()
    {
        if (!_worldMapPanel!.QuillActive && !_worldMapPanel.ToggleQuill()) return;
        var view = _worldMapPanel.ArtView;
        foreach (var pressed in new[] { true, false }) view.LeftForSelfTest(new(400, 240), pressed);
    }

    private void EndWorldMapForPadSmoke() { if (WorldMapOpen) CloseWorldMapByPlayer(); }

    // The letters over each of the three fields, and the same windows without the pad's interface.
    private async Task PadTypingCapturesAsync(string prefix, Func<int, Task> frames, Func<JoyButton, Task> press, Action<bool, string> require)
    {
        var (library, folder) = (_saveLibraryForSelfTest, ViewerAutomatedStorage.TempFolder("pad-typing-"));
        async Task Shot(string part)
        {
            foreach (var (scheme, name) in new[] { (ControlChoice.Original, "-before"), (ControlChoice.Gamepad, "") })
            {
                _gameSettings = _gameSettings with { Control = scheme }; ConfigureControllers();
                await frames(2);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var image = GetViewport().GetTexture().GetImage();
                require(image.SavePng($"{prefix}-typing-{part}{name}.png") == Error.Ok, "saved " + part);
            }
        }
        void Type(string text) { var field = (IPadPage)_pad.Layers.Top; foreach (var letter in text) field.Do(letter == ' ' ? PadTypingPage.Space : PadTypingPage.Press, field.Elements().FirstOrDefault(key => key.Text == letter.ToString())?.Id); }
        try
        {
            _saveLibraryForSelfTest = new(folder);
            SaveGame(null, "Before the bridge", CaptureSaveThumbnail(), "pad smoke ");
            await PadSaveListAsync(frames, press, require);
            await Shot("saves"); await press(JoyButton.Y); Type("Tarant"); await Shot("save-latin");
            _pad.Layers.Top.Do(PadTypingPage.Press, PadTypingPage.Alphabet); Type(" мост"); await Shot("save-cyrillic");
            _pad.Layers.Top.Do(PadTypingPage.Press, PadTypingPage.Alphabet); // for the next size
            EndSaveList(); EndMainMenu("pad smoke");
            await PadHeroNameAsync(frames, require); Type("Virginia"); await Shot("hero"); EndMainMenu("pad smoke");
            if (await PadNoteAsync(frames, require)) { Type("Mill"); await Shot("note"); _pad.Layers.Top.GoBack(); }
        }
        finally
        {
            EndWorldMapForPadSmoke();
            if (SaveListOpen) EndSaveList();
            EndMainMenu("pad smoke");
            _saveLibraryForSelfTest = library; _quickKeys.Reset();
            if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder, recursive: true);
        }
    }
}
