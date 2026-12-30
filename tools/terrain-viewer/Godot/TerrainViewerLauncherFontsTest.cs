using Arcanum.Presentation;
using Arcanum.Presentation.Launcher;
using Arcanum.Session.Launcher;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// The launcher's page "HD fonts", with HD On and no pack: nine lines, each with the fonts whose files are here and nothing of a pack; a choice is stored at once and outlives Reset settings, a stored font that is missing
    /// shows what stands in for it, and the way back to the defaults resets this page alone. That all is reached and whole is the matter of <c>LauncherScreenForSelfTest</c>. (ARC-UI-6532, ARC-UI-6745)
    /// </summary>
    private async Task LauncherFontsForSelfTest(Action<bool, string> require)
    {
        const LauncherPage page = LauncherPage.HdFonts;
        var (panel, fonts) = (_launcherPanel!, _launcherPanel!._fonts);
        static int Number(int art) => 1 + AreaHdFontPlaces.Standard.ToList().FindIndex(place => place.Art == art);
        LauncherLine Line(int number) => LauncherModel.Page(page, panel.State!).Line(new(LauncherLineId.Font, number))!;
        void Choose(int number, string font) => panel.TakeForSelfTest(page, LauncherLineId.Font, Line(number).Choices.Select(choice => choice.Name).ToList().IndexOf(font), number);
        var before = _launcher!.Settings;
        panel.PressLineForSelfTest(LauncherPage.Hd, LauncherLineId.HdFonts);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        require(panel.Shows(page) && panel.FocusNow is { Spot: LauncherSpot.Line, Line: { Id: LauncherLineId.Font, Number: 0 } }, "the line of the page HD opens it at its first line: " + panel.FocusNow);
        require(LauncherModel.Page(page, panel.State!).Lines.Count == AreaHdFontPlaces.Standard.Count + 2 && Line(0).Name == "General text", "the general text, a line for each place, the defaults");
        require(fonts.TextsOffered.SequenceEqual([.. AreaHdTextFontSpec.All.Select(spec => spec.Choice), HdTextFontChoice.OriginalFont]), "the general text has every face with a file and, without a pack, no redrawn one");
        foreach (var place in AreaHdFontPlaces.Standard)
        {
            // Without a pack only the project's own fonts and the original's are here.
            string[] offered = [.. place.Variants.Where(variant => variant.Source is AreaHdFontSource.ProjectFile or AreaHdFontSource.Original).Select(variant => variant.Id)];
            require(fonts.OfferedFor(place.Art).SequenceEqual(offered) && Line(Number(place.Art)).Choices.Count == offered.Length, $"{place.Name}: {string.Join(' ', fonts.OfferedFor(place.Art))} instead of {string.Join(' ', offered)}");
            require(Line(Number(place.Art)).Value.Length > 0, $"{place.Name}: the font that draws it is shown");
        }
        require(Line(Number(327)) is { Value: "Original font", StandsIn: true } && Line(Number(28)) is { Value: "EB Garamond (default)", StandsIn: false }, $"the default, or what stands in for it: {Line(Number(327)).Value}, {Line(Number(28)).Value}");
        Choose(Number(327), "Metamorphous"); Choose(Number(483), "Libertinus Serif"); Choose(0, "Original font");
        require(_launcher!.Settings.HdPlaceFonts.ToString() == "327 metamorphous, 483 libertinus" && _launcher.Settings.HdTextFont == HdTextFontChoice.OriginalFont && Line(Number(327)).Value == "Metamorphous", "the choices are the screen's settings: " + _launcher.Settings.HdPlaceFonts);
        LauncherSettings File() => LauncherSettingsFile.Load(LauncherSettingsPath()!).Settings;
        require(File() is var file && file.HdPlaceFonts.Equals(_launcher.Settings.HdPlaceFonts) && file.HdTextFont == HdTextFontChoice.OriginalFont, $"the choices are in the file at once: {file.HdTextFont} {file.HdPlaceFonts}");
        require(LauncherSettings.DefaultsKeeping(_launcher.Settings) is { HdTextFont: HdTextFontChoice.OriginalFont } kept && kept.HdPlaceFonts.Equals(_launcher.Settings.HdPlaceFonts), "Reset settings leaves them alone");
        require(panel.FocusNow is { Spot: LauncherSpot.Line, Line.Number: 0 } && panel._view.Row(panel.FocusNow) is { Focused: true }, "the focus is on the line that was changed: " + panel.FocusNow);
        require(AreaHdFontPlaces.Order(327).First().Id == "metamorphous" && AreaHdText.Source is null && AreaHdText.Original, "the samples are drawn with them");
        _launcher.SetHdPlaceFont(327, AreaHdFontPlaces.RedrawnId);
        panel.Render(_launcher);
        require(Line(Number(327)) is { Value: "Original font", StandsIn: true } && _launcher.Settings.HdPlaceFonts.Chosen[327] == AreaHdFontPlaces.RedrawnId, "a chosen font that is missing stays chosen and shows what stands in for it");
        Choose(Number(327), "Original font");
        require(!Line(Number(327)).StandsIn && _launcher.Settings.HdPlaceFonts.Chosen[327] == AreaHdFontPlaces.OriginalId, "taking the font that stands in is a choice too");
        await LauncherFitsForSelfTest(panel, "the HD fonts", require, pages: [page]);
        panel.PressLineForSelfTest(page, LauncherLineId.FontsDefaults);
        require(_launcher.Settings == before with { HdTextFont = HdTextFontChoices.Default, HdPlaceFonts = LauncherPlaceFonts.Standard } && Line(Number(483)).Value == "EB Garamond (default)" && !AreaHdText.Original,
            "Back to defaults resets this page alone");
        require(File() is { HdTextFont: HdTextFontChoices.Default, HdPlaceFonts.IsStandard: true }, "and the file with it");
        fonts.AskForSelfTest(screen => screen.SetHdTextFont(before.HdTextFont));
        panel.Open(LauncherPage.Play);
        GD.Print("ARC-UI-6532 self-test launcher fonts PASS lines, choices, stand-in, defaults");
    }

    /// <summary>
    /// The page "HD fonts" over the player's game folder and the pack in use: every line has its sample beside the list, and every offered font changes its picture.
    /// With ARC_LAUNCHER_FONTS_SHOTS=DIR the page is saved at 1280x800 and 1920x1080, with the fonts of a line and with the sample of every font. (ARC-UI-6532)
    /// </summary>
    private async Task LauncherFontsSmokeAsync(Action<bool, string> require)
    {
        var (panel, page, window) = (_launcherPanel!, _launcherPanel!._fonts, GetWindow());
        var (saved, settings) = (_gameSettings, _launcher!.Settings);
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
                panel.Open(LauncherPage.HdFonts);
                require(panel.PageShown == LauncherPage.HdFonts, "the page opens");
                for (long until = 0; page.LettersRead < 1 + AreaHdFontPlaces.Standard.Count && SmokeWaiting(ref until);) (await Picture(1)).Dispose();
                require(page.LettersRead == 1 + AreaHdFontPlaces.Standard.Count, $"every line has the letters of its sample: {page.LettersRead}");
                await Shot("fonts");
                panel.PressForSelfTest(new(LauncherSpot.Line, Line: new(LauncherLineId.Font, 1)));
                await Shot("fonts-choices");
                var rows = AreaHdFontPlaces.Standard.Select(place => (place.Art, place.Name, Fonts: page.OfferedFor(place.Art).Select(id => (Id: id, Ask: (Action<LauncherScreen>)(screen => screen.SetHdPlaceFont(place.Art, id)))).ToArray()))
                    .Prepend((AreaHdText.Art, "General text", page.TextsOffered.Select(choice => (HdTextFontChoices.Name(choice), (Action<LauncherScreen>)(screen => screen.SetHdTextFont(choice)))).ToArray())).ToArray();
                for (var number = 0; number < rows.Length; number++)
                {
                    var ((art, name, fonts), seen) = (rows[number], new List<byte[]>());
                    panel._view.Row(new(LauncherSpot.Line, Line: new(LauncherLineId.Font, number)))!._button.GrabFocus();
                    (await Picture(3)).Dispose();
                    var row = panel._view._aside._font.GetGlobalRect();
                    require(panel._view._aside._font.Shown is not null && panel._view._aside.GetGlobalRect().Encloses(row) && row.Size.Y >= 48, $"{name}: the sample stands beside the list at {wanted}: {row}");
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
            (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize) = scale;
            page.AskForSelfTest(screen => { screen.ResetHdFonts(); screen.SetHdTextFont(settings.HdTextFont); foreach (var (art, id) in settings.HdPlaceFonts.Chosen) screen.SetHdPlaceFont(art, id); });
            _gameSettings = saved with { HdInterface = !saved.HdInterface };
            panel.Open(LauncherPage.Play);
            panel.HdForSelfTest(saved.HdInterface);
        }
        GD.Print($"ARC-UI-6532 native-smoke launcher fonts PASS samples={shown} pack={InterfaceHd.Pack?.Id ?? "none"}");
    }
}
