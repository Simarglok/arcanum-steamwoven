using Arcanum.Data.Content;
using Arcanum.Data.Messages;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Session.Launcher;
using Arcanum.Simulation.Movement;
using Arcanum.Presentation.Hud;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-UI-4283 (owner decision 2026-12-08, #4246): with the HD interface on, every text of the original's interface font Flare12 (art 229) is drawn with Alegreya SemiBold. This file holds the smoke's two parts of it:
// the look a capture run asks for (a window size, the HD interface on; the font itself is switched off with ARC_HD_TEXT_FONT=off, for the "before" picture) and the stage "hd-text" (AC4, AC5).
public partial class ViewerToolsApp
{
    private const string HdTextCode = "ARC-UI-4283";
    // The message window's spell body (two rows): the descriptions that need a third line with the HD text font at 12.4 px per em; see the stage.

    /// <summary>
    /// A capture run's look, from the environment (smoke runs only): ARC_AREA_SMOKE_WINDOW=WxH sets the viewport's size before the stages, ARC_AREA_SMOKE_HD=1 switches the HD interface on through the game setting (as the player's switch).
    /// Nothing else changes, so the window a stage opens afterwards is the real one at that size and in that look; a stage that checks Legacy pixels is not run this way.
    /// </summary>
    private async Task ApplySmokeLookAsync()
    {
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_SMOKE_WINDOW") is { Length: > 0 } window)
        {
            var parts = window.Split('x');
            if (parts.Length != 2 || !int.TryParse(parts[0], out var width) || !int.TryParse(parts[1], out var height) || width < 640 || height < 480)
                throw new InvalidOperationException("ARC_AREA_SMOKE_WINDOW must be WxH, at least 640x480");
            // A bordered window is held inside the screen's visible frame (a 1440 px viewport on a 1440 px screen with a menu bar shows 1314): a borderless one at the screen's corner is not.
            if (GetViewport() is not SubViewport) { GetWindow().Borderless = true; GetWindow().Position = new Vector2I(0, 0); }
            await SetSmokeWindowSizeAsync(new Vector2I(width, height));
            GD.Print($"{HdTextCode} smoke look window={SmokeViewportSize()}");
        }
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_SMOKE_HD") == "1")
        {
            _gameSettings = _gameSettings with { HdInterface = true };
            SyncInterfaceHd();
            GD.Print($"{HdTextCode} smoke look hd={InterfaceHd.Enabled} pack={(InterfaceHd.Pack is null ? "none" : InterfaceHd.Pack.Id)} text-font={(AreaHdText.Source is null ? "off" : "on")}");
        }
    }

    /// <summary>
    /// ARC-UI-4283 (stage "hd-text", only when named, no hero needed, the installed game): with the HD interface on, (AC5) the bytes 0x85, 0x92, 0x97, 0xE9 and 0xEF of the game's text draw their cp1252 glyphs, and (AC4) every installed text of
    /// the dialog (NPC lines in the 200 px bubble, replies in the band's row), the logbook (a column of the book), the schematic descriptions and the message window's skill and spell texts is laid out with the new advances beside the original's;
    /// a text that leaves its rectangle with the new advances and not with the original's fails the stage. The reports are printed per role. Nothing of the texts is kept.
    /// </summary>
    private async Task RunHdTextSmokeAsync()
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print($"{HdTextCode} hd-text smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_HD_TEXT_SMOKE_FAILED");
        }
        // The font is read with the HD interface on only (ARC-UI-6534); a fresh settings file has it off.
        var savedSetting = _gameSettings.HdInterface;
        _gameSettings = _gameSettings with { HdInterface = true };
        EnsureHdTextFont();
        _gameSettings = _gameSettings with { HdInterface = savedSetting };
        var fonts = TextFonts();
        var module = _arguments?.ModulePath;
        if (fonts is null || module is null) { GD.Print($"{HdTextCode} native-smoke hd-text SKIP (needs the installed game's text font)"); return; }
        var captureTo = System.Environment.GetEnvironmentVariable("ARC_AREA_HD_TEXT_CAPTURE");
        // A capture run of the "before" look (ARC_HD_TEXT_FONT=off) has no HD text font to check: it only saves its readbacks, of the two message texts the checking run named (ARC_AREA_HD_TEXT_PICKS=skill,spell).
        if (AreaHdText.Source is not AreaHdTextFont && captureTo is { Length: > 0 } && System.Environment.GetEnvironmentVariable("ARC_HD_TEXT_FONT") == "off")
        {
            var named = (System.Environment.GetEnvironmentVariable("ARC_AREA_HD_TEXT_PICKS") ?? "").Split(',').Select(part => int.TryParse(part, out var at) ? at : -1).ToArray();
            using var plain = OpenHdTextStack(module, Require);
            var plainCorpus = AreaHdTextCorpus.Load(plain);
            await HdTextCapturesAsync(captureTo, named.Length > 0 && named[0] >= 0 ? plainCorpus.SkillTexts[named[0]] : null, named.Length > 1 && named[1] >= 0 ? plainCorpus.SpellTexts[named[1]] : null, named.Length > 2 && named[2] >= 0 ? plainCorpus.NpcLines[named[2]] : null);
            GD.Print("ARC-UI-4283 native-smoke hd-text PASS {\"capture\":\"before\"}");
            return;
        }
        Require(AreaHdText.Source is AreaHdTextFont, "the HD text font file was not read");
        var font = (AreaHdTextFont)AreaHdText.Source!;
        string? skillPick = null, spellPick = null, bubblePick = null;
        _gameSettings = _gameSettings with { HdInterface = true };
        SyncInterfaceHd();
        try
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(InterfaceHd.Enabled && font.Active, "the HD interface switch is on");
            var face = fonts.Text;
            var hd = face.Font;
            var original = new AreaArtFont(face.Frames, allowHd: false);
            Require(face.Frames.All(frame => frame.Height == AreaHdTextFont.OriginalLineHeight), "the font's frames are the 15 rows the HD glyph cell assumes");
            // AC5: the five characters of the game data above ASCII (the viewer decodes the bytes as Latin-1; 0x85, 0x92 and 0x97 are cp1252 characters).
            var glyphReport = new List<string>();
            foreach (var value in new[] { 0x85, 0x92, 0x97, 0xE9, 0xEF })
            {
                var character = (char)value;
                Require(hd.Glyph(character) is { AdvanceFine: >= 0 } placed, $"byte {value:X2} has an HD glyph");
                var glyph = font.Glyph(value - AreaArtFont.FirstFrameCharacter);
                Require(glyph is { Rgba: not null }, $"byte {value:X2} has a picture");
                var ink = 0;
                for (var i = 3; i < glyph!.Rgba!.Length; i += 4) if (glyph.Rgba[i] != 0) ink++;
                Require(ink > 200, $"byte {value:X2} draws ink ({ink} picture pixels)");
                // The glyph is not another one: the same ink as the question mark or the letter it would fall back to would be a lost mapping.
                var other = font.Glyph('?' - AreaArtFont.FirstFrameCharacter)!;
                Require(!glyph.Rgba.AsSpan().SequenceEqual(other.Rgba), $"byte {value:X2} is not drawn as the question mark");
                var mapped = AreaHdText.Cp1252(value);
                glyphReport.Add($"{value:X2}=U+{(int)mapped:X4} adv={glyph.Metrics.AdvanceFine / (double)AreaArtGlyph.Fine:0.00} ink={ink} cell={glyph.Metrics.CellWidth}x{glyph.Metrics.CellHeight}");
            }
            GD.Print($"{HdTextCode} hd-text glyphs {string.Join("; ", glyphReport)}");
            // ARC-UI-4283: lining figures really drawn (not the font's default old-style ones): the ink's top row, bottom row and height of the digits and of H and x, in tenths of an original pixel above the baseline (row 12 of the cell).
            string InkRows(char c)
            {
                var picture = font.Glyph(c - AreaArtFont.FirstFrameCharacter);
                if (picture?.Rgba is not { } pixels) return $"{c}:none";
                var cellWidth = picture.Metrics.CellWidth * AreaHdTextFont.Raster;
                int top = int.MaxValue, bottom = int.MinValue;
                for (var i = 3; i < pixels.Length; i += 4)
                {
                    if (pixels[i] == 0) continue;
                    var row = i / 4 / cellWidth;
                    top = Math.Min(top, row); bottom = Math.Max(bottom, row);
                }
                var baseline = AreaHdTextFont.BaselineRow * AreaHdTextFont.Raster;
                return top == int.MaxValue ? $"{c}:blank" : $"{c}:{baseline - top}/{baseline - bottom - 1}";
            }
            GD.Print($"{HdTextCode} hd-text ink above-baseline top/bottom (tenths px): {string.Join(" ", "0123456789HWx".Select(InkRows))}");
            // AC4.
            using var stack = OpenHdTextStack(module, Require);
            var corpus = AreaHdTextCorpus.Load(stack);
            GD.Print($"{HdTextCode} hd-text corpus {corpus.Detail}");
            var line = AreaHdTextFont.OriginalLineHeight;
            int Rows(int height) => Math.Max(1, height / line);
            var column = AreaLogbookArtLayout.Columns[0];
            var description = AreaSchematicWindowLayout.Description;
            // The message window's body rectangles (0x5C7128 and 0x5C7138): 291 wide, the skill's 54 and the spell's 36 high.
            AreaHdTextRoleReport[] Roles(AreaArtFont hdFont) =>
            [
                AreaHdTextCheck.Role("dialog replies (band row)", corpus.Replies, original, hdFont, DialogReplyBand.MinWidth - DialogReplyBand.Margins, 1),
                AreaHdTextCheck.Role("dialog NPC lines (bubble)", corpus.NpcLines, original, hdFont, FloaterRules.BoxWidth, 0, AreaHdTextCheck.BubbleLayout(line)),
                AreaHdTextCheck.Role("logbook entries (book column)", corpus.Logbook, original, hdFont, column.Width, Rows(column.Height)),
                AreaHdTextCheck.Role("schematic descriptions", corpus.Schematics, original, hdFont, description.Width, Rows(description.Height)),
                AreaHdTextCheck.Role("message skill texts", corpus.SkillTexts, original, hdFont, 291, 0, AreaHdTextCheck.MessageLayout(line, 291, 54)),
                AreaHdTextCheck.Role("message spell texts", corpus.SpellTexts, original, hdFont, 291, 0, AreaHdTextCheck.MessageLayout(line, 291, 36)),
            ];
            var reports = Roles(hd);
            foreach (var report in reports) GD.Print($"{HdTextCode} hd-text layout {System.Text.Json.JsonSerializer.Serialize(report)}");
            // The glyph cells: ink the cell cut off (a descender below the line's 15 rows).
            var clipped = Enumerable.Range(1, 224).Select(frame => (Frame: frame, Glyph: font.Glyph(frame))).Where(pair => pair.Glyph is { ClippedRows: > 0 }).ToArray();
            GD.Print($"{HdTextCode} hd-text cells clipped={clipped.Length} {string.Join(",", clipped.Select(pair => $"{(char)(pair.Frame + 31)}:{pair.Glyph!.ClippedRows}"))}");
            Require(reports.All(report => report.Texts > 0), "every role has installed texts");
            // The wrap is the original's (the original glyph metrics decide every break; the HD glyphs are fitted into the line by scaling its pen positions), so no text takes a line more than with HD off, and no line's last glyph
            // ends nearer than 2 original pixels to the right edge. The scale a line needed is reported (the squeeze).
            foreach (var report in reports)
            {
                Require(report.NewlyLeaving == 0, $"{report.NewlyLeaving} {report.Role} fit with the original font and leave their rectangle with the HD text font: {string.Join(" | ", report.Samples)}");
                Require(report.Lines == report.OriginalLines, $"{report.Role}: {report.Lines} lines against the original's {report.OriginalLines}");
                Require(report.WidestLine <= report.Width - 2, $"{report.Role}: a line ends at {report.WidestLine} of {report.Width} original pixels (2 px slack)");
                Require(report.MinScale >= 0.85, $"{report.Role}: a line needed its advances scaled to {report.MinScale}");
            }
            // ARC-UI-4332 (AC2, AC3): every choice of the launcher's HD text font, each at its own pilot size: the layout check of the same texts (no text takes a line more than with the original's metrics, none leaves its rectangle,
            // nothing is clipped), the compression the fit needed (the smallest scale of a squeezed line, the number of squeezed lines), and the read-back of one known line through the real draw path (the glyph textures of the face).
            const string KnownLine = "Welcome to Tarant, stranger. 1234 gold";
            var chosenSource = AreaHdText.Source;
            var seen = new Dictionary<string, HdTextFontChoice>();
            try
            {
                foreach (var choice in Enum.GetValues<HdTextFontChoice>())
                {
                    var spec = AreaHdTextFontSpec.For(choice);
                    AreaHdTextFont? made = null;
                    if (spec is not null)
                    {
                        var data = AreaHdTextFont.ReadFile(spec);
                        Require(data is not null, $"{HdTextFontChoices.Label(choice)}: the font file was not found (assets/fonts/{spec.Folder}/{spec.FileName} or the package)");
                        made = AreaHdTextFont.FromData(data!, AreaHdTextFont.OriginalLineHeight, spec.Em, spec);
                        Require(made is not null, $"{HdTextFontChoices.Label(choice)}: the font did not read");
                    }
                    AreaHdText.Source = made;
                    AreaHdText.Original = choice == HdTextFontChoice.OriginalFont;
                    Require(!AreaHdText.Original || !face.IsHd('A' - AreaArtFont.FirstFrameCharacter), "the original's font draws no HD letter");
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    var perFont = Roles(new AreaArtFont(face.Frames));
                    foreach (var report in perFont)
                    {
                        Require(report.NewlyLeaving == 0, $"{HdTextFontChoices.Label(choice)}: {report.NewlyLeaving} {report.Role} leave their rectangle: {string.Join(" | ", report.Samples)}");
                        Require(report.Lines == report.OriginalLines, $"{HdTextFontChoices.Label(choice)}: {report.Role}: {report.Lines} lines against the original's {report.OriginalLines}");
                        // The old HD font draws the original's own metrics (no squeeze, no slack): its lines end where the original's do, up to the rectangle's edge.
                        Require(made is null || report.WidestLine <= report.Width - 2, $"{HdTextFontChoices.Label(choice)}: {report.Role}: a line ends at {report.WidestLine} of {report.Width} original pixels");
                        Require(report.MinScale >= 0.85, $"{HdTextFontChoices.Label(choice)}: {report.Role}: a line needed its advances scaled to {report.MinScale}");
                    }
                    var cells = made is null ? 0 : Enumerable.Range(1, 224).Count(frame => made.Glyph(frame) is { ClippedRows: > 0 });
                    var width = new AreaArtFont(face.Frames).Measure(KnownLine).Width;
                    var originalWidth = original.Measure(KnownLine).Width;
                    string readback;
                    if (made is null)
                    {
                        Require(width == originalWidth, $"a font without a file lays the known line out with the original's metrics: {width} against {originalWidth}");
                        readback = "bitmap";
                    }
                    else
                    {
                        // The known line's glyphs as the draw path takes them: each one's texture exists, the picture it is made from has ink, and the line's picture hash differs from every other face's.
                        var hash = System.Security.Cryptography.SHA256.Create();
                        var ink = 0;
                        foreach (var c in KnownLine.Where(c => c != ' '))
                        {
                            var frame = c - AreaArtFont.FirstFrameCharacter;
                            Require(face.IsHd(frame) && face.Texture(frame, AreaArtTextBlend.Coverage) is not null, $"{HdTextFontChoices.Label(choice)}: '{c}' has no HD text texture");
                            var picture = made.Glyph(frame)!.Rgba!;
                            hash.TransformBlock(picture, 0, picture.Length, null, 0);
                            for (var i = 3; i < picture.Length; i += 4) if (picture[i] != 0) ink++;
                        }
                        hash.TransformFinalBlock([], 0, 0);
                        var digest = Convert.ToHexString(hash.Hash!)[..12];
                        Require(!seen.TryGetValue(digest, out var twin), $"{HdTextFontChoices.Label(choice)} reads back as {twin}");
                        seen[digest] = choice;
                        Require(width != originalWidth || ink > 0, "the known line draws");
                        readback = $"line {width}px (original {originalWidth}px) ink={ink} hash={digest}";
                    }
                    var squeezed = perFont.Sum(report => report.Squeezed);
                    GD.Print($"{HdTextCode} hd-text font {HdTextFontChoices.Name(choice)} em={(spec?.Em ?? 0):0.0} readback {readback} cells-clipped={cells} squeezed={squeezed} minScale={perFont.Min(report => report.MinScale):0.000} "
                        + string.Join(" ", perFont.Select(report => $"[{report.Role.Split(' ')[0]}:{report.Texts}t/{report.Squeezed}sq/min{report.MinScale:0.000}]")));
                    // ARC-UI-4332: HD off is the original's layout for the same text whatever the choice (the font is inactive).
                    if (made is not null)
                    {
                        _gameSettings = _gameSettings with { HdInterface = false }; SyncInterfaceHd();
                        Require(new AreaArtFont(face.Frames).Measure(KnownLine).Width == originalWidth, "HD off: the known line is the original's width");
                        _gameSettings = _gameSettings with { HdInterface = true }; SyncInterfaceHd();
                    }
                }
            }
            finally { (AreaHdText.Source, AreaHdText.Original) = (chosenSource, _launcherSettings.HdTextFont == HdTextFontChoice.OriginalFont); }
            var spells = reports.Single(report => report.Role.Contains("spell"));
            // The message window's two capture texts are chosen here, with the HD text font on, so every look of a capture run shows the same two: a skill description (the longest that fits its three rows in the original) and the first spell description that needs a third line.
            skillPick = corpus.SkillTexts.Where(text => AreaHdTextCheck.Layout(original, text, 291, 0, AreaHdTextCheck.MessageLayout(line, 291, 54)) is { Leaves: false }).OrderByDescending(text => text.Length).FirstOrDefault();
            spellPick = corpus.SpellTexts.Where(text => !AreaHdTextCheck.Layout(original, text, 291, 0, AreaHdTextCheck.MessageLayout(line, 291, 36)).Leaves).OrderBy(text => AreaHdTextCheck.Layout(hd, text, 291, 0, AreaHdTextCheck.MessageLayout(line, 291, 36)).MinScale).First();
            // The bubble line the HD advances squeeze most among those that the layer's bubble layout holds whole in the original (its smallest scale is the capture's worst case).
            bubblePick = corpus.NpcLines.Where(text => !AreaHdTextCheck.Layout(original, text, FloaterRules.BoxWidth, 0, AreaHdTextCheck.BubbleLayout(line)).Leaves)
                .OrderBy(text => AreaHdTextCheck.Layout(hd, text, FloaterRules.BoxWidth, 0, AreaHdTextCheck.BubbleLayout(line)).MinScale).First();
            if (captureTo is { Length: > 0 })
            {
                var picked = (System.Environment.GetEnvironmentVariable("ARC_AREA_HD_TEXT_PICKS") ?? "").Split(',').Select(part => int.TryParse(part, out var at) ? at : -1).ToArray();
                if (picked.Length > 1 && picked[0] >= 0 && picked[1] >= 0) (skillPick, spellPick) = (corpus.SkillTexts[picked[0]], corpus.SpellTexts[picked[1]]);
                if (picked.Length > 2 && picked[2] >= 0) bubblePick = corpus.NpcLines[picked[2]];
                GD.Print($"{HdTextCode} hd-text picks skill={(skillPick is null ? -1 : corpus.SkillTexts.ToList().IndexOf(skillPick))},spell={(spellPick is null ? -1 : corpus.SpellTexts.ToList().IndexOf(spellPick))},bubble={(bubblePick is null ? -1 : corpus.NpcLines.ToList().IndexOf(bubblePick))} scale={(bubblePick is null ? 0 : AreaHdTextCheck.Layout(hd, bubblePick, FloaterRules.BoxWidth, FloaterRules.BoxLines).MinScale):0.000}");
            }
            GD.Print("ARC-UI-4283 native-smoke hd-text PASS " + System.Text.Json.JsonSerializer.Serialize(new { spellsCut = spells.NewlyLeaving, bubbleNewlyOverFive = reports[1].NewlyLeaving, minScale = reports.Min(report => report.MinScale), glyphsMade = font.Made }));
        }
        finally
        {
            _gameSettings = _gameSettings with { HdInterface = savedSetting };
            SyncInterfaceHd();
        }
        if (captureTo is { Length: > 0 }) await HdTextCapturesAsync(captureTo, skillPick, spellPick, bubblePick);
    }

    private static ContentStack OpenHdTextStack(string module, Action<bool, string> require)
    {
        var found = AreaContentRoot.Discover(module);
        require(found.Status == AreaContentRootStatus.Ready, "the game folder: " + found.Detail);
        var opened = ContentStack.OpenShared(found.Plan!);
        require(opened.Status == ContentStackStatus.Ready, "the content stack: " + opened.Status);
        return opened.Stack!;
    }

    /// <summary>
    /// ARC-UI-4283: with ARC_AREA_HD_TEXT_CAPTURE=PREFIX (and --hero) the stage saves readbacks of the real windows that show Flare12 text, in the look the run was given (<see cref="ApplySmokeLookAsync"/>): PREFIX-message-skill, -message-spell (the message window
    /// with a skill hint and with a spell hint that needs a third line), -tooltip (an art tip on a control, as the sheet's and the schematics' hints: "Dexterity: 6\nMinimum level: 3"), -dialog (the first speaker's conversation), -logbook-rumors, -logbook-quests and -schematic. A look for the
    /// graphics report only: it changes the live session (a few rumors and quests are added) and judges nothing; a window that cannot be opened is said and left out.
    /// </summary>
    private async Task HdTextCapturesAsync(string prefix, string? skill, string? spell, string? bubble = null)
    {
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(prefix + "-x.png"))!);
        async Task Shot(string name)
        {
            for (var i = 0; i < 4; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            if (image.SavePng($"{prefix}-{name}.png") != Error.Ok) throw new InvalidOperationException("AREA_HD_TEXT_CAPTURE_FAILED");
            GD.Print($"{HdTextCode} capture {name} {image.GetWidth()}x{image.GetHeight()} hd={InterfaceHd.Enabled} text-font={(AreaHdText.Source is { Active: true } ? "on" : "off")}");
        }
        if (_areaSession is not { } session || _conversationHost is not { } host || _readyArea is not { } area || _worldActor.Session is not AreaGridSession grid)
        { GD.Print($"{HdTextCode} capture SKIP (needs --hero and an area session)"); return; }
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var bars = _gameBarForSelfTest;
        var hudWas = _hud?.Visible ?? false;
        _worldFocusSimulationForSelfTest = true; _worldFocused = true; _gameBarForSelfTest = true;
        try
        {
            // The bars (the message window is the bottom one) and no diagnostic palette over the view.
            for (long until = 0; _gameBarPanel is not { Visible: true } && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (_hud is not null) _hud.Visible = false;
            // The message window: a skill hint and a spell hint (the spell description needs a third line with the HD text font at 12.4 pixels per em).
            if (skill is not null)
            {
                PostMessage(new AreaMessageEntry(AreaMessageKind.SkillHint, "Skill", "", skill), "hd-text capture");
                await Shot("message-skill");
            }
            if (spell is not null)
            {
                PostMessage(new AreaMessageEntry(AreaMessageKind.SpellHint, "Spell", "Willpower: 5", spell) { Value = "Cost: 6" }, "hd-text capture");
                await Shot("message-spell");
            }
            ClearLevelMessages();
            // The most squeezed bubble line over the hero (persistent, so it waits for the shot).
            if (bubble is not null)
            {
                Bubble(HeroFloater, bubble, persistent: true);
                await Shot("bubble");
                FloaterLayer().Bubbles.Remove(HeroFloater);
            }
            // An art tip (the popup of the sheet's and the windows' hints) with real-looking numbers; it waits its half second.
            var tipLayer = new CanvasLayer { Name = "HdTextTip", Layer = 50 };
            var tipButton = new Button { Position = new Vector2(400, 240), Size = new Vector2(80, 28), FocusMode = Control.FocusModeEnum.None };
            tipLayer.AddChild(tipButton); AddChild(tipLayer);
            try
            {
                AreaArtTip.Set(tipButton, "Dexterity: 6\nMinimum level: 3\nHealing Salve costs 1,204 gold");
                AreaArtTipPopup.Enter(tipButton);
                var start = Time.GetTicksMsec();
                while (Time.GetTicksMsec() - start < 5000 && AreaArtTipProbes.ShownForSelfTest(GetTree()).Length == 0) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await Shot("tooltip");
                AreaArtTipPopup.Leave(tipButton);
                // ARC-UI-4332: the characters of the game's text above ASCII (bytes as the viewer decodes them: 0x91/0x92 quotes, 0x93/0x94 double quotes, 0x85 ellipsis, 0x97 dash, then Latin-1 letters) and the digits, drawn through the same tip path.
                AreaArtTip.Set(tipButton, "0123456789 ABCDEFGH abcdefgh\n\u0091single\u0092 \u0093double\u0094 dash\u0097 ellipsis\u0085\n\u00e9\u00f1\u00fc\u00ef\u00e8\u00e0\u00f6\u00e4 \u00a7 1,204 gold: 35%");
                AreaArtTipPopup.Enter(tipButton);
                start = Time.GetTicksMsec();
                while (Time.GetTicksMsec() - start < 5000 && AreaArtTipProbes.ShownForSelfTest(GetTree()).Length == 0) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await Shot("glyphs");
                AreaArtTipPopup.Leave(tipButton);
            }
            finally { tipLayer.QueueFree(); }
            // A speaker: the hero is put within reach and its conversation is begun.
            var map = new AreaMapRuntime(area.Snapshot, grid.Snapshot, grid.Chart);
            var commands = area.Plan.Commands.Where(c => c.Identity is not null).GroupBy(c => c.Identity!.Value).ToDictionary(g => g.Key, g => g.First());
            _worldFocused = true; SelectSimulatedPadForSelfTest();
            for (long until = 0; _hoverNames is null && SmokeWaiting(ref until);) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); AdoptHoverNames(); }
            _ = HoverIndex();
            foreach (var speaker in host.Speakers.Where(s => SpeakerPresent(s) && commands.ContainsKey(s.Row.Key)).Take(8))
            {
                var at = map.Chart.ToChart(new(speaker.WorldX, speaker.WorldY));
                CellCoord placed;
                try { placed = AreaSmokeStandable(map, at, host.Profile.Reach); } catch (InvalidOperationException) { continue; }
                AreaSmokePlace(map, placed);
                // The conversation is begun as the stream smoke begins one; the pointer's press is the player's route and is the talk smoke's to check.
                BeginConversation(speaker);
                AreaSmokeFramesUntilConversation();
                GD.Print($"{HdTextCode} capture speaker script={speaker.ScriptId} conversation={ConversationOpen} voice={_voiceStart?.Status}");
                if (!ConversationOpen) continue;
                await Shot("dialog");
                EndConversation();
                break;
            }
            // The logbook: some rumors and quests, then the book's rumors and quests pages.
            var intelligence = session.QueryHeroDialogFacts()?.Intelligence ?? AreaLogbook.NoHeroIntelligence;
            for (long until = 0; _logbookTexts is null && SmokeWaiting(ref until);) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); AdoptLogbookTexts(); }
            if (_logbookTexts is { Status: AreaLogbookTextsStatus.Ready, Texts: { } texts } && LogbookArtLook() is not null)
            {
                var quests = Enumerable.Range(LogbookTexts.FirstQuest, LogbookTexts.LastQuest - LogbookTexts.FirstQuest + 1)
                    .Where(quest => texts.QuestDescription(quest, intelligence) is not null && session.QueryQuest(quest) is null).Take(14).ToArray();
                foreach (var rumor in Enumerable.Range(SessionStoryLimits.FirstRumor, SessionStoryLimits.MaxRumors)
                    .Where(rumor => texts.RumorText(rumor, intelligence) is not null && session.QueryRumor(rumor) is null && !session.QueryRumorQuelled(rumor)).Take(40))
                    session.LearnRumor(session.Version, rumor);
                foreach (var quest in quests) session.SetQuestState(session.Version, quest, SessionQuestState.Accepted);
                InventoryKey(Key.L);
                _logbookTab = AreaLogbookTab.Rumors; SyncAreaLogbook();
                await Shot("logbook-rumors");
                SelectLogbookTab(AreaLogbookTab.Quests); await Shot("logbook-quests");
                InventoryKey(Key.L);
            }
            else GD.Print($"{HdTextCode} capture logbook SKIP (texts or art not read)");
            // The schematic window on its first page (the selected schematic's description).
            for (long until = 0; AdoptSchematicArt() is null && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (AdoptSchematicArt() is { Ready: true })
            {
                OpenSchematics();
                await Shot("schematic");
                CloseWindowMode(InterfaceMode.Schematic);
            }
            else GD.Print($"{HdTextCode} capture schematic SKIP (art not read)");
        }
        finally { _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused; _gameBarForSelfTest = bars; if (_hud is not null) _hud.Visible = hudWas; }
    }
}
