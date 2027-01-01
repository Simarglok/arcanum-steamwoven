using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerAreaCreationEditor.cs; the game names none of them.
public partial class ViewerToolsApp
{
    private bool CharacterEditorShown => _editorPanel?.IsOpen == true;

    /// <summary>ARC-UI-147: the menu smoke's editor part, on the game's data: the editor shows the character sheet's original look (art 22 and the
    /// strips with the shop's Accept and Back buttons, the draft's portrait and numbers) at the menu screen's (0, 41); a + and a − pressed by the
    /// pointer on the art act on the draft (the − at the start is refused with the original's text in the menu's note line), a release in the close
    /// rectangle does not close it (CM3), and a tab shows the spells page. ARC_AREA_EDITOR_CAPTURE=PATH.png saves readbacks of the skills page
    /// (PATH-skills.png), the spells page (PATH-spells.png) and the schemes page (PATH-schemes.png). The + of willpower (row 7) is the pointer's, as the stage's next lines expect.</summary>
    private async Task CharacterEditorArtForSmoke(Action<bool, string> require)
    {
        async Task Frames(int count)
        {
            for (var i = 0; i < count; i++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            }
        }
        // ARC-DEV-3858: no press is left held across a frame, where the engine's hover drop can take it away.
        async Task Click(Vector2 at)
        {
            foreach (var pressed in new[] { true, false })
                GetViewport().PushInput(new InputEventMouseButton
                {
                    ButtonIndex = MouseButton.Left, Pressed = pressed, Position = at, GlobalPosition = at, ButtonMask = pressed ? MouseButtonMask.Left : 0,
                });
            await Frames(1);
        }
        var panel = _mainMenuPanel!;
        var editor = _editorPanel!;
        require(editor.ArtMode && panel.ShopArtMode && !panel.PanelVisibleForSelfTest() && !editor.PanelVisibleForSelfTest() && _sheetArtContent is { ArtReady: true },
            "the editor shows the sheet's original look with the shop's strips and buttons: " + _sheetArtContent?.Detail);
        var art = editor._artView!;
        await Frames(2);
        require(art.ViewForSelfTest() is { UnspentPoints: 5 } && art.PortraitForSelfTest(), $"the draft's sheet and portrait: {art.ViewForSelfTest()?.UnspentPoints} portrait={art.PortraitForSelfTest()}");
        var (wx, wy, _, _) = AreaShopArtLayout.Window;
        require(art.PointForSelfTest(0, 0).DistanceTo(panel._shopArt.ScreenPointForSelfTest(wx, wy)) < 1, "the sheet stands at the menu screen's (0, 41)");
        if (ColumnMenuSmokeOn())
        {
            // ARC-UI-2924: in the column layout the editor stands in the fitted plate like the shop it shares its strips with: the screen's place, the black beside it, the strips' Accept and Back and the sheet's + − and tab hit where the plan draws them.
            var (plusX, plusY) = AreaCharacterSheetArtLayout.Plus(7);
            var (minusX, minusY) = AreaCharacterSheetArtLayout.Minus(3);
            var tabSpells = AreaCharacterSheetArtLayout.Tab(AreaSheetTab.Spells);
            (string Name, int X, int Y)[] spots =
            [
                .. ShopStripSpots(),
                ($"Plus:7", plusX, plusY + wy), ($"Minus:3", minusX, minusY + wy), ($"Tab:{(int)AreaSheetTab.Spells}", tabSpells.X, tabSpells.Y + wy),
            ];
            await TwoStripScreenColumnForSmoke("editor", () => (art.Position - new Vector2(0, wy * art.Scale.X), art.Scale.X), () => art.PointForSelfTest(0, 0),
                () => panel._shopArt._hovered is { } shopButton ? shopButton.ToString() : art.HoveredForSelfTest() is { } hit ? $"{hit.Kind}:{hit.Index}" : null, spots, require, Frames, KitEditorView);
        }
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_EDITOR_CAPTURE") is { Length: > 0 } capture)
        {
            using var image = GetViewport().GetTexture().GetImage();
            require(image.SavePng(System.IO.Path.ChangeExtension(capture, null) + "-skills.png") == Error.Ok, "the skills page capture saved to " + capture);
        }
        var presses = _mainMenu!.Creation!.Presses.Count;
        // A − at the start values is refused with the original's text in the note line; the draft and the presses stay.
        var (mx, my) = AreaCharacterSheetArtLayout.Minus(3);
        await Click(art.PointForSelfTest(mx + 5, my + 5));
        // ARC-UI-3120: the refusal is the original's type-4 message in the bottom message window (icon 442, ML4, ML5), not the note line at the top.
        var (messageLog, messageView) = (panel.MessageLog, panel._messageView);
        require(_mainMenu.Creation.Presses.Count == presses && _mainMenu.Notice is null && panel.ArtNoteForSelfTest().Length == 0 && panel.MessageWindowShownForSelfTest
            && messageLog.Shown is { Kind: AreaMessageKind.Message, Title: { Length: > 0 } refusal } && messageView.ShownKindForSelfTest() == AreaMessageKind.Message
            && messageView.IconForSelfTest() == AreaMessageLayout.Icon(AreaMessageKind.Message) && messageView.ShownTextForSelfTest().Length > 0 && refusal.StartsWith(messageView.ShownTextForSelfTest()[..Math.Min(8, messageView.ShownTextForSelfTest().Length)], StringComparison.Ordinal),
            $"a − at the start is refused with the original's text in the bottom message window: '{messageLog.Shown?.Title}' shown='{messageView.ShownTextForSelfTest()}' icon={messageView.IconForSelfTest()} note='{panel.ArtNoteForSelfTest()}'");
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_EDITOR_CAPTURE") is { Length: > 0 } noteCapture)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var noteImage = GetViewport().GetTexture().GetImage();
            require(noteImage.SavePng(System.IO.Path.ChangeExtension(noteCapture, null) + "-note.png") == Error.Ok, "the note capture saved to " + noteCapture);
        }
        // ARC-UI-3120: a hover is dropped for 3 s after the refusal (0x552770); then the pointer on the alignment gauge (region 102) writes its charedit.mes text (type 6, icon 444), on Accept the
        // button's hint (MainMenu.mes 6999, a new line, 7003), and leaving the buttons or the gauge blanks the window, the history staying (ML10); the type-12 stat text carries no cost.
        // ARC-DEV-3858: a smoke window is a real window, and its engine can take a view's hover away at any frame (see BarSmokePointer), so each motion and what it lights and
        // writes have no frame between them; a capture's frames come after the checks, with the pointer brought on again.
        void Motion(Vector2 at) => GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at });
        Motion(art.PointForSelfTest(40, 160));
        editor.RestForSelfTest();
        require(messageLog.Shown is { Kind: AreaMessageKind.Message }, $"a hover within 3 s of a refusal is dropped: {messageLog.Shown?.Kind}");
        _messageClockShiftForSelfTest += AreaMessageLog.QuietMilliseconds + 1;
        var hoverMove = art.PointForSelfTest(41, 161);
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_EDITOR_CAPTURE") is { Length: > 0 } movingCapture)
        {
            // A pointer that keeps moving over the gauge: a move in every frame, so no frame tells a rest.
            for (var i = 0; i < 12; i++) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); Motion(art.PointForSelfTest(40 + i % 2, 160)); }
            using var movingImage = GetViewport().GetTexture().GetImage();
            require(movingImage.SavePng(System.IO.Path.ChangeExtension(movingCapture, null) + "-moving.png") == Error.Ok, "the moving capture saved");
        }
        Motion(hoverMove);
        // The text comes with the pointer's rest (ledger R6473-1).
        require(messageLog.Shown is not { Kind: AreaMessageKind.Hover }, $"a move over the gauge writes nothing: '{messageLog.Shown?.Title}'");
        require(editor.RestForSelfTest(), "the pointer rested on the gauge");
        var alignmentText = art.Texts.Hint(102);
        require(alignmentText is { Length: > 0 } && messageLog.Shown is { Kind: AreaMessageKind.Hover } hovered && hovered.Title == alignmentText && messageView.IconForSelfTest() == AreaMessageLayout.Icon(AreaMessageKind.Hover)
            && messageView.ShownTextForSelfTest().Length > 0, $"the alignment gauge's hover is written to the bottom message window: '{messageLog.Shown?.Title}' / '{messageView.ShownTextForSelfTest()}'");
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_EDITOR_CAPTURE") is { Length: > 0 } hoverCapture)
        {
            Motion(hoverMove);
            editor.RestForSelfTest();
            await Frames(2);
            using var hoverImage = GetViewport().GetTexture().GetImage();
            require(hoverImage.SavePng(System.IO.Path.ChangeExtension(hoverCapture, null) + "-hover.png") == Error.Ok, "the hover capture saved");
        }
        var (_, acceptX, acceptY) = AreaShopArtLayout.Button(AreaShopArtButton.Accept);
        var acceptAt = panel._shopArt.ScreenPointForSelfTest(acceptX + 15, acceptY + 15);
        // The pointer comes onto Accept from the strip beside the buttons, so Accept is a real hover entry (it posts the hint).
        var beside = panel._shopArt.ScreenPointForSelfTest(AreaPremadeBrowserArtLayout.ScreenWidth / 2, 5);
        void EnterAccept()
        {
            Motion(beside);
            require(panel._shopArt._hovered is null, $"the strip beside the buttons lights none: {panel._shopArt._hovered}");
            Motion(acceptAt);
            require(panel._shopArt._hovered == AreaShopArtButton.Accept, $"the pointer over Accept lights it: {panel._shopArt._hovered} at={acceptAt}");
        }
        EnterAccept();
        var (hintTitle, hintBody) = (_mainMenu.Texts.Original(AreaMainMenuTexts.ButtonHintTitle), _mainMenu.Texts.Original(AreaShopArtLayout.AcceptHint));
        require(hintTitle is not null && hintBody is not null ? messageLog.Shown is { Kind: AreaMessageKind.Hover } hint && hint.Title == hintTitle + "\n" + hintBody : messageLog.Shown is { Kind: AreaMessageKind.Message },
            $"the pointer on Accept writes its hint: '{messageLog.Shown?.Title}' (expected '{hintTitle}' + '{hintBody}')");
        var leaveAt = art.PointForSelfTest(400, 5);
        Motion(leaveAt);
        require(messageLog.Shown is null && messageView.ShownTextForSelfTest().Length == 0 && messageLog.Viewed is { Kind: AreaMessageKind.Message }, $"leaving the button blanks the window and keeps the history: {messageLog.Shown?.Kind} viewed={messageLog.Viewed?.Kind}");
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_EDITOR_CAPTURE") is { Length: > 0 } leaveCapture)
        {
            await Frames(2);
            using var leaveImage = GetViewport().GetTexture().GetImage();
            require(leaveImage.SavePng(System.IO.Path.ChangeExtension(leaveCapture, null) + "-leave.png") == Error.Ok, "the window after the leave capture saved");
        }
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_EDITOR_CAPTURE") is { Length: > 0 } hintCapture)
        {
            EnterAccept();
            await Frames(2);
            using var hintImage = GetViewport().GetTexture().GetImage();
            require(hintImage.SavePng(System.IO.Path.ChangeExtension(hintCapture, null) + "-hint.png") == Error.Ok, "the hint capture saved");
            Motion(leaveAt);
        }
        // A release in the close rectangle does not close the editor (the close rectangle is the interface modes 1 and 2's).
        var close = AreaCharacterSheetArtView.CloseRectangle;
        await Click(art.PointForSelfTest(close.X + 20, close.Y + 20));
        require(CharacterEditorShown && _mainMenu.Window == AreaMenuWindow.CharacterEditor, "a release in the close rectangle did not close the editor");
        // The spells tab shows the spells page in the original's look.
        var spellsTab = AreaCharacterSheetArtLayout.Tab(AreaSheetTab.Spells);
        await Click(art.PointForSelfTest(spellsTab.X + 5, spellsTab.Y + 5));
        await Frames(2);
        require(art.Tab == AreaSheetTab.Spells && (!editor._spellsReady || art.Spells.Visible), $"the spells tab: {art.Tab} spells art={editor._spellsReady}");
        if (editor._spellsReady)
        {
            // ARC-UI-3231 (0x5529C0 case 8): the pointer over a spell row writes the spell hint (the college's icon from the menu's message art, the name, the minimum
            // willpower, the cost, the description) to the bottom message window; the first college's first row, the log's 3 s rule passed.
            _messageClockShiftForSelfTest += AreaMessageLog.QuietMilliseconds + 1;
            var (spx, spy) = AreaCharacterSheetSpellsLayout.Icon(0);
            Motion(art.Spells.PointForSelfTest(spx + 5, spy + 5));
            editor.RestForSelfTest();
            await Frames(2);
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_EDITOR_CAPTURE") is { Length: > 0 } hintCapture2)
            {
                using var spellHintImage = GetViewport().GetTexture().GetImage();
                require(spellHintImage.SavePng(System.IO.Path.ChangeExtension(hintCapture2, null) + "-spellhint.png") == Error.Ok, "the spell hint capture saved");
            }
            require(messageLog.Shown is { Kind: AreaMessageKind.SpellHint, Title.Length: > 0, Line.Length: > 0, Icon: { } spellIcon } && spellIcon == Arcanum.Presentation.Hud.HotkeyBarRules.CollegeIcon(0)
                && messageView.IconForSelfTest() == spellIcon && messageView.ShownTextForSelfTest().Length > 0
                && _arguments?.ModulePath is { } smokeModule && AreaGameBarTexts.LoadModule(smokeModule) is { } barTexts && messageLog.Shown == AreaHoverDescriptions.SpellHint(0, AreaHoverDescriptions.SpellRow(_mainMenu!.Editor!.Draft, _spellData?.Data, 0), _spellData?.Data, barTexts),
                $"the editor's spell hover writes the spell hint: {messageLog.Shown?.Kind} icon={messageLog.Shown?.Icon} view icon={messageView.IconForSelfTest()}");
            // The number of the draft hero under the Steamwoven rules, by his aptitude as it stands; none under the Original rules.
            var draft = _mainMenu!.Editor!.Draft;
            var (tells, aptitude) = (!draft.Rules.Interface.ActionChancesHidden, Math.Max(0, draft.QueryHeroStats()!.GetEffective(Arcanum.Simulation.Character.CharacterStat.MagickTechAptitude)));
            foreach (var (spell, name, min, max) in new[] { (55, "Damage: ", 3, 40), (30, "Resistances: +", 25, 50) })
                require(editor.SpellEntry?.Invoke(spell)?.Amount is { } amount && (tells ? amount.StartsWith($"{name}{min + (max - min) * aptitude / 100}", StringComparison.Ordinal) : amount.Length == 0),
                    $"the editor's hint of spell {spell} tells the draft's number at aptitude {aptitude}: '{editor.SpellEntry?.Invoke(spell)?.Amount}'");
            Motion(leaveAt);
        }
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_EDITOR_CAPTURE") is { Length: > 0 } capture2)
        {
            using var image = GetViewport().GetTexture().GetImage();
            require(image.SavePng(System.IO.Path.ChangeExtension(capture2, null) + "-spells.png") == Error.Ok, "the spells page capture saved");
        }
        var skillsTab = AreaCharacterSheetArtLayout.Tab(AreaSheetTab.Skills);
        await Click(art.PointForSelfTest(skillsTab.X + 5, skillsTab.Y + 5));
        // The + of willpower by the pointer: the draft changes, the press is recorded and the unspent points fall.
        var (px, py) = AreaCharacterSheetArtLayout.Plus(7);
        await Click(art.PointForSelfTest(px + 5, py + 5));
        require(_mainMenu.Creation.Presses.Count == presses + 1 && editor._statsView is { UnspentPoints: 4 } && editor._statsView.Rows[7].Value == 9,
            $"a + on willpower by the pointer: presses={_mainMenu.Creation.Presses.Count} {editor._statsView?.UnspentPoints}");
        await HeldStatForSmoke(art, editor, new Vector2(px + 5, py + 5), require);
        // ARC-UI-3155 (ML10): the successful press blanked the message window (0x550720): nothing drawn, the stored refusal stays in the history.
        require(messageLog.Shown is null && messageView.ShownTextForSelfTest().Length == 0 && messageLog.Viewed is { Kind: AreaMessageKind.Message },
            $"a successful + blanks the bottom message window and keeps the history: shown={messageLog.Shown?.Kind} text='{messageView.ShownTextForSelfTest()}' viewed={messageLog.Viewed?.Kind}");
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_EDITOR_CAPTURE") is { Length: > 0 } blankCapture)
        {
            await Frames(2);
            using var blankImage = GetViewport().GetTexture().GetImage();
            require(blankImage.SavePng(System.IO.Path.ChangeExtension(blankCapture, null) + "-blank.png") == Error.Ok, "the blanked window capture saved");
        }
        // ARC-UI-1792: the schemes tab shows the scheme page in the editor too; a release on a row stores the scheme in the draft and in the character
        // (the start replays it), and the smoke puts the first scheme back for the stages after it.
        var schemesTab = AreaCharacterSheetArtLayout.Tab(AreaSheetTab.Schemes);
        await Click(art.PointForSelfTest(schemesTab.X + 5, schemesTab.Y + 5));
        await Frames(2);
        var schemes = art.Schemes;
        require(art.Tab == AreaSheetTab.Schemes, $"the schemes tab: {art.Tab}");
        if (editor._schemesReady)
        {
        require(schemes.Visible && schemes._view is { Entries.Count: > 0 },
            $"the schemes tab shows the scheme page in the editor: visible={schemes.Visible}");
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_EDITOR_CAPTURE") is { Length: > 0 } capture3)
        {
            using var image = GetViewport().GetTexture().GetImage();
            require(image.SavePng(System.IO.Path.ChangeExtension(capture3, null) + "-schemes.png") == Error.Ok, "the schemes page capture saved");
        }
        var startScheme = _mainMenu.Editor!.Draft.QueryHero()!.Advancement.AutoLevelScheme;
        var pressedRow = schemes._view!.Entries[0].Number == startScheme ? 1 : 0;
        var chosen = AreaCharacterSheetSchemesLayout.EntryAt(schemes._view, schemes._scroll, pressedRow)!;
        var (sx, sy, _, _) = AreaCharacterSheetSchemesLayout.Row(pressedRow);
        var beforeSchemePresses = _mainMenu.Creation.Presses.Count;
        await Click(schemes.PointForSelfTest(sx + 5, sy + 5));
        require(_mainMenu.Creation.Scheme == chosen.Number && _mainMenu.Editor.Draft.QueryHero()!.Advancement.AutoLevelScheme == chosen.Number
            && _mainMenu.Creation.Presses.Count == beforeSchemePresses, $"a release on a row stores its scheme in the draft and the character: {_mainMenu.Creation.Scheme} vs {chosen.Number}");
        require(schemes._view?.Scheme == chosen.Number && schemes._view.SchemeName == chosen.Name, "the page names the chosen scheme at the top");
        _mainMenu.Editor.PressScheme(startScheme);
        }
        RenderMainMenu();
        var backTab = AreaCharacterSheetArtLayout.Tab(AreaSheetTab.Skills);
        await Click(art.PointForSelfTest(backTab.X + 5, backTab.Y + 5));
        GD.Print("ARC-UI-147 native-smoke character editor art PASS " + System.Text.Json.JsonSerializer.Serialize(new { _sheetArtContent!.Detail, Presses = _mainMenu.Creation.Presses.Count }));
    }

    /// <summary>ARC-UI-5430: the + of willpower held over the engine's own frames: one point on the press, one more past 250 ms, none once the button is up; then the − gives both points back, so the draft is as it was. The input is the view's own
    /// (a smoke window's engine can take a GUI grab away between frames, ARC-DEV-3858).</summary>
    private async Task HeldStatForSmoke(AreaCharacterSheetArtView art, AreaCharacterSheetPanel editor, Vector2 plus, Action<bool, string> require)
    {
        void Button(Vector2 at, bool pressed) => art._GuiInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = pressed, Position = at, GlobalPosition = at });
        int Points() => editor._statsView!.UnspentPoints;
        var before = Points();
        var started = Time.GetTicksMsec();
        AreaHeldButton.DownForSelfTest = true;
        Button(plus, true);
        require(Points() == before - 1, $"a held + takes a point on the press: {before} -> {Points()}");
        while (Points() == before - 1 && Time.GetTicksMsec() - started < 5000) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var waited = Time.GetTicksMsec() - started;
        // The button comes up and the view hears nothing of it: the hold ends by itself.
        AreaHeldButton.DownForSelfTest = false;
        started = Time.GetTicksMsec();
        while (Time.GetTicksMsec() - started < 600) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        AreaHeldButton.DownForSelfTest = null;
        Button(plus, false);
        require(Points() == before - 2 && waited > 250, $"a held + takes one more point past 250 ms: {before} -> {Points()} after {waited} ms");
        var (mx, my) = AreaCharacterSheetArtLayout.Minus(7);
        foreach (var pressed in new[] { true, false, true, false }) Button(new Vector2(mx + 5, my + 5), pressed);
        require(Points() == before, $"two presses of the - give both points back: {Points()}");
        GD.Print($"ARC-UI-5430 native-smoke held plus PASS repeatAfterMs={waited}");
    }
}
