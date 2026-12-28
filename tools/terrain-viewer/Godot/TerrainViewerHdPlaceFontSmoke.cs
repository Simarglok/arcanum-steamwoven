using System.Text.Json;
using Arcanum.Data.Content;
using Arcanum.Data.Hd;
using Arcanum.Data.Messages;
using Arcanum.Data.Written;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    private const string PlaceFontCode = "ARC-UI-6533";

    /// <summary>The eight interface fonts as they were drawn before the places had fonts of their own: the pack's redrawn frames, two of them stronger. A capture run's middle column.</summary>
    private static IReadOnlyList<AreaHdFontPlace> PlaceFontsBefore => [.. AreaHdFontPlaces.Standard.Select(place => place with
    {
        Default = AreaHdFontPlaces.RedrawnId, Fallback = AreaHdFontPlaces.OriginalId,
        Variants = [new(AreaHdFontPlaces.RedrawnId, "Before", AreaHdFontSource.PackFrames) { Gain = place.Art is 27 or 327 ? 1.5f : 1f }, place.Variant(AreaHdFontPlaces.OriginalId)!],
    })];

    /// <summary>
    /// The stage "interface-fonts", only when named: the HD fonts of the eight places over the installed game and the active HD pack, with or without the player's font files in it. It checks which font draws each place,
    /// that the characters stand on the original's steps and ink, which characters the fallback draws, that the installed texts stay in their rectangles, that another variant or an unknown one is taken as the table
    /// says, and that nothing of it reaches a text with HD off. ARC_AREA_HD_TEXT_CAPTURE=PREFIX (with --hero) also saves the windows that show the fonts, in every look. (ARC-UI-6533)
    /// </summary>
    private async Task RunInterfaceFontsSmokeAsync()
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print($"{PlaceFontCode} interface-fonts smoke FAIL: " + why);
            throw new InvalidOperationException("INTERFACE_FONTS_SMOKE_FAILED");
        }
        if (_arguments?.ModulePath is not { } module) { GD.Print($"{PlaceFontCode} native-smoke interface-fonts SKIP (needs the installed game)"); return; }
        var (savedSetting, savedTable, savedChoice) = (_gameSettings.HdInterface, AreaHdFontPlaces.Table, AreaHdFontPlaces.Chosen);
        void Hd(bool on) { _gameSettings = _gameSettings with { HdInterface = on }; SyncInterfaceHd(); }
        try
        {
            using var stack = OpenHdTextStack(module, Require);
            var arts = AreaInterfaceArt.Load(stack, [.. AreaHdFontPlaces.Standard.Select(place => place.Art)], new AreaInterfaceArtLimits(MaxFrames: 256));
            Hd(true);
            Require(InterfaceHd.Enabled, "the HD interface is on");
            var pack = InterfaceHd.Pack;
            var files = pack is null ? null : HdPackFonts.Open(pack);
            var report = new List<string>();
            foreach (var place in AreaHdFontPlaces.Standard)
            {
                Require(arts.TryGetValue(place.Art, out var load) && load.Status == AreaInterfaceArtStatus.Ready, $"art {place.Art} reads");
                var frames = load!.Frames;
                Require(AreaHdFontPlaces.ArtOf(frames) == place.Art && load.Name!.Contains(place.ArtName, StringComparison.OrdinalIgnoreCase), $"art {place.Art} is known by its number and by its name {load.Name}");
                var face = new AreaArtFontFace(frames);
                var font = AreaHdPlaceFont.For(frames)!;
                CheckPlaceFont(place, face, font, frames, files, pack, Require, report);
                CheckPlaceVariants(place, face, font, Require);
                AreaHdFontPlaces.Table = savedTable; AreaHdFontPlaces.Chosen = savedChoice;
                Hd(false);
                CheckPlaceOriginal(place, face, frames, Require);
                Hd(true);
            }
            CheckRefusedFile(Require);
            CheckPlaceTexts(arts, stack, Require, report);
            GD.Print("ARC-UI-6533 native-smoke interface-fonts PASS " + JsonSerializer.Serialize(new { pack = pack?.Id ?? "none", fontFiles = files?.Status.ToString() ?? "no pack", places = report }));
        }
        finally
        {
            (AreaHdFontPlaces.Table, AreaHdFontPlaces.Chosen) = (savedTable, savedChoice);
            Hd(savedSetting);
        }
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_HD_TEXT_CAPTURE") is { Length: > 0 } prefix) await InterfaceFontCapturesAsync(prefix, Require);
    }

    private static void CheckPlaceFont(AreaHdFontPlace place, AreaArtFontFace face, AreaHdPlaceFont font, IReadOnlyList<AreaInterfaceFrame> frames, HdPackFonts? files, HdPack? pack, Action<bool, string> require,
        List<string> report)
    {
        // The variant that must draw: the default when its file is there, else the fallback, else the original.
        bool Has(AreaHdFontVariant variant) => variant.Source switch
        {
            AreaHdFontSource.PackFile => files?.Read(place.Art).Status == HdPackFontStatus.Found, AreaHdFontSource.PackFrames => pack is not null, _ => true,
        };
        var expected = new[] { place.Variant(place.Default)!, place.Variant(place.Fallback)!, place.Variant(AreaHdFontPlaces.OriginalId)! }.First(Has);
        var drawn = font.Drawn();
        require((drawn?.Id ?? AreaHdFontPlaces.OriginalId) == expected.Id, $"{place.Art} {place.ArtName} is drawn by {expected.Id}, not by {drawn?.Id ?? "the original"}");
        var original = new AreaArtFont(frames, allowHd: false);
        int own = 0, fallback = 0; double worst = 0, plainWorst = 0, over = 0;
        var fromFallback = new List<string>();
        for (var value = 33; value < 256; value++)
        {
            var frame = value - AreaArtFont.FirstFrameCharacter;
            if (frame >= frames.Count || !Inked(frames[frame])) continue;
            var glyph = font.Picture(frame);
            if (glyph is null) { fallback++; if (expected.Em > 0) fromFallback.Add($"{value:X2}"); }
            else
            {
                own++;
                require(!expected.FromFallback.Contains(AreaHdText.Cp1252(value)), $"{place.Art}: byte {value:X2} comes from the fallback");
                over = Math.Max(over, Math.Max(-glyph.Left, glyph.Left + glyph.Width - frames[frame].Width * AreaHdPlaceFont.Raster) / (double)AreaHdPlaceFont.Raster);
                if (!expected.OwnSteps)
                {
                    var off = Math.Abs(InkMiddle(glyph.Rgba, glyph.Width, glyph.Height) + glyph.Left - InkMiddle(frames[frame].Rgba, frames[frame].Width, frames[frame].Height) * AreaHdPlaceFont.Raster) / AreaHdPlaceFont.Raster;
                    worst = Math.Max(worst, off);
                    if (value < 127 && char.IsAsciiLetterOrDigit((char)value)) plainWorst = Math.Max(plainWorst, off);
                }
            }
            // A character without ink (the hard space) still has the font's own step.
            if (!expected.OwnSteps || expected.FromFallback.Contains(AreaHdText.Cp1252(value)))
                require(face.Font.Glyph((char)value) == original.Glyph((char)value), $"{place.Art}: byte {value:X2} keeps the original's step");
        }
        require(expected.Em == 0 ? own == 0 : own > 60, $"{place.Art}: {own} characters come from the font file");
        foreach (var frame in Enumerable.Range(1, frames.Count - 1).Where(frame => expected.FromFallback.Contains(AreaHdText.Cp1252(frame + AreaArtFont.FirstFrameCharacter))))
            require(font.Picture(frame) is null, $"{place.Art}: byte {frame + AreaArtFont.FirstFrameCharacter:X2} is the fallback's");
        // The two inks lie on each other: the letters and the digits closely, a sign of another shape within two and a half pixels.
        require(worst <= 2.5 && plainWorst <= 1.25, $"{place.Art}: a character stands {worst:0.00} px off the original's ink, a letter or digit {plainWorst:0.00}");
        report.Add($"{place.Art}={expected.Id} own={own} fallback={(expected.Em > 0 ? string.Join(",", fromFallback) : fallback)} middle<={plainWorst:0.00}/{worst:0.00} over<={over:0.0}");
    }

    /// <summary>A file with the shape of a font that the text engine cannot use is refused, not drawn in a font of the system, and a character a font lacks is no glyph.</summary>
    private static void CheckRefusedFile(Action<bool, string> require)
    {
        var file = AreaHdFontPlaces.EbGaramond;
        var data = AreaHdTextFont.ReadFile(file.Folder, file.FileName, file.PackagedName);
        require(data is not null && AreaHdFontRaster.Open(data, 500) is { } whole && whole.Shape("a", 100) is not null && whole.Shape("\u4E2D", 100) is null, "the project's font opens, and a character it lacks has no glyph");
        for (var row = 12; row < 12 + 16 * data![5]; row += 16)
        {
            if (System.Text.Encoding.Latin1.GetString(data, row, 4) != "maxp") continue;
            var (at, length) = (System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(row + 8)), System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(row + 12)));
            data.AsSpan(at, length).Clear();
        }
        require(AreaHdFontRaster.Open(data, 500) is null, "a font without its glyph count is refused");
    }

    private static bool Inked(AreaInterfaceFrame frame)
    {
        for (var i = 0; i < frame.Rgba.Length; i += 4) if (frame.Rgba[i + 3] != 0 && frame.Rgba[i] > 51) return true;
        return false;
    }

    // The middle column of the ink's weight.
    private static double InkMiddle(byte[] rgba, int width, int height)
    {
        double sum = 0, weight = 0;
        for (var y = 0; y < height; y++) for (var x = 0; x < width; x++) { var at = (y * width + x) * 4; if (rgba[at + 3] == 0) continue; sum += (x + 0.5) * rgba[at]; weight += rgba[at]; }
        return weight > 0 ? sum / weight : 0;
    }

    /// <summary>Another variant of a place, given to the table as the launcher's choice will give it, is drawn at once; an unknown or an unreadable one leaves the default. (AC8)</summary>
    private static void CheckPlaceVariants(AreaHdFontPlace place, AreaArtFontFace face, AreaHdPlaceFont font, Action<bool, string> require)
    {
        const int letter = '1' - AreaArtFont.FirstFrameCharacter;
        var standard = font.Drawn()?.Id;
        var other = new AreaHdFontVariant("synthetic", "Synthetic", AreaHdFontSource.ProjectFile) { File = AreaHdFontPlaces.EbGaramond, Em = 14, Weight = 800 };
        var lost = other with { Id = "lost", File = new("nowhere", "none.ttf", "none.bin") };
        AreaHdFontPlaces.Table = [.. AreaHdFontPlaces.Standard.Select(row => row.Art == place.Art ? row with { Variants = [.. row.Variants, other, lost] } : row)];
        var before = face.AreaCopy(letter, AreaArtTextBlend.Coverage, 2.4f)?.Texture;
        void Choose(string id) => AreaHdFontPlaces.Chosen = new Dictionary<int, string> { [place.Art] = id };
        Choose("synthetic");
        require(font.Drawn()?.Id == "synthetic" && font.Picture(letter) is not null, $"{place.Art}: the chosen variant is drawn");
        require(face.AreaCopy(letter, AreaArtTextBlend.Coverage, 2.4f) is { } made && made.Texture != before, $"{place.Art}: the picture of the chosen variant is a new one");
        foreach (var id in new[] { "no such font", "lost" })
        {
            Choose(id);
            require(font.Drawn()?.Id == standard, $"{place.Art}: the choice '{id}' leaves the default, not {font.Drawn()?.Id}");
        }
        AreaHdFontPlaces.Table = [.. AreaHdFontPlaces.Standard.Select(row => row.Art == place.Art ? row with { Default = "lost", Variants = [.. row.Variants, lost] } : row)];
        Choose("lost");
        require((font.Drawn()?.Id ?? AreaHdFontPlaces.OriginalId) == (place.Fallback == AreaHdFontPlaces.RedrawnId && InterfaceHd.Pack is null ? AreaHdFontPlaces.OriginalId : place.Fallback), $"{place.Art}: without the default the fallback is drawn");
        Choose(AreaHdFontPlaces.OriginalId);
        require(font.Drawn() is null && !face.IsHd(letter), $"{place.Art}: the original's font can be chosen");
    }

    /// <summary>With HD off every character's picture is the original frame's, byte for byte, and no copy or font file is used. (AC4)</summary>
    private static void CheckPlaceOriginal(AreaHdFontPlace place, AreaArtFontFace face, IReadOnlyList<AreaInterfaceFrame> frames, Action<bool, string> require)
    {
        var plain = new AreaArtFont(frames, allowHd: false);
        for (var frame = 1; frame < frames.Count; frame++)
        {
            var art = frames[frame];
            foreach (var blend in new[] { AreaArtTextBlend.Coverage, AreaArtTextBlend.Additive })
            {
                require(face.AreaCopy(frame, blend, 2.4f) is null && face.PlaceBox(frame, blend) is null && !face.IsHd(frame), $"{place.Art}: frame {frame} draws no HD picture with HD off");
                if (art.Width == 0 || art.Height == 0) continue;
                using var image = ((ImageTexture)face.Texture(frame, blend)!).GetImage();
                require(image.GetWidth() == art.Width && image.GetHeight() == art.Height && image.GetData().AsSpan().SequenceEqual(AreaArtTextRules.LayerPixels(art.Rgba, blend)), $"{place.Art}: frame {frame} is the original's with HD off");
            }
            var character = (char)(frame + AreaArtFont.FirstFrameCharacter);
            require(face.Font.Glyph(character) == plain.Glyph(character), $"{place.Art}: the step of frame {frame} is the original's with HD off");
        }
    }

    /// <summary>The installed texts of the eight places against the rectangles their windows give them: in every variant of the place, no text takes another line than the original's or leaves its rectangle where the original's does not. (AC6)</summary>
    private static void CheckPlaceTexts(IReadOnlyDictionary<int, AreaInterfaceArtLoad> arts, ContentStack stack, Action<bool, string> require, List<string> report)
    {
        MesFile? Messages(string path) => stack.Resolve(path).Winner is { } winner && stack.Read(winner) is { Status: ContentReadStatus.Read, Bytes: { } bytes } ? MesFile.Parse(bytes).File : null;
        string[] Texts(string path, Func<int, bool> wanted) => [.. (Messages(path)?.Messages ?? []).Where(message => wanted(message.Number)).Select(message => System.Text.Encoding.Latin1.GetString(message.Bytes.Span)).Where(text => text.Length > 0)];
        // Below 10 stand messages, not names.
        var names = Texts("mes/schematic_text.mes", number => number % 2 == 0 && number is >= 10 and < 2000).Where(text => text.Length < 40).ToArray();
        var level = Texts("mes/charedit.mes", number => number == AreaCharacterSheetSpellsLayout.MinimumLevelText);
        var articles = Texts("mes/gamenewspaper.mes", number => number >= 10).Select(text => text.TrimStart()).Where(text => !text.Contains('[')).ToArray();
        // The technology page's header is a discipline and its degree.
        var (disciplines, degrees) = (Texts("mes/tech.mes", number => number < 8), Texts("mes/tech.mes", number => number is >= 8 and < 16));
        // The widths: the menu's and the options' plates, the sheet's name rows, the bar's slots of the coins and of health, the bullseye's number, the technology page's rows, the name field of the schematics, a column of the newspaper.
        (int Art, string Role, int Width, string[] Texts)[] roles =
        [
            (327, "main menu", 800, Texts("mes/mainmenu.mes", number => number is >= 10 and < 60)),
            (27, "sheet names", 196, [.. Texts("mes/stat.mes", _ => true), .. Texts("mes/skill.mes", number => number < 20), .. Texts("mes/spell.mes", number => number < 80)]),
            (171, "coins", 50, ["000000", "000370", "444444", "888888", "999999"]),
            (171, "health", 29, ["000", "030", "444", "888", "999", "-88"]),
            (230, "hit chance", 64, ["0%", "37%", "95%", "100%"]),
            (301, "technology page", 190, [.. disciplines.SelectMany(name => degrees.Select(degree => $"{name} {degree}")), .. names]),
            (371, "schematic name", 400, names),
            (28, "spell level", 176, [.. level.SelectMany(text => new[] { 0, 3, 6, 10, 15, 20 }.Select(number => $"{text}: {number}"))]),
            (483, "newspaper articles", AreaReadingArtLayout.Columns[0].Width, articles),
        ];
        var chosen = AreaHdFontPlaces.Chosen;
        foreach (var (art, role, width, texts, variant) in roles.SelectMany(role => AreaHdFontPlaces.For(role.Art)!.Variants.Select(variant => (role.Art, role.Role, role.Width, role.Texts, variant))))
        {
            require(texts.Length > 0, $"{role}: installed texts");
            AreaHdFontPlaces.Chosen = new Dictionary<int, string> { [art] = variant.Id };
            var font = AreaHdPlaceFont.For(arts[art].Frames)!;
            var drawn = font.Drawn()?.Id ?? AreaHdFontPlaces.OriginalId;
            // A free font is always here; the pack's own may be missing, then the fallback is laid out in its turn.
            require(drawn == variant.Id || variant.Source is AreaHdFontSource.PackFile or AreaHdFontSource.PackFrames, $"{role}: {variant.Id} is drawn, not {drawn}");
            if (drawn != variant.Id) { report.Add($"{art} {variant.Id}: not in the pack"); continue; }
            var (own, original) = (new AreaArtFont(arts[art].Frames), new AreaArtFont(arts[art].Frames, allowHd: false));
            require(variant.OwnSpace || own.Glyph(' ')!.Value.AdvanceU >= original.Glyph(' ')!.Value.AdvanceU, $"{role}, {variant.Id}: the word space is no narrower than the original's");
            int lines = 0, leaving = 0; double nearest = double.MaxValue; string? sample = null;
            foreach (var text in texts)
            {
                // Only the newspaper is laid out in lines, which presses a line that is too wide into its column; the other places draw one line as wide as it is.
                double[] Ends(AreaArtFont font)
                {
                    IReadOnlyList<(int X, AreaArtGlyph Glyph)>[] lines = art == 483 ? [.. AreaReadingFlow.Draw(font, art, text, new(0, 0, width, 100_000), centred: false).Select(line => line.Glyphs)] : [font.Layout(text)];
                    return [.. lines.Select(line => line.Where(placed => placed.Glyph.Frame != 1).Select(placed => placed.Glyph.RightU(placed.X) / (double)AreaArtGlyph.Fine).DefaultIfEmpty(0).Max())];
                }
                var (after, before) = (Ends(own), Ends(original));
                require(after.Length == before.Length, $"{role}: \"{text[..Math.Min(40, text.Length)]}\" takes {after.Length} lines, the original's {before.Length}");
                lines += after.Length;
                foreach (var (end, was) in after.Zip(before))
                {
                    nearest = Math.Min(nearest, width - end);
                    if (end > width && end > was) { leaving++; sample ??= text; }
                }
            }
            require(leaving == 0, $"{role}, {variant.Id}: {leaving} lines leave their {width} pixels: {sample}");
            // How far the ink of the texts' characters stands over the original's frames, and which of them the file lacks.
            double above = 0, below = 0; var lacking = new SortedSet<char>();
            foreach (var character in texts.SelectMany(text => text).Where(character => character > 32).Distinct())
            {
                var frame = character - AreaArtFont.FirstFrameCharacter;
                if (frame >= arts[art].Frames.Count || !Inked(arts[art].Frames[frame])) continue;
                if (font.Picture(frame) is not { } glyph) { if (variant.Em > 0) lacking.Add(character); continue; }
                above = Math.Max(above, -glyph.Top / (double)AreaHdPlaceFont.Raster);
                below = Math.Max(below, (glyph.Top + glyph.Height) / (double)AreaHdPlaceFont.Raster - arts[art].Frames[frame].Height);
            }
            require(lacking.All(character => variant.FromFallback.Contains(AreaHdText.Cp1252(character))), $"{role}, {variant.Id}: the font file lacks {string.Concat(lacking)}");
            report.Add($"{art} {role}, {variant.Id}: {texts.Length} texts {lines} lines, {nearest:0.0} px free of {width}, ink {above:0.0} over and {below:0.0} under the frame");
        }
        AreaHdFontPlaces.Chosen = chosen;
    }

    private async Task InterfaceFontCapturesAsync(string prefix, Action<bool, string> require)
    {
        require(_areaSession is not null, "the captures need --hero");
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(prefix + "-x.png"))!);
        async Task Frames(int count) { for (var i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        var (simulated, focused, bars, hud, setting) = (_worldFocusSimulationForSelfTest, _worldFocused, _gameBarForSelfTest, _hud?.Visible ?? false, _gameSettings.HdInterface);
        _worldFocusSimulationForSelfTest = true; _worldFocused = true; _gameBarForSelfTest = true;
        var plain = System.Environment.GetEnvironmentVariable("ARC_PLACE_FONTS_LOOKS") is { Length: > 0 } named ? named.Split(',') : ["original", "now", "new"];
        var only = System.Environment.GetEnvironmentVariable("ARC_PLACE_FONTS_WINDOWS") is { Length: > 0 } windows ? windows.Split(',') : null;
        bool Wanted(string window) => only?.Contains(window) != false;
        try
        {
            for (long until = 0; _gameBarPanel is not { Visible: true } && SmokeWaiting(ref until);) await Frames(1);
            if (_hud is not null) _hud.Visible = false;
            if (GetViewport() is not SubViewport) { GetWindow().Borderless = true; GetWindow().Position = new Vector2I(0, 0); }
            await WaitReadingDataAsync(Frames, require);
            var paper = _areaSession!.QueryWrittenDocument(new((int)WrittenSubtype.Newspaper, 1300), _readingData!.Data!.Texts);
            foreach (var size in new[] { new Vector2I(2560, 1440), new Vector2I(1920, 1080) })
            {
                await SetSmokeWindowSizeAsync(size);
                _gameBarPanel!.Relayout();
                async Task Looks(string window)
                {
                    if (!Wanted(window)) return;
                    // "variants": every variant of the places this window shows.
                    int[] arts = window switch { "menu" => [327], "sheet-skills" => [27], "sheet-tech" => [301], "sheet-spells" => [28], "schematic" => [371], "newspaper" => [483], "hit-chance" => [230, 171], _ => [] };
                    var looks = plain is ["variants"] ? [.. arts.SelectMany(art => AreaHdFontPlaces.Standard.Single(place => place.Art == art).Variants).Select(variant => variant.Id).Distinct()] : plain;
                    foreach (var look in looks)
                    {
                        AreaHdFontPlaces.Table = look == "now" ? PlaceFontsBefore : AreaHdFontPlaces.Standard;
                        // Any other look is the id of a variant: every place that has it is drawn with it.
                        AreaHdFontPlaces.Chosen = AreaHdFontPlaces.Standard.Where(place => look != AreaHdFontPlaces.OriginalId && place.Variant(look) is not null).ToDictionary(place => place.Art, _ => look);
                        // The open window draws again when the HD switch changes, not when the table does.
                        _gameSettings = _gameSettings with { HdInterface = false };
                        SyncInterfaceHd();
                        await Frames(2);
                        _gameSettings = _gameSettings with { HdInterface = look != "original" };
                        SyncInterfaceHd();
                        await Frames(12);
                        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                        using var image = GetViewport().GetTexture().GetImage();
                        require(image.SavePng($"{prefix}-{window}-{size.X}x{size.Y}-{look}.png") == Error.Ok, "the capture is saved");
                    }
                    GD.Print($"{PlaceFontCode} capture {window} {size.X}x{size.Y} {string.Join(",", looks)}");
                }
                OpenMainMenu(MainMenuTexts((_arguments ?? _launchArguments)!));
                await Frames(20); require(MainMenuOpen, "the main menu opened"); await Looks("menu"); EndMainMenu("capture"); await Frames(4);
                OpenSheet(); await Frames(20); require(SheetOpen, "the sheet opened: " + _sheetStatus);
                foreach (var tab in new[] { AreaSheetTab.Skills, AreaSheetTab.Tech, AreaSheetTab.Spells }) { _sheetPanel!.SelectTabForSelfTest(tab); await Frames(4); await Looks("sheet-" + tab.ToString().ToLowerInvariant()); }
                EndSheet(); await Frames(4);
                InventoryKey(Key.I); await Frames(20); require(InventoryOpen, "the inventory opened"); await Looks("inventory"); InventoryKey(Key.I); await Frames(4);
                for (long until = 0; AdoptSchematicArt() is null && SmokeWaiting(ref until);) await Frames(1);
                OpenSchematics(); await Frames(10); await Looks("schematic"); CloseWindowMode(InterfaceMode.Schematic); await Frames(4);
                OpenReading(paper, "capture", replaceWindows: true); await Frames(10); require(ReadingOpen, "the newspaper opened"); await Looks("newspaper"); CloseReadingByPlayer(); await Frames(4);
                _messageLog.ShowItem(new AreaMessageEntry(AreaMessageKind.Object, "Stone Golem") { CombatPanel = new AreaCombatPanel(95, 0, "To Hit:") }); _gameBarPanel!.MessageLog.Render();
                await Frames(4); await Looks("hit-chance"); ClearLevelMessages(); await Frames(2);
                if (Wanted("signs")) await SchematicSignsAsync($"{prefix}-signs-{size.X}x{size.Y}", Frames, require);
            }
        }
        finally
        {
            (AreaHdFontPlaces.Table, AreaHdFontPlaces.Chosen) = (AreaHdFontPlaces.Standard, _launcherSettings.HdPlaceFonts.Chosen);
            _gameSettings = _gameSettings with { HdInterface = setting }; SyncInterfaceHd();
            (_worldFocusSimulationForSelfTest, _worldFocused, _gameBarForSelfTest) = (simulated, focused, bars);
            if (_hud is not null) _hud.Visible = hud;
        }
    }

    /// <summary>The two signs in the names of the schematics, <c>'</c> and <c>-</c>, on a sheet of its own: the original, today's drawing, the table's font (both signs the fallback's), with the file's own <c>-</c>, and with both of its own. (AC5)</summary>
    private async Task SchematicSignsAsync(string path, Func<int, Task> frames, Action<bool, string> require)
    {
        using var stack = OpenHdTextStack(_arguments!.ModulePath!, require);
        var load = AreaInterfaceArt.Load(stack, [371], new AreaInterfaceArtLimits(MaxFrames: 256))[371];
        var names = MesFile.Parse(stack.Read(stack.Resolve("mes/schematic_text.mes").Winner!).Bytes!).File!.Messages.Where(message => message.Number % 2 == 0 && message.Number < 2000)
            .Select(message => System.Text.Encoding.Latin1.GetString(message.Bytes.Span)).Where(text => text.Length < 24).ToArray();
        var shown = new[] { names.FirstOrDefault(name => name.Contains('\'')), names.FirstOrDefault(name => name.Contains('-')) }.OfType<string>().Distinct().ToArray();
        require(shown.Length > 0, "a schematic has a sign in its name");
        AreaHdFontPlace Signs(string fallback) { var place = AreaHdFontPlaces.For(371)!; return place with { Variants = [place.Variants[0] with { FromFallback = fallback }, .. place.Variants.Skip(1)] }; }
        (string Look, IReadOnlyList<AreaHdFontPlace> Table)[] looks = [("original", AreaHdFontPlaces.Standard), ("now", PlaceFontsBefore), ("new", AreaHdFontPlaces.Standard),
            ("own-dash", [Signs("'\u20AC\u00B5")]), ("own", [Signs("\u20AC\u00B5")])];
        foreach (var (look, table) in looks)
        {
            AreaHdFontPlaces.Table = table;
            _gameSettings = _gameSettings with { HdInterface = look != "original" }; SyncInterfaceHd();
            var layer = new CanvasLayer { Layer = 100 };
            var scale = GetViewport().GetVisibleRect().Size.Y / 600f;
            var sheet = new SignSheet { Face = new AreaArtFontFace(load.Frames), Names = shown, Scale = new(scale, scale), Size = new(400, 100) };
            layer.AddChild(sheet); AddChild(layer);
            await frames(6);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            using var part = image.GetRegion(new Rect2I(0, 0, (int)(400 * scale), (int)(48 * shown.Length * scale)));
            require(part.SavePng($"{path}-{look}.png") == Error.Ok, "the signs are saved");
            layer.QueueFree();
        }
        AreaHdFontPlaces.Table = AreaHdFontPlaces.Standard;
    }

    private sealed partial class SignSheet : Control
    {
        public required AreaArtFontFace Face { get; init; }
        public required IReadOnlyList<string> Names { get; init; }
        public override void _Ready() => AreaArtTextDraw.Prepare(this);
        public override void _Draw()
        {
            DrawRect(new Rect2(0, 0, 400, 48 * Names.Count), new Color(0.86f, 0.78f, 0.6f));
            for (var i = 0; i < Names.Count; i++) AreaArtTextDraw.Text(this, Face, Names[i], 8, 5 + 48 * i, (0, 0, 0));
        }
    }
}
