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
            _gameSettings = settings with { Control = ControlChoice.Gamepad, PadPreferences = PadPreferences.Default };
            Window(false, "the mouse in hand");
            Hand(new InputEventJoypadButton { ButtonIndex = JoyButton.A, Pressed = true, Device = MachinePadIdCount });
            Window(true, "the pad in hand");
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
            _gameSettings = _gameSettings with { PadPreferences = new(PauseRealTime: false) }; Controllers.Apply(_gameSettings.Controls);
            Window(false, "the setting off");
            _gameSettings = _gameSettings with { Control = ControlChoice.Original, PadPreferences = PadPreferences.Default }; Controllers.Apply(_gameSettings.Controls);
            Window(false, "the original's windows with the pad in hand");
        }
        finally { _gameSettings = settings; ResetControllersForSelfTest(); }
        GD.Print("ARC-GPAD-1375 native-smoke pad pause PASS");
    }

    /// <summary>A test of the way a pad drives the original's windows, the palette and the zoom: the line Controls keeps them.</summary>
    internal void OriginalWindowsForSelfTest() { _gameSettings = _gameSettings with { Control = ControlChoice.Original }; ConfigureControllers(); }

    /// <summary>A test's end: the foundation (its tracker holds the test clock's times) is made again from the settings at its next use, and no stale strip stays.</summary>
    private void ResetControllersForSelfTest()
    {
        _controllers = null; _controllerClockForSelfTest = null; _padIdentityForSelfTest = null;
        _promptShown = string.Empty; _promptFonts = null; _textFontsForSelfTest = null;
        if (_promptPanel is not null) _promptPanel.Visible = false;
    }
}
