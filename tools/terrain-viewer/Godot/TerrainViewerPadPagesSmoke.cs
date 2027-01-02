using GamepadLab.Core;
using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    private static readonly PadTab[] PadTabs = Enum.GetValues<PadTab>();

    // View, LB and RB through the eight pages, in both rule modes with HD on and off; the logbook in its own picture; the quantity box over the bag.
    private async Task PadPagesAsync(Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<Task> mouse, Func<Task> shift, Func<bool> drawn, Func<Task> twice)
    {
        var (session, settings) = (_areaSession!, _gameSettings);
        var rules = session.Rules.Mode;
        try
        {
            for (long until = 0; (_worldMapData is null || _fate.AdoptContent() is null) && SmokeWaiting(ref until);) { AdoptWorldMapData(); await frames(1); }
            foreach (var (mode, hd) in new[] { (RuleMode.Steamwoven, true), (RuleMode.Original, false), (RuleMode.Steamwoven, false), (RuleMode.Original, true) })
            {
                var look = $"{mode}, {(hd ? "HD" : "Original look")}";
                require(session.SelectRules(mode) != GameSessionDisposition.Rejected, look + " chosen");
                _gameSettings = _gameSettings with { HdInterface = hd }; SyncInterfaceHd(); await frames(3);
                await press(JoyButton.LeftStick);
                foreach (var button in new[] { JoyButton.RightShoulder, JoyButton.LeftShoulder })
                {
                    await press(JoyButton.Back);
                    var first = PadPageShown();
                    require(first is not null, $"{look}: View opens a page: {StackText()} '{_pad.Layers.Notice?.Invoke()}'");
                    for (var i = 0; i < PadTabs.Length; i++)
                    {
                        RequirePadPage(look, require, drawn);
                        if (button == JoyButton.RightShoulder) await PadPageLooksAsync(look, require, frames);
                        var at = PadPageShown()!.Value;
                        await press(button);
                        var next = PadTabs[((int)at + (button == JoyButton.RightShoulder ? 1 : PadTabs.Length - 1)) % PadTabs.Length];
                        require(PadPageShown() == next, $"{look}: {button} leads from {at} to {next}: {PadPageShown()} {StackText()} '{_pad.Layers.Notice?.Invoke()}'");
                    }
                    require(PadPageShown() == first, $"{look}: as many presses as there are pages lead round");
                    await press(JoyButton.Back);
                    require(PadWorldShown(), $"{look}: View leaves the pages: {StackText()}");
                }
                await PadLogbookAsync(look, require, frames, press, mouse, shift, drawn);
                await PadCharacterAsync(look, require, frames, press, mouse, shift, drawn);
                await PadPicturesKeptAsync(look, require, frames, press, mouse, shift, drawn);
                await PadBagAsync(look, require, frames, press, mouse, drawn, twice);
                await PadAmountAsync(look, require, frames, press, drawn);
                await PadSearchAsync(look, require, frames, press, mouse, drawn);
                await PadBelongingsAsync(look, require, frames, press);
                await PadTradeAsync(look, require, frames, press, mouse, drawn);
                await PadRestAsync(look, require, frames, press, mouse, drawn);
                await PadFateAsync(look, require, press, mouse, drawn);
                await PadSchematicsAsync(look, require, frames, press, mouse, drawn);
            }
            await PadOtherSheetsAsync(require, frames, press, save: null);
            await PadSchematicTextsAsync(require);
            await PadRefusalAsync(require, press);
            await PadScriptWindowAsync(require, frames, press);
            await PadPageSticksAsync(require, press);
            GD.Print($"ARC-GPAD-6603 pad pages {string.Join(",", PadTabs)}");
        }
        finally
        {
            CancelTargetModes("pad smoke"); CloseOtherInterfaceWindows();
            if (FateOpen) ToggleFate("pad smoke");
            session.SelectRules(rules); _gameSettings = settings; SyncInterfaceHd();
        }
    }

    // The page that is open at every size of the text and both margins, changed while it stands there: every text of the canvas grows, none of it leaves the margin and none is cut that was whole.
    private async Task PadPageLooksAsync(string look, Action<bool, string> require, Func<int, Task> frames)
    {
        var settings = _gameSettings;
        // The two letters of an attribute are a sign: they keep their size.
        PadMark[] Texts() => [.. _pad.Canvas!.Marks.Where(mark => mark is { Kind: PadMarkKind.Text, Lettered: false })];
        var (page, usual) = (PadPageShown(), Texts());
        try
        {
            foreach (var size in Enum.GetValues<PadTextSize>())
                foreach (var margin in Enum.GetValues<PadMargin>())
                {
                    _gameSettings = settings with { PadPreferences = settings.PadPreferences with { TextSize = size, Margin = margin } }; ConfigureControllers(); await frames(2);
                    var (name, texts, now) = ($"{look}: {page} at {size}, {margin}", Texts(), _pad.Look);
                    require(PadPageShown() == page && now == PadLook.Of(_gameSettings.PadPreferences), name + " stands");
                    require(Math.Abs(texts.Max(mark => mark.Size) - usual.Max(mark => mark.Size) * now.Text) < .01, $"{name}: the largest text has {texts.Max(mark => mark.Size)}, at the usual size {usual.Max(mark => mark.Size)}");
                    var cut = texts.Where(mark => mark.Text.EndsWith('…') && !usual.Any(was => was.Text.EndsWith('…'))).Select(mark => mark.Text).ToArray();
                    require(cut.Length == 0, $"{name}: cut {string.Join("|", cut)}");
                    var over = texts.Where(mark => mark.Box.X < now.Side || mark.Box.Y < now.Edge || mark.Box.Right > PadPicture.Width - now.Side || mark.Box.Bottom > PadPicture.Height - now.Edge).Select(mark => mark.Text).ToArray();
                    require(over.Length == 0, $"{name}: over the margin {string.Join("|", over)}");
                }
        }
        finally { _gameSettings = settings; ConfigureControllers(); await frames(2); }
        require(Texts().SequenceEqual(usual), $"{look}: {page} at the usual size is the same picture again");
    }

    // ARC_PAD_LOOK=125 or 150, with -glass for the theme Glass, with -tv at the end for the margin of a television: the look of the pictures a stage saves.
    private static PadPreferences PadLookForCaptures(PadPreferences preferences)
    {
        var chosen = System.Environment.GetEnvironmentVariable("ARC_PAD_LOOK") ?? "";
        return preferences with
        {
            TextSize = chosen.StartsWith("150", StringComparison.Ordinal) ? PadTextSize.Largest : chosen.StartsWith("125", StringComparison.Ordinal) ? PadTextSize.Larger : preferences.TextSize,
            Margin = chosen.EndsWith("-tv", StringComparison.Ordinal) ? PadMargin.Television : preferences.Margin,
            Theme = chosen.Contains("-glass", StringComparison.Ordinal) ? PadTheme.Glass : preferences.Theme,
        };
    }

    private PadTab? PadPageShown() => PadPageFrame.TabOf(_pad.Layers.Top.Layer.Id);
    private bool PadWorldShown() => _pad.Layers.Top.Layer.Id == PadLayer.World && !AnyWindowOpen && !FateOpen && _spellPane is not { Shown: true };

    // The game's own window of the page is the one that is open, and those that are built have a picture of the pad.
    private void RequirePadPage(string look, Action<bool, string> require, Func<bool> drawn)
    {
        var tab = PadPageShown()!.Value;
        var open = new Dictionary<PadTab, bool>
        {
            [PadTab.Inventory] = InventoryOpen, [PadTab.Character] = SheetOpen,
            [PadTab.Logbook] = LogbookOpen, [PadTab.Map] = WorldMapOpen, [PadTab.Rest] = SleepOpen, [PadTab.Fate] = FateOpen,
        };
        require(open.Where(entry => entry.Value).Select(entry => entry.Key).SequenceEqual([tab]), $"{look}: the window of {tab} alone is open: {StackText()}");
        require(drawn() == PadDraws(tab), $"{look}: {tab} is {(PadDraws(tab) ? "drawn by the pad" : "the original's window")}");
    }

    private bool PadDraws(PadTab tab) => tab is PadTab.Inventory or PadTab.Character or PadTab.Logbook or PadTab.Map or PadTab.Rest or PadTab.Fate;

    private async Task PadGoToAsync(PadTab tab, Action<bool, string> require, Func<JoyButton, Task> press)
    {
        if (PadPageShown() is null) await press(JoyButton.Back);
        // frames: one press for each page at most, not a wait
        for (var i = 0; i < PadTabs.Length && PadPageShown() != tab; i++) await press(JoyButton.RightShoulder);
        require(PadPageShown() == tab, $"the page {tab} is open: {StackText()}");
    }

    // The parts of the page Character, by their place in its line.
    private const int PadSkillsPart = 1, PadSpellsPart = 2, PadSchematicsPart = 3;

    private async Task PadGoToPartAsync(int part, Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press)
    {
        await PadGoToAsync(PadTab.Character, require, press);
        bool Open() => _pad.Layers.Top.Elements().Any(element => element.Marked && element.Id == $"part {part}");
        // frames: one press for each part at most, not a wait
        for (var i = 0; i <= PadSchematicsPart && !Open(); i++) await PadTriggerAsync(JoyAxis.TriggerRight, frames);
        require(Open(), $"the part {part} of the page Character is open: {StackText()}");
        await frames(2);
    }

    private async Task PadLogbookAsync(string look, Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<Task> mouse, Func<Task> shift, Func<bool> drawn)
    {
        var settings = _gameSettings;
        // Every group is unfolded, so each quest has its row.
        _gameSettings = settings with { PadPreferences = settings.PadPreferences with { Logbook = LogbookLook.Default with { Folded = LogbookGroups.None } } }; ConfigureControllers();
        await PadGoToAsync(PadTab.Logbook, require, press);
        for (var part = 0; part <= PadLogbookPage.Messages; part++)
        {
            if (part < PadLogbookPage.Messages)
            {
                var view = _logbookPanel!._view!;
                var texts = view.Entries.Where(entry => AreaLogbook.Line(entry).Trim().Length > 0).Count();
                var rows = _pad.Layers.Top.Elements().Count(element => element.List == view.Tab.ToString() && !element.Grey && element.Head == PadHead.None);
                require(rows == texts, $"{look}: the page shows the {texts} entries of {view.Tab}: {rows}");
            }
            else require(_pad.Layers.Top.Elements().Count(element => element.List == "message" && !element.Grey) == _messageLog.Count, $"{look}: the page shows the {_messageLog.Count} messages");
            var (canvas, layers) = (_pad.Canvas!, _pad.Layers);
            require(_pad.Layers.Focus is not null && canvas.Marks[0].Colour.A == 255 && !canvas.Marks.Any(mark => mark.Text == "…"), $"{look}: part {part} has a focus and covers the book");
            var (marks, focus) = (canvas.Marks, layers.Focus);
            await (part % 2 == 0 ? mouse : shift)();
            require(!drawn() && LogbookOpen && _logbookPanel!.Visible, $"{look}: with the mouse or a key the original's book stands there");
            await press(JoyButton.LeftStick);
            require(drawn() && layers.Focus == focus && canvas.Marks.SequenceEqual(marks), $"{look}: with the pad the page is back as it was");
            if (part == (int)AreaLogbookTab.Quests)
            {
                await press(JoyButton.Y);
                require(_gameSettings.PadPreferences.Logbook.Quests == LogbookOrder.Oldest && _pad.Layers.Notice?.Invoke() == "Oldest first", $"{look}: Y sorts the quests and the settings keep it: {_gameSettings.PadPreferences.Logbook}");
                await press(JoyButton.X); await press(JoyButton.A); await press(JoyButton.B);
                require(_gameSettings.PadPreferences.Logbook.LeftOut == LogbookGroups.Active && layers.Top is PadLogbookPage && LogbookOpen, $"{look}: the filter leaves a group out: {_gameSettings.PadPreferences.Logbook}");
                _pad.Tell(string.Empty);
            }
            await PadTriggerAsync(JoyAxis.TriggerRight, frames);
        }
        _gameSettings = settings; ConfigureControllers(); await frames(1);
        require(_logbookTab == AreaLogbookTab.Rumors && _pad.Layers.Top.Elements().Last(element => element.Marked).Id == "part 0", $"{look}: after the messages come the rumors again");
        await press(JoyButton.B);
        require(PadWorldShown(), $"{look}: B leaves the logbook: {StackText()}");
    }

    private async Task PadTriggerAsync(JoyAxis axis, Func<int, Task> frames)
    {
        foreach (var value in new[] { 1f, 0f })
        {
            GetViewport().PushInput(new InputEventJoypadMotion { Axis = axis, AxisValue = value, Device = SimulatedPadId });
            await frames(2);
        }
    }

    // The drop of coins asks the game's own question; the pad's box answers it.
    private async Task PadAmountAsync(string look, Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<bool> drawn)
    {
        var session = _areaSession!;
        if (session.QueryGold() < 25) session.GiveGoldToHero(session.Version, 25);
        var gold = session.QueryGold();
        await PadGoToAsync(PadTab.Inventory, require, press);
        foreach (var takes in new[] { false, true })
        {
            DropGoldToGround("Gold"); await frames(2);
            require(_pad.Layers.Top is PadAmountPage && drawn() && PadPageShown() is null, $"{look}: the drop asks in the pad's box: {StackText()}");
            await press(JoyButton.DpadUp); await press(JoyButton.DpadRight); await press(JoyButton.DpadRight); await press(JoyButton.DpadLeft);
            require(AskingQuantityHost?.Quantity is { Count: 11 } count && count.Maximum == gold, $"{look}: ten and one: {AskingQuantityHost?.Quantity}");
            await press(JoyButton.Y);
            require(AskingQuantityHost?.Quantity?.Count == gold, $"{look}: all");
            for (var i = 0; i < 2; i++) await press(JoyButton.DpadLeft);
            if (takes)
            {
                await press(JoyButton.DpadDown);
                var left = AskingQuantityHost!.Quantity!.Value;
                await press(JoyButton.A);
                require(session.QueryGold() == gold - left.Count, $"{look}: A drops {left.Count} of {gold}: {session.QueryGold()} {_inventoryStatus}");
            }
            else { await press(JoyButton.B); require(session.QueryGold() == gold, $"{look}: B drops none"); }
            require(PadPageShown() == PadTab.Inventory && InventoryOpen, $"{look}: the bag is there again: {StackText()}");
        }
        await press(JoyButton.B);
        require(PadWorldShown(), $"{look}: B leaves the bag: {StackText()}");
    }

    // A script blocked the hero's sector: the map refuses with the game's own message, and the frame goes on to the next page.
    private async Task PadRefusalAsync(Action<bool, string> require, Func<JoyButton, Task> press)
    {
        var (session, map, cell) = (_areaSession!, new SessionMapId(CurrentAreaMap), PcCell());
        var (x, y) = ((int)(cell.X / 64), (int)(cell.Y / 64));
        await PadGoToAsync(PadTab.Logbook, require, press);
        require(!session.QuerySectorBlocked(map, x, y) && session.SetSectorBlocked(session.Version, map, x, y, true).Disposition == GameSessionDisposition.Changed, "the sector is blocked");
        try
        {
            await press(JoyButton.RightShoulder);
            var (told, message) = (_pad.Layers.Notice!(), _messageLog.LastPosted?.Title);
            require(PadPageShown() == PadTab.Rest && message is { Length: > 0 } && told == "Map: " + message, $"the map refuses and the rest opens: {PadPageShown()} '{told}'");
            var written = string.Join(' ', _pad.Canvas!.Marks.Where(mark => mark.Kind == PadMarkKind.Text).Select(mark => mark.Text));
            require(written.Contains(told!, StringComparison.Ordinal), $"the reason stands beside the prompts: '{told}'");
        }
        finally { session.SetSectorBlocked(session.Version, map, x, y, false); }
        await press(JoyButton.Back);
        var (left, posted) = (_pad.Layers.Notice!(), _messageLog.LastPosted!.Title);
        require(_pad.Hud.Stands && left is not null && left.Contains(posted, StringComparison.Ordinal) && !_pad.Hud.Elements.Any(element => element.Text.Contains(posted, StringComparison.Ordinal)),
            $"in the world the notice alone tells why: '{left}' {string.Join("|", _pad.Hud.Elements.Select(element => element.Text))}");
    }

    // The left stick walks the hero on no page, also not in the pane of spells, which leaves the world free; nor after it until it was let go.
    private async Task PadPageSticksAsync(Action<bool, string> require, Func<JoyButton, Task> press)
    {
        void Push(double x) => WorldObservation(() => ApplyWorldObservedFrame(.05, true, new(-1, default), new[] { new RawInputFrame(SimulatedPadId, default) { LeftStick = new(x, 0) } }, "pad smoke: the left stick"));
        foreach (var tab in PadTabs)
        {
            await PadGoToAsync(tab, require, press);
            for (var i = 0; i < 3; i++) Push(0);
            for (var i = 0; i < 3; i++) { Push(1); require(!_stickHeld, $"on the page {tab} the stick does not walk the hero"); }
            await press(JoyButton.Back);
            require(PadWorldShown(), $"View leaves {tab}: {StackText()}");
        }
        for (var i = 0; i < 3; i++) Push(0);
        for (var i = 0; i < 3 && !_stickHeld; i++) Push(1);
        require(_stickHeld, "in the world it walks him");
        for (var i = 0; i < 3; i++) Push(0);
    }

    // A script opens a book over a page: it takes the page's place, and after it comes the world.
    private async Task PadScriptWindowAsync(Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press)
    {
        if (SteamwovenReading() is not { } document) { require(false, "a document to read"); return; }
        foreach (var tab in new[] { PadTab.Logbook, PadTab.Character })
        {
            await PadGoToAsync(tab, require, press);
            OpenReading(document, "pad", replaceWindows: true); await frames(2);
            require(ReadingOpen && !LogbookOpen && !SheetOpen && PadPageShown() is null, $"the book of a script takes the place of {tab}: {StackText()}");
            await press(JoyButton.RightShoulder);
            require(ReadingOpen, "RB does not leave the book of a script");
            await press(JoyButton.B);
            require(!AnyWindowOpen && _pad.Layers.Top.Layer.Id == PadLayer.World, $"after it comes the world: {StackText()}");
        }
    }

    // The logbook, the quantity box, and a page that is not built yet with a refusal, for the image archive.
    private async Task PadPageCapturesAsync(Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<Task> mouse, Func<string, Task> save)
    {
        var session = _areaSession!;
        if (session.QueryGold() < 25) session.GiveGoldToHero(session.Version, 25);
        await PadLogbookCapturesAsync(require, frames, press, mouse, save);
        await PadBagCapturesAsync(require, frames, press, mouse, save);
        await PadCharacterCapturesAsync(require, frames, press, mouse, save);
        await PadExchangeCapturesAsync(require, frames, press, save);
        await PadTradeCapturesAsync(require, frames, press, save);
        await PadPocketsAsync(require, frames, press, save);
        await PadGoToAsync(PadTab.Inventory, require, press);
        DropGoldToGround("Gold"); await frames(2);
        await press(JoyButton.DpadUp); await press(JoyButton.DpadRight);
        await save("amount");
        await press(JoyButton.B); await press(JoyButton.Back);
        await PadRestFateCapturesAsync(require, frames, press, mouse, save);
        await PadSchematicCapturesAsync(require, frames, press, mouse, save);
        await press(JoyButton.LeftStick);
    }

    // The logbook alone, also in a window of an odd size, where the thin lines fall between the pixels.
    private async Task PadLogbookCapturesAsync(Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<Task> mouse, Func<string, Task> save)
    {
        await PadGoToAsync(PadTab.Logbook, require, press);
        async Task Part(int part)
        {
            // frames: one press for each part at most, not a wait
            for (var i = 0; i <= PadLogbookPage.Messages && _pad.Layers.Top.Elements().Last(element => element.Marked).Id != $"part {part}"; i++) await PadTriggerAsync(JoyAxis.TriggerRight, frames);
        }
        await Part((int)AreaLogbookTab.Quests);
        // Invented words: a picture carries no text of the game.
        AreaLogbookEntry Entry(int number, string? state, AreaLogbookStyle style, string text) => new(number, number, $"March {number + 3}, 1885  {number % 11 + 1}:{number * 7 % 60:00}pm    ", state, text, style);
        _logbookPanel!.Render(new(AreaLogbookTab.Quests,
        [
            Entry(1, "mentioned", AreaLogbookStyle.Plain, "The harbour master has lost a crate and will not say what was in it."), Entry(2, "accepted", AreaLogbookStyle.Active, "Find the clerk who signed for the crate. He was last seen with a red umbrella near the rope works, and he owes money to three people there."),
            Entry(3, "achieved", AreaLogbookStyle.Active, "Tell the widow that her boat was found.") with { Achieved = true }, Entry(4, "completed", AreaLogbookStyle.Completed, "Carry the lamp up to the lighthouse before the fog comes in."),
            Entry(5, "completed by someone else", AreaLogbookStyle.Failed, "Mend the pump in the lower yard."), Entry(6, "botched", AreaLogbookStyle.Failed, "Keep the letter dry."),
            .. Enumerable.Range(7, 9).Select(i => Entry(i, "accepted", AreaLogbookStyle.Active, $"Errand number {i} for the harbour, with a name that is a little too long for one row")),
        ], false, null, Title: _logbookPanel._view!.Title, TabHints: _logbookPanel._view.TabHints));
        await mouse(); await frames(2);
        await save("logbook-mouse");
        await press(JoyButton.LeftStick);
        await press(JoyButton.DpadDown);
        await save("logbook");
        await press(JoyButton.DpadUp); await save("logbook-group");
        await press(JoyButton.DpadDown); await press(JoyButton.A); await save("logbook-large"); await press(JoyButton.B);
        await press(JoyButton.X); await press(JoyButton.DpadDown); await save("logbook-filter"); await press(JoyButton.B);
        // What is over, with its colours and lines, and the same in the largest letters with the margin of a television.
        var settings = _gameSettings;
        try
        {
            var over = settings.PadPreferences with { Logbook = LogbookLook.Default with { Folded = LogbookGroups.Active } };
            foreach (var (name, look) in new[] { ("logbook-over", over), ("logbook-over-150-tv", over with { TextSize = PadTextSize.Largest, Margin = PadMargin.Television }) })
            {
                _gameSettings = settings with { PadPreferences = look }; ConfigureControllers(); await frames(4);
                await save(name);
            }
        }
        finally { _gameSettings = settings; ConfigureControllers(); await frames(2); }
        await Part(PadLogbookPage.Messages);
        await save("logbook-messages");
        await press(JoyButton.Back);
    }
}
