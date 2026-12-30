using Arcanum.Data.Hd;
using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// The launcher's tab "HD effects", with HD On: every row saves its own setting at once and shows it, the rows of a glow that is off take no choice, the defaults button resets this tab alone, nothing
    /// is cut at 1280x800, the keys, the gamepad's cross and the mouse reach every control, and HD Off takes the tab away. Without a kit the sample is left out. (ARC-UI-6538)
    /// </summary>
    private async Task LauncherEffectsForSelfTest(string settingsPath, Action<bool, string> require)
    {
        var panel = _launcherPanel!; var (pages, page) = (panel._pages, panel._effects);
        HdEffects Stored() => new GameSettingsStore(false).Load().HdEffects;
        Button Named(string name) => (Button)panel._contents.FindChild(name, true, false);
        async Task Press(string name) { Named(name).EmitSignal(BaseButton.SignalName.Pressed); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        require(Named("TabSettings").IsVisibleInTree() && Named("TabHdEffects").IsVisibleInTree() && pages.Shown == 0 && !page.Visible, "HD On offers the tab, the settings page shows");
        require(Stored() == HdEffects.Defaults, "the effects are at their defaults");
        await Press("TabHdEffects");
        require(pages.Shown == 1 && page.IsVisibleInTree() && !panel._rules.IsVisibleInTree() && Named("Play").IsVisibleInTree(), "the tab turns the page, Play stays");
        require(page.Sample is not { Visible: true } && Named("Strength1").Disabled && Named("Smooth0").Disabled && !Named("GroundLight1").Disabled, "no sample without a kit; the rows of a glow that is off take no choice");
        await Press("Glow1");
        require(Stored() == HdEffects.Defaults with { Glow = true } && StripGlow.On && !Named("Strength1").Disabled && Named("Strength1").ButtonPressed, "the glow is on at Medium");
        var expected = HdEffects.Defaults with { Glow = true };
        foreach (var (name, next) in new (string, Func<HdEffects, HdEffects>)[]
                 {
                     ("Strength2", e => e with { Strength = StripGlowStrength.Strong }), ("Lamps0", e => e with { Lamps = false }), ("Health0", e => e with { HealthColumn = false }),
                     ("Fatigue0", e => e with { FatigueColumn = false }), ("Smooth0", e => e with { SmoothLevels = false }), ("GroundLight1", e => e with { GroundLight = RelitLook.Softer }),
                     ("ObjectLight2", e => e with { ObjectLight = RelitLook.Brighter }), ("PeopleLight1", e => e with { PeopleLight = RelitLook.Softer }),
                 })
        {
            await Press(name); expected = next(expected);
            require(Stored() == expected && Named(name).ButtonPressed && StripGlow.Effects == expected, $"{name} is saved at once and shown: {Stored()}");
        }
        require(System.IO.File.ReadAllText(settingsPath).Contains("strip glow strength=strong", StringComparison.Ordinal), "the lines are in the one settings file");
        await LauncherReachForSelfTest(require);
        await LauncherPadForSelfTest(require);
        var others = new GameSettingsStore(false).Load() with { HdEffects = HdEffects.Defaults };
        await Press("EffectsDefaults");
        require(new GameSettingsStore(false).Load() == others, "Back to defaults resets this tab alone");
        await Press("Glow1");
        panel.HdForSelfTest(false);
        require(pages.Shown == 0 && !Named("TabHdEffects").IsVisibleInTree() && !Named("TabSettings").IsVisibleInTree() && panel._rules.IsVisibleInTree(), "HD Off takes the tab away and shows the settings");
        require(!StripGlow.On && !InterfaceHd.Enabled && InterfaceHd.Pack is null && Stored().Glow, "and turns the glow off without losing the setting");
        panel.HdForSelfTest(true);
        await Press("TabHdEffects"); await Press("EffectsDefaults"); await Press("TabSettings");
        GD.Print("ARC-UI-6538 self-test launcher tab PASS rows saved, defaults, reach, HD Off");
    }

    /// <summary>B, LB and RB on the launcher screen, the line of the buttons under it, and the focus that is never lost.</summary>
    private async Task LauncherPadForSelfTest(Action<bool, string> require)
    {
        var (panel, viewport) = (_launcherPanel!, (SubViewport)GetViewport());
        var (hand, was) = (panel.Pad, viewport.Size);
        viewport.Size = new(1280, 800);
        for (var frame = 0; frame < 4; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        async Task Press(JoyButton button)
        {
            foreach (var down in new[] { true, false }) { viewport.PushInput(new InputEventJoypadButton { ButtonIndex = button, Pressed = down, Device = SimulatedPadId }); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        }
        string Focus() => viewport.GuiGetFocusOwner()?.Name.ToString() ?? "none";
        Control Named(string name) => (Control)panel._contents.FindChild(name, true, false);
        panel.Pad = () => null; await Press(JoyButton.DpadDown);
        require(!panel._padLine.Visible, "with the mouse in hand no button is named");
        panel.Pad = () => Arcanum.Input.GlyphFamily.Xbox;
        panel._pages.Turn(0);
        Named("Play").GrabFocus(); await Press(JoyButton.RightShoulder);
        require(panel._pages.Shown == 1 && Focus() == "TabHdEffects" && panel._padLine.Text == "A Choose   B Back   LB RB Pages", $"RB turns the page: {panel._pages.Shown}, {Focus()}, {panel._padLine.Text}");
        viewport.GuiReleaseFocus(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        require(Focus() != "none", "the focus is never lost");
        await Press(JoyButton.B);
        require(panel._pages.Shown == 0, "B leads back to the first page");
        await Press(JoyButton.B); await Press(JoyButton.B);
        require(Focus() == "Quit" && panel.IsOpen, "then to Quit, which it does not press: " + Focus());
        Named("ChooseFolder").GrabFocus(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        require(panel._padLine.Text.Contains("takes no gamepad", StringComparison.Ordinal), "the window of the system is told: " + panel._padLine.Text);
        var archive = panel.HdArchive;
        panel.HdArchive = new LauncherHdArchiveScreen(false);
        foreach (var name in new[] { "HdPack2", "HdArchive", "HdArchiveFolderChoose" })
        {
            Named(name).GrabFocus(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            require(Focus() == name && panel._padLine.Text.EndsWith("a mouse there.", StringComparison.Ordinal), $"the windows of the HD rows are told as well: {Focus()}, {panel._padLine.Text}");
        }
        // With a newer archive found the button installs that one and opens no window.
        var watched = System.IO.Path.GetTempPath();
        var found = new LauncherHdArchiveScreen(false);
        found.Look(watched);
        found.Looked(new(HdArchiveLookStatus.Newer, System.IO.Path.Combine(watched, "steamwoven-hd.zip"), new(new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero), "p", new('0', 64), null, new('0', 64), 1, 1), null, HdFilePlace.Here));
        panel.HdArchive = found;
        Named("HdArchive").GrabFocus(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        require(found.Offer is not null && Focus() == "HdArchive" && panel._padLine.Text.StartsWith("A Choose", StringComparison.Ordinal), $"the install of a found archive opens no window: {Focus()}, {panel._padLine.Text}");
        panel.HdArchive = new LauncherHdArchiveScreen(false);
        panel.HdArchive.Begin(); panel.HdArchive = panel.HdArchive; await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        require(Focus() == "HdArchive" && panel._padLine.Text.StartsWith("A Choose", StringComparison.Ordinal), $"the button that cancels an install opens no window: {Focus()}, {panel._padLine.Text}");
        Named("Quit").GrabFocus(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        require(panel._padLine.Text.Contains("B To Cancel", StringComparison.Ordinal), "while an archive is unpacked B is named for its Cancel: " + panel._padLine.Text);
        await Press(JoyButton.B);
        require(Focus() == "HdArchive", "and leads there, not to Quit: " + Focus());
        panel.HdArchive = archive;
        Named("ChooseFolder").GrabFocus(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var build = ((Control)panel._padLine.GetParent().FindChild("BuildInfo", true, false)).GetGlobalRect();
        require(!panel._padLine.GetGlobalRect().Intersects(build), $"the line leaves the build's name free: {panel._padLine.GetGlobalRect()}, {build}");
        Named("InstallFromSteam").GrabFocus(); await Press(JoyButton.A);
        require(panel._steamGuide.Visible, "A opens the steps for Steam");
        await Press(JoyButton.B);
        require(!panel._steamGuide.Visible && Focus() == "InstallFromSteam", "B closes them: " + Focus());
        panel._screen.GrabFocus(); await Press(JoyButton.A);
        require(panel._screen.GetPopup().Visible, "A opens a list");
        await Press(JoyButton.B);
        require(!panel._screen.GetPopup().Visible && Focus() == "HdScreen" && panel._pages.Shown == 0, "B closes the list and does nothing else: " + Focus());
        var (line, size) = (panel._padLine.GetGlobalRect(), viewport.GetVisibleRect().Size);
        require(line.Position.X >= 0 && line.End.X <= size.X && line.End.Y <= size.Y && !line.Intersects(panel._panel.GetGlobalRect()), $"the line lies under the panel, whole: {line}, panel {panel._panel.GetGlobalRect()}");
        (panel.Pad, viewport.Size) = (hand, was);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GD.Print("self-test launcher pad PASS B, pages, lists, prompts, focus");
    }

    /// <summary>At 1280x800 nothing of the shown page is cut, and from the tab every control on the screen that takes a choice is reached with the arrows (the gamepad's cross) and with Tab, and lies under its own pointer.</summary>
    private async Task LauncherReachForSelfTest(Action<bool, string> require)
    {
        var (panel, viewport) = (_launcherPanel!, (SubViewport)GetViewport());
        var was = viewport.Size;
        viewport.Size = new(1280, 800);
        for (var frame = 0; frame < 4; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var layout = panel.LayoutForSelfTest();
        require(layout.Content.X <= layout.View.X && layout.Content.Y <= layout.View.Y, $"the page is not cut at 1280x800: lines {layout.Content}, shown {layout.View}");
        var controls = panel._contents.FindChildren("*", "BaseButton", true, false).OfType<BaseButton>().Where(control => control.IsVisibleInTree() && !control.Disabled).ToHashSet<Control>();
        foreach (var arrows in new[] { true, false })
        {
            var (seen, open) = (new HashSet<Control>(), new Queue<Control>([controls.First(control => control is Button { ButtonPressed: true } && control.Name.ToString().StartsWith("Tab", StringComparison.Ordinal))]));
            while (open.TryDequeue(out var at))
            {
                if (!seen.Add(at)) continue;
                Control?[] next = arrows ? [at.FindValidFocusNeighbor(Side.Left), at.FindValidFocusNeighbor(Side.Top), at.FindValidFocusNeighbor(Side.Right), at.FindValidFocusNeighbor(Side.Bottom)] : [at.FindNextValidFocus()];
                foreach (var control in next) if (control is not null) open.Enqueue(control);
            }
            require(controls.IsSubsetOf(seen), (arrows ? "the arrows" : "Tab") + " do not reach " + string.Join(", ", controls.Except(seen).Select(control => control.Name)));
        }
        foreach (var control in controls)
        {
            var middle = control.GetGlobalRect().GetCenter();
            viewport.PushInput(new InputEventMouseMotion { Position = middle, GlobalPosition = middle }, true);
            require(viewport.GuiGetHoveredControl() == control, $"the pointer reaches {control.Name}, not {viewport.GuiGetHoveredControl()?.Name}");
        }
        viewport.Size = was;
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    /// <summary>
    /// The tab "HD effects" over the player's game folder. With a kit (ARC_STEAMWOVEN_KIT) the live sample shows, its light grows with the strength, a part switched off gives none, and with the glow off the
    /// strip is the kit's own. With ARC_LAUNCHER_EFFECTS_SHOTS=DIR the pages are saved at 1280x800 and 1920x1080. (ARC-UI-6538)
    /// </summary>
    private async Task LauncherEffectsSmokeAsync(Action<bool, string> require)
    {
        var (panel, window) = (_launcherPanel!, GetWindow());
        var (saved, scale) = (_gameSettings, (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize));
        var folder = System.Environment.GetEnvironmentVariable("ARC_LAUNCHER_EFFECTS_SHOTS");
        async Task Frames(int count) { for (var i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw); }
        async Task Shot(string name)
        {
            if (folder is not { Length: > 0 }) return;
            await Frames(3);
            using var image = GetViewport().GetTexture().GetImage();
            System.IO.Directory.CreateDirectory(folder);
            require(image.SavePng(System.IO.Path.Combine(folder, $"{name}-{image.GetWidth()}x{image.GetHeight()}.png")) == Error.Ok, "a picture of the launcher is saved");
        }
        async Task Effects(HdEffects effects) { _gameSettings = _gameSettings with { HdEffects = effects }; panel.HdForSelfTest(true); if (panel._effects.Sample is { Visible: true } sample) { sample._turn = 0; sample.Turn(atOnce: true); } await Frames(6); }
        byte[] Sample() { using var image = panel._effects.Sample!._picture.GetTexture().GetImage(); return image.GetData(); }
        var glow = HdEffects.Defaults with { Glow = true };
        try
        {
            foreach (var wanted in folder is { Length: > 0 } ? new Vector2I[] { new(1280, 800), new(1920, 1080) } : [new(1280, 800)])
            {
                // The asked size on any monitor.
                (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize) = (Window.ContentScaleModeEnum.Viewport, Window.ContentScaleAspectEnum.Ignore, wanted);
                await Frames(10);
                panel._pages.Turn(0);
                panel.HdForSelfTest(false);
                await Shot("hd-off");
                await Effects(HdEffects.Defaults);
                await Shot("settings");
                if (folder is { Length: > 0 })
                {
                    var hand = panel.Pad; panel.Pad = () => Arcanum.Input.GlyphFamily.Xbox;
                    await Shot("pad");
                    ((Control)panel._contents.FindChild("ChooseFolder", true, false)).GrabFocus();
                    await Shot("pad-folder");
                    panel.Pad = hand;
                }
                panel._pages.Turn(1);
                require(panel._pages.Shown == 1, "the tab opens");
                if (SteamwovenKitStore.Root is null) { require(panel._effects.Sample is not { Visible: true }, "no sample without a kit"); await Shot("effects-no-kit"); continue; }
                for (long until = 0; panel._effects.Sample is not { Visible: true } && SmokeWaiting(ref until);) await Frames(1);
                require(panel._effects.Sample is { Visible: true }, "the sample shows over the kit and the game's art");
                await Frames(3);
                var (_, content, view) = panel.LayoutForSelfTest();
                require(content.X <= view.X && content.Y <= view.Y, $"the tab with its sample is not cut at {wanted}: lines {content}, shown {view}");
                for (long until = 0; InterfaceHd.DirectPending > 0 && SmokeWaiting(ref until);) await Frames(1);
                await Effects(HdEffects.Defaults);
                var off = Sample();
                await Shot("effects-off");
                double before = 0;
                foreach (var strength in Enum.GetValues<StripGlowStrength>())
                {
                    await Effects(glow with { Strength = strength });
                    var light = Sample().Zip(off, (lit, dark) => (double)Math.Max(lit - dark, 0)).Sum();
                    require(light > before, $"the sample is lit more at {strength}: {light} after {before}");
                    before = light;
                    await Shot("effects-" + strength.ToString().ToLowerInvariant());
                }
                await Effects(glow with { Lamps = false, HealthColumn = false, FatigueColumn = false });
                require(Sample().AsSpan().SequenceEqual(off), "a glow with no part on is the strip without light");
                // A game folder that became ready while the tab is open (the end of an install): the next state of the screen brings the sample.
                var sample = panel._effects.Sample!;
                sample.Show(null);
                require(!sample.Visible, "no sample without a game folder");
                panel.Render(_launcher!);
                for (long until = 0; !sample.Visible && SmokeWaiting(ref until);) await Frames(1);
                require(sample.Visible, "the sample comes with the folder");
            }
        }
        finally
        {
            (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize) = scale;
            _gameSettings = saved with { HdInterface = !saved.HdInterface };
            panel._pages.Turn(0);
            panel.HdForSelfTest(saved.HdInterface);
        }
        GD.Print($"ARC-UI-6538 native-smoke launcher effects PASS kit={SteamwovenKitStore.Root is not null}");
    }
}
