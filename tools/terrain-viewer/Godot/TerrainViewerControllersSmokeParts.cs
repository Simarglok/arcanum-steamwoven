using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerControllers.cs; the game names none of them.
public partial class ViewerToolsApp
{
    internal string PromptStripForSelfTest => _promptShown;

    internal bool PromptStripDrawnForSelfTest => _promptPanel is { Visible: true };

    internal AreaArtTextBlock? PromptArtForSelfTest => _promptArt;

    /// <summary>A pad scheme's pause on the production tick: a window and a target pick stop the world and it goes on at the close, with nothing caught up;
    /// with the mouse in hand, the setting off or the original controls the world runs on.</summary>
    private void RunPadPauseSmoke(Func<long, long> production, Func<bool> paused, Action<bool, string> require)
    {
        var settings = _gameSettings; var clock = 1000.0;
        void Hand(InputEvent input) { ObserveControllerInput(input); clock += .3; SyncControllerPrompts(); }
        void Window(bool stops, string why)
        {
            production(16);
            InventoryKey(Key.I);
            require(InventoryOpen, "I opened the inventory for the pad pause: " + _inventoryStatus);
            var open = WorldMilliseconds();
            for (var i = 0; i < 10; i++) production(16);
            require(paused() == stops && WorldMilliseconds() - open == (stops ? 0 : 160), $"{why}: paused {paused()}, {WorldMilliseconds() - open} ms for ten frames");
            InventoryKey(Key.I);
            production(16);
            require(!InventoryOpen && !paused() && WorldMilliseconds() - open == (stops ? 16 : 176), $"{why}: the close resumes with one frame ({WorldMilliseconds() - open} ms)");
        }
        ResetControllersForSelfTest();
        _controllerClockForSelfTest = () => clock;
        try
        {
            _gameSettings = settings with { Pad = PadScheme.Pointer, Touch = TouchScheme.Off, PadPreferences = PadPreferences.Default };
            Window(false, "a scheme with the mouse in hand");
            Hand(new InputEventJoypadButton { ButtonIndex = JoyButton.A, Pressed = true, Device = MachinePadIdCount });
            Window(true, "scheme B with the pad in hand");
            InventoryKey(Key.I); production(16);
            require(InventoryOpen && paused(), "the open inventory stops the world again");
            var trying = _pickPocketTrying;
            try { _pickPocketTrying = true; production(16); require(!paused(), "a theft under way in its window goes on"); }
            finally { _pickPocketTrying = trying; }
            InventoryKey(Key.I); production(16);
            require(OpenTargetMode(InterfaceMode.SpellTarget), "a target pick opened");
            var pick = WorldMilliseconds();
            for (var i = 0; i < 10; i++) production(16);
            require(paused() && WorldMilliseconds() == pick, "a target pick stops the world");
            require(_interfaceWindows.Close(InterfaceMode.SpellTarget), "the target pick closed");
            production(16);
            require(!paused() && WorldMilliseconds() - pick == 16, "the end of the pick resumes");
            Controllers.RadialOpen = true; production(16);
            require(paused(), "a radial stops the world");
            Controllers.RadialOpen = false; production(16);
            require(!paused(), "the closed radial resumes");
            _gameSettings = _gameSettings with { PadPreferences = new(PauseRealTime: false) }; Controllers.Apply(_gameSettings.Controls);
            Window(false, "the setting off");
            _gameSettings = _gameSettings with { Pad = PadScheme.Off, PadPreferences = PadPreferences.Default }; Controllers.Apply(_gameSettings.Controls);
            Window(false, "the original controls");
        }
        finally { _gameSettings = settings; ResetControllersForSelfTest(); }
        GD.Print("ARC-GPAD-1375 native-smoke pad pause PASS");
    }

