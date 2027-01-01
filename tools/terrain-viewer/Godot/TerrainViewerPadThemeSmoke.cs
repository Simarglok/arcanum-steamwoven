using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // A device whose dark mode the smoke turns on and off.
    private sealed class DeviceForSelfTest : IDeviceTheme
    {
        public bool Tells { get; set; } = true;
        public bool Dark { get; set; }
        public bool Focused => true;
        public Action? Changed { get; private set; }
        public void Watch(Action changed) => Changed = changed;
        public void StopWatching() => Changed = null;
    }

    // The line Theme over the open page Gamepad, with the pad in hand: the next frame has the parts and the colours of the other theme. Then Auto with a device of its own, and with the real one, whose callback stays set until
    // the run ends: a run that does not take it back ends with a crash.
    private async Task PadThemeOverThePageAsync(AreaMainMenuPanel panel, Func<string[]> lines, Func<int, Task> frames, Action<bool, string> require)
    {
        var (device, real, clock) = (new DeviceForSelfTest(), PadKitFiles.Mode, 1000.0);
        PadKitFiles.Mode = new PadThemeMode(device);
        _controllerClockForSelfTest = () => clock;
        _padIdentityForSelfTest = _ => new PadIdentity("Xbox Wireless Controller", "030000005e040000130b000000000000");
        try
        {
            ObserveControllerInput(new InputEventJoypadButton { Device = SimulatedOtherPadId, ButtonIndex = JoyButton.A, Pressed = true });
            clock += .3; await frames(2);
            var line = lines().Length - 1;
            PadKit Kit() => _pad.Canvas!.Parts!.Kit!;
            void Drawn(string theme, string text)
            {
                var (kit, marks) = (Kit(), _pad.Canvas!.Marks);
                require(lines()[line] == "Theme: " + text && kit.Theme == theme && PadKitFiles.Theme == theme, $"{text}: the kit {kit.Theme}, the line {lines()[line]}");
                require(marks.Any(mark => mark.Kind == PadMarkKind.Part) && marks.Where(mark => mark.Kind == PadMarkKind.Sign).ToArray() is { Length: > 0 } signs && signs.All(mark => mark.Colour == kit.Ink("sign") || mark.Colour == kit.Ink("sign.grey")),
                    $"{text}: the prompts are drawn with the parts and the ink of the theme");
            }
            async Task Change(string theme, string text) { panel.ChangeForSelfTest(line, 1); await frames(1); Drawn(theme, text); }
            require(_pad.Canvas is { Visible: true, Parts.Kit: not null }, "the pad in hand has its prompts over the page");
            Drawn(PadThemes.Wood, "Brass and Wood");
            await PadThemePictureAsync("wood", frames, require);
            await Change(PadThemes.Glass, "Dark Glass");
            require(_gameSettingsStore?.Load().PadPreferences.Theme == PadTheme.Glass, "the theme is saved");
            await PadThemePictureAsync("glass", frames, require);
            // By the pad itself: the press is played in the middle of a frame, and that frame is whole already.
            async Task Press(JoyButton button, string theme, string text)
            {
                ObserveControllerInput(new InputEventJoypadButton { Device = SimulatedOtherPadId, ButtonIndex = button, Pressed = true });
                await frames(1); Drawn(theme, text);
                ObserveControllerInput(new InputEventJoypadButton { Device = SimulatedOtherPadId, ButtonIndex = button, Pressed = false });
                clock += .3; await frames(2);
            }
            await Press(JoyButton.DpadLeft, PadThemes.Wood, "Brass and Wood");
            await Press(JoyButton.DpadRight, PadThemes.Glass, "Dark Glass");
            await Change(PadThemes.Wood, AreaOptionsTexts.AutoWood);
            device.Dark = true; await frames(2);
            Drawn(PadThemes.Wood, AreaOptionsTexts.AutoWood);
            device.Changed!(); await frames(1);
            Drawn(PadThemes.Glass, AreaOptionsTexts.AutoGlass);
            await PadThemePictureAsync("auto-glass", frames, require);
            (device.Dark, device.Tells) = (false, false); device.Changed!(); await frames(1);
            Drawn(PadThemes.Wood, AreaOptionsTexts.AutoWood);
            RenderMainMenu();
            require(_mainMenu!.Told == AreaOptionsTexts.AutoUntoldNote, "the notice says that the device does not tell");
            await PadThemePictureAsync("untold", frames, require);
            PadKitFiles.Mode = real; await frames(2);
            require(Kit().Theme == (real.Tells && DisplayServer.IsDarkMode() ? PadThemes.Glass : PadThemes.Wood), $"Auto follows this device: {Kit().Theme}");
            RenderMainMenu();
            await Change(PadThemes.Wood, "Brass and Wood");
            GD.Print($"ARC-GPAD-7029 theme PASS over the open page, device tells={real.Tells}");
        }
        finally { PadKitFiles.Mode = real; }
        ObserveControllerInput(new InputEventKey { Keycode = Godot.Key.A, PhysicalKeycode = Godot.Key.A, Pressed = true });
        clock += .3; await frames(2);
        _controllerClockForSelfTest = null; _padIdentityForSelfTest = null;
    }

    private async Task PadThemePictureAsync(string name, Func<int, Task> frames, Action<bool, string> require)
    {
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_OPTIONS_CAPTURE") is not { Length: > 0 } capture) return;
        await frames(2);
        using var image = GetViewport().GetTexture().GetImage();
        var path = System.IO.Path.ChangeExtension(capture, null) + "-theme-" + name + System.IO.Path.GetExtension(capture);
        require(image.SavePng(path) == Error.Ok, "the picture was saved to " + path);
    }
}
