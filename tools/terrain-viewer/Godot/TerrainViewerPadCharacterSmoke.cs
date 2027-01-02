using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Pad;
using Arcanum.Simulation.Hotkeys;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // The page of the character over the running game: the values of the original's window, points spent by the pad and by the window's own button, the question, the way back.
    private async Task PadCharacterAsync(string look, Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<Task> mouse, Func<Task> shift, Func<bool> drawn)
    {
        var session = _areaSession!;
        // Points to spend, as levels give them; the scheme of a ready hero would spend them at once.
        var own = session.QueryHero()!.Advancement.AutoLevelScheme;
        AreaSchemesPage.Choose(session, 0);
        for (var i = 0; i < 20 && session.QueryHeroExperience()!.UnspentPoints < 6; i++) session.AwardHeroExperience(session.Version, Math.Max(1, session.QueryHeroExperience()!.ToNextLevel ?? 1));
        AreaSchemesPage.Choose(session, own);
        await PadGoToAsync(PadTab.Character, require, press); await frames(2);
        var (canvas, layers) = (_pad.Canvas!, _pad.Layers);
        var points = Points();
        require(points >= 6 && session.HeroEditorOpen, $"{look}: the hero has points to spend: {points}");
        int Points() => session.QueryHeroExperience()!.UnspentPoints;
        PadElement The(string id) => layers.Top.Elements().Single(element => element.Id == id);
        async Task Go(string id)
        {
            // The line may stand on another part of the page.
            // frames: counts the parts of the page, not time
            for (var i = 0; i < 3 && layers.Top.Elements().All(element => element.Id != id); i++) await PadTriggerAsync(JoyAxis.TriggerRight, frames);
            layers.SetFocus(id); await frames(2);
            require(layers.Focus == id, $"{look}: the focus is on {id}: {layers.Focus}");
        }
        string State() => session.QueryHero()! is var hero && hero.Advancement is var bought
            ? string.Join("|", new IEnumerable<int>[] { hero.Stats, bought.BasicSkills, bought.TechSkills, bought.Colleges, bought.TechDegrees, [bought.HitPointPoints, bought.FatiguePoints] }.Select(values => string.Join(",", values))) : "";
        void Uncut() => require(!canvas.Marks.Any(mark => mark.Kind == PadMarkKind.Text && mark.Text.EndsWith('…')), $"{look}: no text is cut on {layers.Focus}: " + string.Join(" / ", canvas.Marks.Where(mark => mark.Text.EndsWith('…')).Select(mark => mark.Text)));

        var view = _sheetPanel!._view!;
        // The page keeps the part it was left on.
        await Go("stat 2");
        for (var i = 0; i < view.Secondary.Count; i++) require(The($"derived {i}").Detail == PadAttributeWords.Shown(i, view.Secondary[i].Value), $"{look}: {view.Secondary[i].Label} is the window's");
        for (var i = 0; i < view.Resistances.Count; i++) require(The($"resistance {i}").Detail == $"{view.Resistances[i].Value} %", $"{look}: {view.Resistances[i].Label} is the window's");
        for (var part = 0; part < 4; part++)
        {
            // The rows of the last two parts change with the focus, which their own checks go through.
            foreach (var id in layers.Top.Elements().Where(element => element.List is not null && (part < PadSpellsPart || element.Id.StartsWith("college ", StringComparison.Ordinal) || element.Id.StartsWith("craft ", StringComparison.Ordinal))).Select(element => element.Id).ToArray()) { await Go(id); Uncut(); }
            await PadTriggerAsync(JoyAxis.TriggerRight, frames);
        }

        // A and the window's own + make the same hero, X and its − lead back to the same one.
        var before = State();
        var row = Enumerable.Range(0, AreaSkillsPage.Rows).First(row => AreaSkillsPage.Track(row) is var (track, index) && session.QueryHeroPoint(track, index, spend: true) is { Changed: true });
        var skill = $"skill {row}";
        await Go(skill); await press(JoyButton.A);
        var (byPad, left) = (State(), Points());
        require(byPad != before && left == points - 1 && The(skill).Marked, $"{look}: A spends a point: {points} {left} {The(skill).Detail}");
        require(layers.Top.Elements().Any(element => element.Id == $"{skill} tube" && element.Part > 0), $"{look}: the tube shows the step that is not kept");
        Uncut();
        await press(JoyButton.X);
        require(State() == before && Points() == points, $"{look}: X takes it back");
        await mouse();
        require(!drawn() && SheetOpen && _sheetPanel.Visible, $"{look}: with the mouse the original's sheet stands there");
        _sheetPanel.SkillPlusForSelfTest(row).EmitSignal(BaseButton.SignalName.Pressed); await frames(1);
        require(State() == byPad, $"{look}: the button of the window does the same");
        await press(JoyButton.LeftStick);
        require(drawn() && The(skill).Marked, $"{look}: the pad's page knows of it");

        // Leaving asks; the answers.
        await press(JoyButton.RightShoulder);
        require(layers.Top is PadAnswersPage && SheetOpen, $"{look}: RB asks: {StackText()}");
        await press(JoyButton.B);
        require(layers.Top is PadCharacterPage && Points() == points - 1, $"{look}: B stays");
        await press(JoyButton.Start);
        require(layers.Top is PadMenuPage && SheetOpen && session.HeroEditorOpen, $"{look}: the game menu lies over the sheet: {StackText()}");
        await press(JoyButton.Start);
        await press(JoyButton.B); await press(JoyButton.DpadRight); await press(JoyButton.DpadRight); await press(JoyButton.A);
        require(PadWorldShown() && State() == before && !session.HeroEditorOpen, $"{look}: Take back leaves as it was: {StackText()} {Points()}");

        // With the keyboard the sheet closes without a word and keeps the point.
        await PadGoToAsync(PadTab.Character, require, press);
        await Go("stat 0"); await press(JoyButton.A); await shift();
        EndSheet(); await frames(2);
        require(!SheetOpen && Points() == points - 1 && layers.Question is null && PadWorldShown(), $"{look}: a sheet closed by a key keeps the point and asks nothing: {StackText()}");
        await press(JoyButton.LeftStick);

        // A skill on a button.
        await PadGoToAsync(PadTab.Character, require, press);
        var sneak = HotkeyEntry.ForSkill(SkillBarButton.Prowling);
        int[] Lies() => [.. session.QueryHotkeys().Entries.Select((entry, place) => entry == sneak ? place : -1).Where(place => place >= 0)];
        foreach (var place in Lies()) session.ClearHotkey(session.Version, place);
        await Go($"skill {HotkeyBarRules.ButtonSkill((int)SkillBarButton.Prowling)}"); await press(JoyButton.X); await frames(2);
        require(layers.Top is PadPutPage, $"{look}: X asks for the button of a skill: {StackText()}");
        await press(JoyButton.A);
        require(Lies() is [var lies] && lies < PadSlots.All && layers.Top is PadCharacterPage && SheetOpen, $"{look}: A lays the skill there: {StackText()} {string.Join(",", Lies())}");
        foreach (var place in Lies()) session.ClearHotkey(session.Version, place);

        // The schemes.
        var scheme = session.QueryHero()!.Advancement.AutoLevelScheme;
        await press(JoyButton.Y); await frames(1);
        var rows = layers.Top.Elements().Where(element => element.List is not null).ToArray();
        require(layers.Top is PadShortListPage && rows.Length == _sheetArtContent!.Texts.SchemeNumbers().Count && rows.Single(entry => entry.Detail.Length > 0).Id == $"scheme {scheme}", $"{look}: Y lists the {rows.Length} schemes");
        Uncut();
        layers.SetFocus(rows[1].Id); await press(JoyButton.A);
        require($"scheme {session.QueryHero()!.Advancement.AutoLevelScheme}" == rows[1].Id && layers.Top is PadCharacterPage, $"{look}: A chooses one");
        AreaSchemesPage.Choose(session, scheme);
        await press(JoyButton.B);
        require(PadWorldShown(), $"{look}: nothing was spent, B leaves at once: {StackText()}");
    }

    // The sheet of a companion, and the editor of a new character over the running game.
    private async Task PadOtherSheetsAsync(Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<string, Task>? save)
    {
        var (session, layers) = (_areaSession!, _pad.Layers);
        PadElement The(string id) => layers.Top.Elements().Single(element => element.Id == id);
        var joined = JoinSheetCycleParty(session, 1, require);
        try
        {
            // The pictures of the second size come without: the speaker has left once and does not join again.
            require(joined.Count == 1 || save is not null, "a speaker joined");
            if (joined.Count == 1) await Companion();
        }
        finally { LeaveSheetCycleParty(session, joined); }
        async Task Companion()
        {
            OpenFollowerSheet(joined[0]); await frames(2);
            await press(JoyButton.LeftStick);
            require(layers.Top is PadCharacterPage && The("head").Text == _sheetNpc!.View.Name && !session.HeroEditorOpen, $"the sheet of a companion is the same page: {StackText()}");
            // frames: counts the parts of the page, not time
            for (var i = 0; i < 3 && layers.Top.Elements().All(element => element.Id != "stat 2"); i++) await PadTriggerAsync(JoyAxis.TriggerRight, frames);
            if (save is not null) await save("character-companion");
            if (save is not null) { await PadTriggerAsync(JoyAxis.TriggerRight, frames); await PadTriggerAsync(JoyAxis.TriggerRight, frames); await frames(2); await save("character-companion-spells"); }
            await press(JoyButton.A); await press(JoyButton.X);
            require(_sheetNpc?.Entity == joined[0] && layers.Top is PadCharacterPage, "A and X change nothing there");
            await press(JoyButton.RightShoulder);
            require(_sheetNpc?.Entity == joined[0] && layers.Top.Elements().All(element => element.Id != "after"), $"there is no other companion to go to: {StackText()}");
            await press(JoyButton.B);
            require(PadWorldShown(), $"B leaves without a question: {StackText()}");
        }

        OpenMainMenu(AreaMainMenuTexts.Project("smoke"));
        try
        {
            MenuLetters("snn"); _mainMenuPanel!.NameClickForSelfTest(); MenuLetters("dain");
            foreach (var down in new[] { true, false }) InputWorld(new InputEventKey { Keycode = Key.Enter, PhysicalKeycode = Key.Enter, Pressed = down });
            _mainMenuPanel.AcceptForSelfTest();
            await frames(2); await press(JoyButton.LeftStick);
            require(_mainMenu?.Window == AreaMenuWindow.CharacterEditor && layers.Top.Layer.Id == PadPages.NewCharacter, $"the editor of a new character is the same page: {_mainMenu?.Window} {_mainMenu?.Notice} {layers.Top.Layer.Id}");
            var creation = _mainMenu!.Creation!;
            layers.SetFocus("stat 2"); await frames(2); await press(JoyButton.A);
            require(creation.Presses.Count == 1 && _mainMenu.Editor!.Draft.QueryHeroExperience()!.UnspentPoints == 4 && _editorPanel!._statsView is { UnspentPoints: 4 } && The("stat 2").Marked, $"A spends on the draft: {creation.Presses.Count}");
            require(_pad.Canvas!.Marks.Any(mark => mark.Kind == PadMarkKind.Picture && PadFaces.Read(mark.Text) is not null && _pad.Canvas.Picture(mark.Text) is not null), "the new character has his portrait");
            if (save is not null) await save("character-new");
            // A spell and a degree are learned where they stand, and both are in the presses of the draft.
            foreach (var (part, row) in new[] { (PadSpellsPart, "college 3"), (PadSchematicsPart, "craft 0") })
            {
                // frames: counts the parts of the page, not time
                for (var i = 0; i < 3 && layers.Top.Elements().All(element => element.Id != row); i++) await PadTriggerAsync(JoyAxis.TriggerRight, frames);
                layers.SetFocus(row); await frames(2);
                var (left, learns) = (_mainMenu.Editor!.Draft.QueryHeroExperience()!.UnspentPoints, layers.Top.Elements().FirstOrDefault(element => element.Detail.StartsWith("Learn", StringComparison.Ordinal)));
                require(layers.Top.Elements().Any(element => element.List is not null && element.Grey && element.Id.Split(' ')[0] is "spell" or "sheet"), $"the part {part} of the editor has what can be learned: {StackText()}");
                if (save is not null) await save(part == PadSpellsPart ? "character-new-spells" : "character-new-schematics");
                if (learns is null) continue;
                layers.SetFocus(learns.Id); await frames(2); await press(JoyButton.A);
                require(_mainMenu.Editor.Draft.QueryHeroExperience()!.UnspentPoints == left - 1, $"A learns {learns.Text} for the draft");
                await press(JoyButton.X);
                require(_mainMenu.Editor.Draft.QueryHeroExperience()!.UnspentPoints == left && creation.Presses.Count >= 1, "X takes it back");
            }
            // frames: counts the parts of the page, not time
            for (var i = 0; i < 3 && layers.Top.Elements().All(element => element.Id != "stat 2"); i++) await PadTriggerAsync(JoyAxis.TriggerRight, frames);
            layers.SetFocus(PadCharacterPage.Accept); await frames(2); await press(JoyButton.A);
            require(_mainMenu.Window == AreaMenuWindow.Shop, $"Go on opens the shop: {_mainMenu.Window} {_mainMenu.Notice}");
            MainMenuCommand(() => { _mainMenu!.Back(); return AreaMenuCommand.Nothing; }); await frames(2);
            require(layers.Top.Layer.Id == PadPages.NewCharacter && The("stat 2").Marked, "and back from there the points are still there");
            await press(JoyButton.B);
            require(layers.Top is PadAnswersPage, "B asks before the character is lost");
            await press(JoyButton.DpadRight); await press(JoyButton.A);
            require(_mainMenu.Window == AreaMenuWindow.NewCharacter, $"Go back leads to the window before: {_mainMenu.Window}");
        }
        finally { EndMainMenu("pad smoke"); }
        await press(JoyButton.Misc1); // does nothing in the world, where the left stick prowls as soon as the world has the pad again
    }

    /// <summary>The part of the stage "sheet-cycle" with a simulated pad: LB and RB lead round through the companions, as the arrows do.</summary>
    private async Task PadSheetCycleAsync(IReadOnlyList<string> order, Action<bool, string> require)
    {
        var (settings, clock) = (_gameSettings, 7000.0);
        async Task Press(JoyButton button)
        {
            foreach (var down in new[] { true, false })
            {
                GetViewport().PushInput(new InputEventJoypadButton { ButtonIndex = button, Pressed = down, Device = SimulatedPadId });
                clock += .3;
                for (var i = 0; i < 2; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
        }
        try
        {
            ResetControllersForSelfTest();
            _controllerClockForSelfTest = () => clock;
            _gameSettings = settings with { Control = ControlChoice.Gamepad, PadPreferences = PadPreferences.Default }; ConfigureControllers();
            if (SheetOpen) EndSheet();
            OpenFollowerSheet(order[0]);
            await Press(JoyButton.LeftStick);
            require(_pad.Layers.Top is PadCharacterPage, "the pad has its page: " + StackText());
            foreach (var (button, step) in new[] { (JoyButton.RightShoulder, 1), (JoyButton.LeftShoulder, order.Count - 1) })
                for (var i = 1; i <= order.Count; i++)
                {
                    await Press(button);
                    var (shown, wanted) = (_sheetNpc?.Entity, order[i * step % order.Count]);
                    require(shown == wanted && _pad.Layers.Top.Elements().Single(element => element.Id == "head").Text == _sheetNpc!.View.Name, $"{button} leads to {wanted}: {shown}");
                }
            await Press(JoyButton.B);
            require(!SheetOpen, "B closes the sheet: " + StackText());
        }
        finally { _gameSettings = settings; ResetControllersForSelfTest(); ConfigureControllers(); SelectSimulatedPadForSelfTest(); }
    }

    private async Task PadCharacterCapturesAsync(Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<Task> mouse, Func<string, Task> save)
    {
        await PadGoToAsync(PadTab.Character, require, press);
        async Task Go(string id) { _pad.Layers.SetFocus(id); await frames(2); }
        await mouse(); await frames(2); await save("character-mouse"); await press(JoyButton.LeftStick);
        // frames: counts the parts of the page, not time
        for (var i = 0; i < 3 && _pad.Layers.Top.Elements().All(element => element.Id != "stat 4"); i++) await PadTriggerAsync(JoyAxis.TriggerRight, frames);
        await Go("stat 4"); await press(JoyButton.A); await save("character");
        await Go("stat 2"); await save("character-strength");
        await PadTriggerAsync(JoyAxis.TriggerRight, frames);
        await Go("skill 2"); await press(JoyButton.A); await frames(12); await save("character-skills");
        await PadTriggerAsync(JoyAxis.TriggerRight, frames);
        await Go("college 4"); await save("character-spells");
        await press(JoyButton.B); await save("character-question");
        await press(JoyButton.DpadRight); await press(JoyButton.DpadRight); await press(JoyButton.A);
        await PadGoToAsync(PadTab.Character, require, press);
        await press(JoyButton.Y); await frames(1); await save("character-schemes");
        await press(JoyButton.B); await press(JoyButton.B);
        await PadOtherSheetsAsync(require, frames, press, save);
    }
}
