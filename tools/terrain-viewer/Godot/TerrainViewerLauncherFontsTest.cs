using Arcanum.Presentation;
using Arcanum.Session.Launcher;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// The launcher's tab "HD fonts", with HD On and no pack: nine rows, each with the fonts whose files are here and nothing of a pack; a choice is stored at once and outlives Reset settings, a stored font that is missing
    /// shows what stands in for it, the defaults button resets this tab alone, nothing is cut at 1280x800 and every control is reached. (ARC-UI-6532)
    /// </summary>
    private async Task LauncherFontsForSelfTest(Action<bool, string> require)
    {
        var panel = _launcherPanel!; var (pages, page) = (panel._pages, panel._fonts);
        Button Named(string name) => (Button)panel._contents.FindChild(name, true, false);
        OptionButton List(int art) => (OptionButton)Named("HdFont" + art);
        async Task Press(string name) { Named(name).EmitSignal(BaseButton.SignalName.Pressed); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        void Choose(OptionButton list, string font)
        {
            var at = Enumerable.Range(0, list.ItemCount).Single(index => list.GetItemText(index) == font);
            list.Select(at); list.EmitSignal(OptionButton.SignalName.ItemSelected, at);
        }
        var before = _launcher!.Settings;
        require(Named("TabHdFonts").IsVisibleInTree(), "HD On offers the tab");
        await Press("TabHdFonts");
        require(pages.Shown == 2 && page.IsVisibleInTree() && Named("Play").IsVisibleInTree(), "the tab turns the page, Play stays");
        require(panel._contents.FindChildren("HdTextFont", "OptionButton", true, false).Count == 1 && page._text.IsVisibleInTree(), "the general text has its one list here");
        require(page.TextsOffered.SequenceEqual([.. AreaHdTextFontSpec.All.Select(spec => spec.Choice), HdTextFontChoice.OriginalFont]), "the general text has every face with a file and, without a pack, no redrawn one");
        foreach (var place in AreaHdFontPlaces.Standard)
        {
            // Without a pack only the project's own fonts and the original's are here.
            string[] offered = [.. place.Variants.Where(variant => variant.Source is AreaHdFontSource.ProjectFile or AreaHdFontSource.Original).Select(variant => variant.Id)];
            require(page.OfferedFor(place.Art).SequenceEqual(offered) && List(place.Art).ItemCount == offered.Length, $"{place.Name}: {string.Join(' ', page.OfferedFor(place.Art))} instead of {string.Join(' ', offered)}");
            require(List(place.Art).Text.Length > 0, $"{place.Name}: the font that draws it is shown");
        }
        require(List(327).Text == "Original font" && List(28).Text == "EB Garamond (default)", $"the default, or what stands in for it: {List(327).Text}, {List(28).Text}");
        List(327).GrabFocus();
        Choose(List(327), "Metamorphous"); Choose(List(483), "Libertinus Serif"); Choose(page._text, "Original font");
        require(_launcher!.Settings.HdPlaceFonts.ToString() == "327 metamorphous, 483 libertinus" && _launcher.Settings.HdTextFont == HdTextFontChoice.OriginalFont && List(327).Text == "Metamorphous", "the choices are the screen's settings");
        LauncherSettings File() => LauncherSettingsFile.Load(LauncherSettingsPath()!).Settings;
        require(File() is var file && file.HdPlaceFonts.Equals(_launcher.Settings.HdPlaceFonts) && file.HdTextFont == HdTextFontChoice.OriginalFont, $"the choices are in the file at once: {file.HdTextFont} {file.HdPlaceFonts}");
        require(LauncherSettings.DefaultsKeeping(_launcher.Settings) is { HdTextFont: HdTextFontChoice.OriginalFont } kept && kept.HdPlaceFonts.Equals(_launcher.Settings.HdPlaceFonts), "Reset settings leaves them alone");
        require(GetViewport().GuiGetFocusOwner() == List(327), "the keys stay on the list they changed");
        require(AreaHdFontPlaces.Order(327).First().Id == "metamorphous" && AreaHdText.Source is null && AreaHdText.Original, "the samples are drawn with them");
        _launcher.SetHdPlaceFont(327, AreaHdFontPlaces.RedrawnId);
        panel.Render(_launcher);
        require(List(327).Text == "Original font" && _launcher.Settings.HdPlaceFonts.Chosen[327] == AreaHdFontPlaces.RedrawnId, "a chosen font that is missing stays chosen and shows what stands in for it");
        Choose(List(327), "Original font");
        require(List(327).AllowReselect && _launcher.Settings.HdPlaceFonts.Chosen[327] == AreaHdFontPlaces.OriginalId, "picking the font that stands in is a choice too");
        await LauncherReachForSelfTest(require);
        await Press("FontsDefaults");
        require(_launcher.Settings == before with { HdTextFont = HdTextFontChoices.Default, HdPlaceFonts = LauncherPlaceFonts.Standard } && List(483).Text == "EB Garamond (default)" && !AreaHdText.Original,
            "Back to defaults resets this tab alone");
        require(File() is { HdTextFont: HdTextFontChoices.Default, HdPlaceFonts.IsStandard: true }, "and the file with it");
        panel.HdForSelfTest(false);
        require(pages.Shown == 0 && !Named("TabHdFonts").IsVisibleInTree(), "HD Off takes the tab away");
        panel.HdForSelfTest(true);
        page.AskForSelfTest(screen => screen.SetHdTextFont(before.HdTextFont));
        await Press("TabSettings");
        GD.Print("ARC-UI-6532 self-test launcher fonts PASS lists, choices, stand-in, reach, defaults");
    }

    /// <summary>
    /// The tab "HD fonts" over the player's game folder and the pack in use: every row has its sample, every offered font changes the picture of its row, and the page is not cut.
    /// With ARC_LAUNCHER_FONTS_SHOTS=DIR the page is saved at 1280x800 and 1920x1080, with a list open and with every font of every row. (ARC-UI-6532)
    /// </summary>
    private async Task LauncherFontsSmokeAsync(Action<bool, string> require)
    {
        var (panel, page, window) = (_launcherPanel!, _launcherPanel!._fonts, GetWindow());
        var (saved, settings, embedded) = (_gameSettings, _launcher!.Settings, window.GuiEmbedSubwindows);
        var scale = (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize);
        var folder = System.Environment.GetEnvironmentVariable("ARC_LAUNCHER_FONTS_SHOTS");
        async Task<Image> Picture(int frames)
        {
            for (var i = 0; i < frames; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            return GetViewport().GetTexture().GetImage();
        }
        async Task Shot(string name)
        {
            if (folder is not { Length: > 0 }) return;
            System.IO.Directory.CreateDirectory(folder);
            using var image = await Picture(4);
            require(image.SavePng(System.IO.Path.Combine(folder, $"{name}-{image.GetWidth()}x{image.GetHeight()}.png")) == Error.Ok, "a picture of the launcher is saved");
        }
        var shown = 0;
        try
        {
            foreach (var wanted in folder is { Length: > 0 } ? new Vector2I[] { new(1280, 800), new(1920, 1080) } : [new(1280, 800)])
            {
                // The asked size on any monitor.
                (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize) = (Window.ContentScaleModeEnum.Viewport, Window.ContentScaleAspectEnum.Ignore, wanted);
                panel.HdForSelfTest(true);
                page.AskForSelfTest(screen => screen.ResetHdFonts());
                panel._pages.Turn(2);
                require(panel._pages.Shown == 2, "the tab opens");
                for (long until = 0; page.SamplesShown.Count < 1 + AreaHdFontPlaces.Standard.Count && SmokeWaiting(ref until);) (await Picture(1)).Dispose();
                require(page.SamplesShown.Count == 1 + AreaHdFontPlaces.Standard.Count, $"every row has its sample: {page.SamplesShown.Count}");
                var (_, content, view) = panel.LayoutForSelfTest();
                require(content.X <= view.X && content.Y <= view.Y, $"the tab is not cut at {wanted}: lines {content}, shown {view}");
                await Shot("fonts");
                window.GuiEmbedSubwindows = true; // the open list is a window of its own, drawn into the picture only when embedded
                var list = (OptionButton)page.FindChild("HdFont327", true, false);
                list.ShowPopup();
                await Shot("fonts-open");
                list.GetPopup().Hide();
                window.GuiEmbedSubwindows = embedded;
                var rows = AreaHdFontPlaces.Standard.Select(place => (place.Art, place.Name, Fonts: page.OfferedFor(place.Art).Select(id => (Id: id, Ask: (Action<LauncherScreen>)(screen => screen.SetHdPlaceFont(place.Art, id)))).ToArray()))
                    .Prepend((AreaHdText.Art, "General text", page.TextsOffered.Select(choice => (HdTextFontChoices.Name(choice), (Action<LauncherScreen>)(screen => screen.SetHdTextFont(choice)))).ToArray())).ToArray();
                foreach (var (art, name, fonts) in rows)
                {
                    var (row, seen) = (page.SampleOf(art).GetGlobalRect(), new List<byte[]>());
                    foreach (var (id, ask) in fonts)
                    {
                        page.AskForSelfTest(ask);
                        using var image = await Picture(3);
                        using var part = image.GetRegion(new Rect2I((Vector2I)row.Position.Round(), (Vector2I)row.Size.Floor()));
                        var pixels = part.GetData();
                        if (folder is { Length: > 0 }) part.SavePng(System.IO.Path.Combine(folder, $"row-{art}-{id}-{wanted.X}x{wanted.Y}.png"));
                        // The last column is the ground alone: the ink leaves the first and the last row free, and the last column's neighbours.
                        var (right, end) = (part.GetWidth() - 1, part.GetHeight() - 1);
                        var ground = part.GetPixel(right, end / 2);
                        require(Enumerable.Range(0, right).All(x => part.GetPixel(x, 1) == ground && part.GetPixel(x, end - 1) == ground), $"{name}: the sample of {id} is whole at {wanted}");
                        require(!seen.Any(other => other.AsSpan().SequenceEqual(pixels)), $"{name}: the sample of {id} is a picture of its own");
                        seen.Add(pixels); shown++;
                    }
                }
            }
        }
        finally
        {
            window.GuiEmbedSubwindows = embedded;
            (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize) = scale;
            page.AskForSelfTest(screen => { screen.ResetHdFonts(); screen.SetHdTextFont(settings.HdTextFont); foreach (var (art, id) in settings.HdPlaceFonts.Chosen) screen.SetHdPlaceFont(art, id); });
            _gameSettings = saved with { HdInterface = !saved.HdInterface };
            panel._pages.Turn(0);
            panel.HdForSelfTest(saved.HdInterface);
        }
        GD.Print($"ARC-UI-6532 native-smoke launcher fonts PASS samples={shown} pack={InterfaceHd.Pack?.Id ?? "none"}");
    }
}