    /// <summary>"A Direct" with the pad in hand: B leads back out of each window the original draws and out of each choice of a target, once, and with the mouse in
    /// hand or another scheme the pad's layers take nothing.</summary>
    private void RunPadLayersSmoke(Action<bool, string> require)
    {
        var settings = _gameSettings; var clock = 2000.0; const int pad = MachinePadIdCount;
        void Hand(InputEvent input) { ObserveControllerInput(input); clock += .3; SyncControllerPrompts(); }
        void Button(JoyButton button, bool down) => Hand(new InputEventJoypadButton { ButtonIndex = button, Pressed = down, Device = pad });
        // In the order of the client: the event, its pulse to the original's windows, then the frame of the layers.
        void PressB()
        {
            ObserveControllerInput(new InputEventJoypadButton { ButtonIndex = JoyButton.B, Pressed = true, Device = pad });
            HandleWorldPulse(new(default, default, false, true, false, false, false, false, false, 0, 0, InputMethod.Gamepad, true, "ARC-GPAD-6592 smoke") { SourceDeviceId = pad }, true);
            clock += .3; SyncControllerPrompts();
            Button(JoyButton.B, false);
        }
        ResetControllersForSelfTest();
        _controllerClockForSelfTest = () => clock;
        try
        {
            _gameSettings = settings with { Pad = PadScheme.Direct, Touch = TouchScheme.Off, PadPreferences = PadPreferences.Default }; ConfigureControllers();
            Button(JoyButton.A, true); Button(JoyButton.A, false);
            require(PromptStripForSelfTest.EndsWith("A Direct, unfinished", StringComparison.Ordinal), "the world has no row yet: " + PromptStripForSelfTest);
            (InterfaceMode Mode, bool Active, Action Open)[] windows =
            [
                (InterfaceMode.Inventory, InventoryActive, () => InventoryKey(Key.I)), (InterfaceMode.Character, SheetActive, () => InventoryKey(Key.C)),
                (InterfaceMode.Logbook, LogbookActive, () => InventoryKey(Key.L)), (InterfaceMode.Schematic, SchematicsActive, () => InventoryKey(Key.T)),
                (InterfaceMode.WorldMap, WorldMapActive, () => InventoryKey(Key.W)), (InterfaceMode.Sleep, SleepActive, () => OpenSleep()),
            ];
            var seen = new List<string>();
            foreach (var (mode, active, open) in windows)
            {
                if (!active) continue;
                open(); SyncControllerPrompts();
                require(WindowOpen(mode) && PromptStripForSelfTest == "B Back", $"{mode} is open and names the way back: {StackText()} {PromptStripForSelfTest}");
                PressB();
                require(!WindowOpen(mode), $"B closed {mode}: {StackText()}");
                seen.Add(mode.ToString());
            }
            require(seen.Contains(nameof(InterfaceMode.Inventory)) && seen.Count >= 3, "the windows this map can open: " + string.Join(",", seen));
            // The skill's choice stands for the four: each leaves through CancelTargetModes.
            require(OpenTargetMode(InterfaceMode.SkillTarget), "a choice of a target opened");
            SyncControllerPrompts();
            require(PromptStripForSelfTest == "B Back", "the choice names the way back: " + PromptStripForSelfTest);
            Hand(new InputEventKey { Keycode = Key.Shift, Pressed = true }); PressB();
            require(TargetModeOpen(InterfaceMode.SkillTarget), "the press that takes the pad in hand does not drop the choice");
            OpenMainMenu(MainMenuTexts(_arguments ?? _launchArguments!), AreaMenuWindow.InPlay); SyncControllerPrompts();
            require(MainMenuOpen && TargetModeOpen(InterfaceMode.SkillTarget), "the game menu lies over the choice");
            PressB();
            require(!MainMenuOpen && TargetModeOpen(InterfaceMode.SkillTarget), $"B closes the menu ({!MainMenuOpen}) and leaves the choice behind it: {StackText()}");
            PressB();
            require(!TargetModeOpen(InterfaceMode.SkillTarget), "B drops the choice: " + StackText());
            _gameSettings = _gameSettings with { Pad = PadScheme.Pointer }; ConfigureControllers();
            require(OpenTargetMode(InterfaceMode.SkillTarget), "the choice opened again");
            PressB();
            require(TargetModeOpen(InterfaceMode.SkillTarget), "with another scheme B does there what it did before: nothing");
            CancelTargetModes("pad layers smoke");
            GD.Print("ARC-GPAD-6592 native-smoke pad layers PASS " + string.Join(",", seen));
        }
        finally { _gameSettings = settings; ResetControllersForSelfTest(); }
    }

    /// <summary>A test's end: the foundation (its tracker holds the test clock's times) is made again from the settings at its next use, and no stale strip stays.</summary>
    private void ResetControllersForSelfTest()
    {
        _controllers = null; _controllerClockForSelfTest = null; _padIdentityForSelfTest = null;
        _promptShown = string.Empty; _promptFonts = null; _textFontsForSelfTest = null;
        if (_promptPanel is not null) _promptPanel.Visible = false;
    }
}
