using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Launcher;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// The launcher's page "HD effects", with HD On: every line saves its own setting at once and shows it, the lines of a glow that is off take no choice and say why, the way back to the defaults resets this page alone, and HD
    /// Off closes the page. Without a kit the sample is left out. That all is reached and whole is the matter of <c>LauncherScreenForSelfTest</c>. (ARC-UI-6538, ARC-UI-6745)
    /// </summary>
    private async Task LauncherEffectsForSelfTest(string settingsPath, Action<bool, string> require)
    {
        const LauncherPage page = LauncherPage.HdEffects;
        var panel = _launcherPanel!;
        HdEffects Stored() => new GameSettingsStore(false).Load().HdEffects;
        LauncherLine Line(LauncherLineId id) => LauncherModel.Page(page, panel.State!).Line(new(id))!;
        async Task Take(LauncherLineId id, int at) { panel.TakeForSelfTest(page, id, at); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        void Defaults() => panel.PressLineForSelfTest(page, LauncherLineId.EffectsDefaults);
        require(Stored() == HdEffects.Defaults, "the effects are at their defaults");
        panel.PressLineForSelfTest(LauncherPage.Hd, LauncherLineId.HdEffects);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        require(panel.Shows(page) && panel._view.Row(new(LauncherSpot.Line, Line: new(LauncherLineId.Glow))) is not null, "the line of the page HD opens it");
        require(Line(LauncherLineId.Glow).Chosen == 1 && Line(LauncherLineId.Animation).Chosen == 1 && Line(LauncherLineId.Boiling) is { Refused: "", Value: "100 %" }, "the glow and the animation are on by default");
        await Take(LauncherLineId.Glow, 0);
        require(panel._view._aside is { Visible: false, Strip: not { Visible: true } } && Line(LauncherLineId.GlowStrength).Refused == "Needs the glow On." && Line(LauncherLineId.SmoothLevels).Refused.Length > 0 && Line(LauncherLineId.GroundLight).Refused == "",
            "no sample without a kit; the lines of a glow that is off take no choice");
        await Take(LauncherLineId.Glow, 1);
        require(Stored() == HdEffects.Defaults with { Glow = true } && StripGlow.On && Line(LauncherLineId.GlowStrength) is { Refused: "", Value: "Medium" }, "the glow is on at Medium");
        var expected = HdEffects.Defaults with { Glow = true };
        foreach (var (id, at, next) in new (LauncherLineId, int, Func<HdEffects, HdEffects>)[]
                 {
                     (LauncherLineId.GlowStrength, 2, e => e with { Strength = StripGlowStrength.Strong }), (LauncherLineId.GlowLamps, 0, e => e with { Lamps = false }), (LauncherLineId.GlowHealth, 0, e => e with { HealthColumn = false }),
                     (LauncherLineId.GlowFatigue, 0, e => e with { FatigueColumn = false }), (LauncherLineId.SmoothLevels, 0, e => e with { SmoothLevels = false }), (LauncherLineId.Liquid, 1, e => e with { Liquid = 25 }),
                     (LauncherLineId.Boiling, 6, e => e with { Boiling = 150 }), (LauncherLineId.LampFlicker, 0, e => e with { LampFlicker = 0 }), (LauncherLineId.Current, 3, e => e with { Current = 75 }), (LauncherLineId.Animation, 0, e => e with { Animation = false }),
                     (LauncherLineId.GroundLight, 1, e => e with { GroundLight = RelitLook.Softer }),
                     (LauncherLineId.ObjectLight, 2, e => e with { ObjectLight = RelitLook.Brighter }), (LauncherLineId.PeopleLight, 1, e => e with { PeopleLight = RelitLook.Softer }),
                 })
        {
            await Take(id, at); expected = next(expected);
            require(Stored() == expected && Line(id).Chosen == at && StripGlow.Effects == expected, $"{id} is saved at once and shown: {Stored()}");
        }
        require(Line(LauncherLineId.Liquid).Refused == "Needs the animation On.", "a strip that stands still takes no strength of a movement");
        require(System.IO.File.ReadAllText(settingsPath).Contains("strip glow strength=strong", StringComparison.Ordinal), "the lines are in the one settings file");
        await LauncherFitsForSelfTest(panel, "the HD effects", require, pages: [page]);
        await LauncherFoldersForSelfTest(require);
        var others = new GameSettingsStore(false).Load() with { HdEffects = HdEffects.Defaults };
        Defaults();
        require(new GameSettingsStore(false).Load() == others, "Back to defaults resets this page alone");
        await Take(LauncherLineId.Glow, 1);
        panel.Open(LauncherPage.Hd);
        panel.HdForSelfTest(false);
        panel.PressLineForSelfTest(LauncherPage.Hd, LauncherLineId.HdEffects);
        require(panel.PageShown == LauncherPage.Hd, "with HD Off the line opens nothing");
        require(!StripGlow.On && !InterfaceHd.Enabled && InterfaceHd.Pack is null && Stored().Glow, "and turns the glow off without losing the setting");
        panel.HdForSelfTest(true);
        Defaults(); panel.Open(LauncherPage.Play);
        GD.Print("ARC-UI-6538 self-test launcher effects PASS lines saved, defaults, HD Off");
    }

    /// <summary>
    /// The page "HD effects" over the player's game folder. With a kit (ARC_STEAMWOVEN_KIT) the live sample shows, its light grows with the strength, a part switched off gives none, and with the glow off the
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
        async Task Effects(HdEffects effects) { _gameSettings = _gameSettings with { HdEffects = effects }; panel.HdForSelfTest(true); if (panel._view._aside.Strip is { Visible: true } sample) { sample._turn = 0; sample.Turn(atOnce: true); } await Frames(6); }
        byte[] Sample() { using var image = panel._view._aside.Strip!._picture.GetTexture().GetImage(); return image.GetData(); }
        var glow = HdEffects.Defaults with { Animation = false };
        var time = 0.0;
        try
        {
            foreach (var wanted in folder is { Length: > 0 } ? new Vector2I[] { new(1280, 800), new(1920, 1080) } : [new(1280, 800)])
            {
                // The asked size on any monitor.
                (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize) = (Window.ContentScaleModeEnum.Viewport, Window.ContentScaleAspectEnum.Ignore, wanted);
                await Frames(10);
                panel.Open(LauncherPage.Play);
                panel.HdForSelfTest(false);
                await Shot("hd-off");
                await Effects(HdEffects.Defaults with { Glow = false });
                panel.Open(LauncherPage.HdEffects);
                require(panel.PageShown == LauncherPage.HdEffects, "the page opens");
                if (SteamwovenKitStore.Root is null) { require(panel._view._aside.Strip is not { Visible: true }, "no sample without a kit"); await Shot("effects-no-kit"); continue; }
                for (long until = 0; panel._view._aside.Strip is not { Visible: true } && SmokeWaiting(ref until);) await Frames(1);
                require(panel._view._aside.Strip is { Visible: true }, "the sample shows over the kit and the game's art");
                await Frames(3);
                var (sample, box) = (panel._view._aside.Strip!.GetGlobalRect(), panel._view._aside.GetGlobalRect());
                require(sample.Size.Y > 100 && box.Encloses(sample) && ((Control)panel._view.FindChild("DetailsPanel", true, false)).GetGlobalRect().Encloses(box), $"the sample is whole beside the list at {wanted}: {sample} in {box}");
                for (long until = 0; InterfaceHd.DirectPending > 0 && SmokeWaiting(ref until);) await Frames(1);
                await Effects(HdEffects.Defaults with { Glow = false });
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
                // The moving sample, at a clock of the check's own: it moves, and one round shows a gain with a new lamp and a column that runs out.
                StripGlow.Clock = () => time;
                await Effects(HdEffects.Defaults);
                var still = Sample();
                await Frames(3);
                require(Sample().AsSpan().SequenceEqual(still), "the same time is the same sample");
                time += 1.3;
                await Frames(3);
                require(!Sample().AsSpan().SequenceEqual(still), "the sample moves");
                await Shot("effects-alive");
                if (System.Environment.GetEnvironmentVariable("ARC_LAUNCHER_STRIP_FRAMES") is { Length: > 0 } clip && wanted.X == 1920)
                {
                    // One round of the sample, stepped by hand at 20 frames a second.
                    System.IO.Directory.CreateDirectory(clip);
                    var stepped = panel._view._aside.Strip!;
                    Node[] nodes = [stepped, stepped._health, stepped._fatigue];
                    await Effects(HdEffects.Defaults);
                    for (var frame = 0; frame < 232; frame++)
                    {
                        foreach (var node in nodes) { node._Process(0.05); node.SetProcess(false); }
                        time += 0.05;
                        await Frames(2);
                        using var image = GetViewport().GetTexture().GetImage();
                        using var part = image.GetRegion(new Rect2I((Vector2I)stepped.GetGlobalRect().Position.Round(), (Vector2I)stepped.GetGlobalRect().Size.Round()));
                        require(part.SavePng(System.IO.Path.Combine(clip, $"sample-{frame:000}.png")) == Error.Ok, "a frame of the sample is saved");
                    }
                    stepped.SetProcess(true);
                }
                StripGlow.Clock = null;
                // A game folder that became ready while the tab is open (the end of an install): the next state of the screen brings the sample.
                var strip = panel._view._aside.Strip!;
                strip.Show(null);
                require(!strip.Visible, "no sample without a game folder");
                panel.Render(_launcher!);
                for (long until = 0; !strip.Visible && SmokeWaiting(ref until);) await Frames(1);
                require(strip.Visible, "the sample comes with the folder");
            }
        }
        finally
        {
            StripGlow.Clock = null;
            (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize) = scale;
            _gameSettings = saved with { HdInterface = !saved.HdInterface };
            panel.Open(LauncherPage.Play);
            panel.HdForSelfTest(saved.HdInterface);
        }
        GD.Print($"ARC-UI-6538 native-smoke launcher effects PASS kit={SteamwovenKitStore.Root is not null}");
    }
}
