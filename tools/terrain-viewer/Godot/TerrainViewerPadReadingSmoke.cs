using Arcanum.Input;
using Arcanum.Data.Messages;
using Arcanum.Data.Written;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Hotkeys;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Technology;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // Reading in both rule modes with HD on and off: a book and a newspaper of the bag by the use of the bag, a picture and a book of a script; the sheet, the original's picture, the way back.
    private async Task PadReadingAsync(Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<Task> mouse, Func<bool> drawn, Action<double> pass)
    {
        var (session, settings) = (_areaSession!, _gameSettings);
        var rules = session.Rules.Mode;
        for (long until = 0; (_readingData is null || _schematicData is null || AdoptReadingArt() is null) && SmokeWaiting(ref until);) { AdoptReadingData(); AdoptSchematicData(); await frames(1); }
        require(_readingData?.Data is not null && _schematicData?.Data is not null && _readingArt is { Ready: true }, "the written texts and the window's art are read");
        try
        {
            // The first thing of the kind, with the installed text that is the longest: a copy of the game gets its line from its map or from a script.
            string Give(WrittenSubtype kind)
            {
                var data = _readingData!.Data!;
                var prototype = data.Prototypes.Where(entry => entry.Value.Subtype == (int)kind && !entry.Value.UseScript && !entry.Value.ItemSpell).Select(entry => entry.Key).Order()
                    .MinBy(key => AreaInventoryHost.KindName(new SessionItemKind(SessionItemType.Written, key, 0, 0), _hoverNames?.Catalog).StartsWith('['));
                var item = TechSmokeGive(_schematicData!.Data!, prototype, new SessionItemKind(SessionItemType.Written, prototype, 0, 0));
                var line = Enumerable.Range(100, 200).Select(ten => ten * 10).MaxBy(start => session.QueryWrittenDocument(new((int)kind, start), data.Texts).Body.Sum(message => message.Text.Length));
                require(session.SetItemWrittenStart(session.Version, item, line).Disposition == GameSessionDisposition.Changed, $"the {kind} has a text");
                return item;
            }
            var (book, note) = (Give(WrittenSubtype.Book), Give(WrittenSubtype.Note));
            foreach (var (mode, hd) in new[] { (RuleMode.Steamwoven, true), (RuleMode.Original, false), (RuleMode.Steamwoven, false), (RuleMode.Original, true) })
            {
                var look = $"{mode}, {(hd ? "HD" : "Original look")}";
                require(session.SelectRules(mode) != GameSessionDisposition.Rejected, look + " chosen");
                _gameSettings = _gameSettings with { HdInterface = hd }; SyncInterfaceHd(); await frames(3);
                await PadSchematicWordsAsync(look, require, press);
                foreach (var (item, leave) in new[] { (book, JoyButton.A), (note, JoyButton.B) })
                {
                    await PadGoToAsync(PadTab.Inventory, require, press);
                    var place = "bag " + item;
                    _pad.Layers.SetFocus(place); await frames(1);
                    require(_pad.Layers.Focus == place && _pad.Layers.Prompts(GlyphFamily.Xbox).Any(prompt => prompt.Line == "A Read"), $"{look}: the bag offers to read it: {_pad.Layers.Focus}");
                    await press(JoyButton.A);
                    // The goal of the use runs with the game's own frames.
                    for (long until = 0; !ReadingOpen && SmokeWaiting(ref until);) await frames(1);
                    await frames(2);
                    RequirePadSheet(look, require, drawn);
                    var (name, title) = (_inventoryHost!.ItemName(session, item, _hoverNames?.Catalog), string.Join(' ', PadSheetShown()!.Open.Where(mark => mark.Letter == PadLetter.Name).Select(mark => mark.Text)));
                    require(title == (item != book || name.StartsWith('[') ? string.Empty : name), $"{look}: a book has the name of the thing, not a label, and a note has none: '{title}' '{name}'");
                    require(PadSheetShown()!.Writing.Kind == (item == book ? PadWritingKind.Book : PadWritingKind.Note), $"{look}: it has the build of its kind");
                    if (item == book) await PadBookAsync(look, require, frames, press, mouse, drawn, pass);
                    await press(leave);
                    require(!ReadingOpen && PadPageShown() == PadTab.Inventory && InventoryOpen, $"{look}: {leave} leads back to the bag: {StackText()} '{_pad.Layers.Notice?.Invoke()}'");
                    require(drawn() && _pad.Layers.Top is PadBagPage && _pad.Layers.Focus == place, $"{look}: and to the same thing in it: {_pad.Layers.Focus}");
                    await press(JoyButton.Back);
                    require(PadWorldShown(), $"{look}: View leaves the bag: {StackText()}");
                }
                await PadSlotReadingAsync(look, note, require, frames, press, drawn);
                await PadScriptReadingAsync(look, require, frames, press, drawn);
            }
            GD.Print("ARC-GPAD-6607 pad reading book,note,newspaper,picture");
        }
        finally
        {
            if (ReadingOpen) EndReading();
            CloseOtherInterfaceWindows();
            session.SelectRules(rules); _gameSettings = settings; SyncInterfaceHd();
        }
    }

    // A schematic opens no window: the bag stays and tells what the hero learned, in the words of the game's files; a second one of the same tells that it is known.
    private async Task PadSchematicWordsAsync(string look, Action<bool, string> require, Func<JoyButton, Task> press)
    {
        var (session, data) = (_areaSession!, _schematicData!.Data!);
        var prototype = _readingData!.Data!.Prototypes.Where(entry => entry.Value is { Subtype: (int)WrittenSubtype.Schematic, UseScript: false, ItemSpell: false }).Min(entry => entry.Key);
        var number = Enumerable.Range(1, 5000).First(n => data.Catalog.Read(n).Record is not null && session.QueryHeroFoundSchematics()?.Contains(n) != true);
        await PadGoToAsync(PadTab.Inventory, require, press);
        foreach (var known in new[] { false, true })
        {
            var item = TechSmokeGive(data, prototype, new SessionItemKind(SessionItemType.Written, prototype, 0, 0));
            require(session.SetItemWrittenStart(session.Version, item, number).Disposition == GameSessionDisposition.Changed, $"{look}: the document has a schematic");
            SyncAreaInventory(); _inventoryPanel!.Render(InventoryView(null), "");
            _pad.Layers.SetFocus("bag " + item); await press(JoyButton.A);
            var said = AreaReading.SchematicMessage(known ? SchematicReading.AlreadyKnown : SchematicReading.Registered, number, data, AreaHoverIndex.TextProfile);
            require(_pad.Layers.Top is PadBagPage && _pad.Layers.Notice?.Invoke() == said && _readingStatus == said, $"{look}: the page tells of the schematic: '{_pad.Layers.Notice?.Invoke()}' / '{said}' '{_readingStatus}'");
            if (!session.IsItemDestroyed(item)) session.DestroyItem(session.Version, item, new ItemCondition(20, 0, 0, false));
        }
        await press(JoyButton.Back);
    }

    // The sheet stands there with text and the original's window is open but not drawn.
    private void RequirePadSheet(string look, Action<bool, string> require, Func<bool> drawn)
    {
        var elements = _pad.Layers.Top.Elements();
        require(ReadingOpen && drawn() && _pad.Layers.Top is PadReadingPage { ShowsPicture: false } && PadSheetLines().Length > 0 && _pad.Canvas!.Marks.Any(mark => mark.Kind == PadMarkKind.Sheet) && PromptStripForSelfTest.Length == 0, $"{look}: the sheet is drawn: {StackText()}");
        require(_readingPanel is { StandsBack: true, RoundViewShown: false, KitPaperArt: null } panel && panel.ArtView.Modulate.A == 0, $"{look}: the original's window stands back");
        require(elements.All(element => element.Text.Length == 0 || element.TextSize >= 26) && !PadSheetLines().Any(line => line.EndsWith('…')), $"{look}: nothing is cut");
        require(PadSheetLines().All(line => _pad.Canvas!.Writes(line)), $"{look}: the font behind those of the writings has every letter");
    }

    // The longest book: page on, the picture and its own pages, the mouse over it, back to the sheet where it was left.
    private async Task PadBookAsync(string look, Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<Task> mouse, Func<bool> drawn, Action<double> pass)
    {
        var (panel, first) = (_readingPanel!, PadSheetLines());
        await PadTriggerAsync(JoyAxis.TriggerRight, frames);
        var second = PadSheetLines();
        // Its time: what the pages take to be made ready and laid, each frame until the page lies.
        var (sheets, most, count) = (_pad.Canvas!.Sheets, 0d, 0);
        // frames: the turn by the clock of the test, 60 in a second, and some more
        for (; count < 60 && PadSheetShown() is { Moves: true }; count++) { pass(1 / 60d); await frames(1); most = Math.Max(most, sheets.Milliseconds); }
        GD.Print($"ARC-GPAD-7122 page turned frames={count} most={most:0.00} ms pages={sheets.Pages}");
        require(count > 0 && !PadSheetShown()!.Moves, $"{look}: the page goes over and comes to lie");
        require(most <= 4, $"{look}: a frame of the turn takes {most:0.00} ms, at most 4");
        require(second.Length > 0 && !second.SequenceEqual(first), $"{look}: RT turns the sheet");
        await press(JoyButton.X); await frames(1);
        require(drawn() && _pad.Layers.Top is PadReadingPage { ShowsPicture: true } && !panel.StandsBack && panel.ArtView is { Visible: true, Modulate.A: 1 }, $"{look}: X shows the original's picture");
        require(!_pad.Canvas!.Marks.Any(mark => mark.Kind == PadMarkKind.Cover) && _pad.Canvas.Marks.Any(mark => mark.Text == "Text"), $"{look}: under the prompts alone");
        require(panel.ArtView is { SpreadIndex: 0, HasNext: true }, $"{look}: the picture has its own pages");
        await press(JoyButton.DpadRight);
        require(panel.ArtView.SpreadIndex == 1 && _readingSounds.Last() == BookPageSound, $"{look}: right turns them with their sound: {panel.ArtView.SpreadIndex}");
        await mouse();
        require(!drawn() && ReadingOpen && !panel.StandsBack, $"{look}: with the mouse the original's window stands there");
        await press(JoyButton.LeftStick); await press(JoyButton.X); await frames(1);
        require(PadSheetLines().SequenceEqual(second) && panel.StandsBack, $"{look}: X leads back to the sheet as it was left");
        await mouse(); await frames(1);
        require(!drawn() && !panel.StandsBack, $"{look}: the mouse brings the original's window back from the sheet too");
        await press(JoyButton.LeftStick); await frames(1);
        RequirePadSheet(look, require, drawn);
    }

    private string[] PadSheetLines() => [.. PadSheetShown()?.Open.Where(mark => mark.Kind == PadMarkKind.Text && mark.Letter is not (PadLetter.Interface or PadLetter.Name)).Select(mark => mark.Text) ?? []];

    private PadSheet? PadSheetShown() => _pad.Layers.Top.Elements().SingleOrDefault(element => element.Kind == PadElementKind.Sheet)?.Sheet;

    // A quick slot reads with no window open, so the world comes after it and not the bag.
    private async Task PadSlotReadingAsync(string look, string item, Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<bool> drawn)
    {
        const int slot = 4;
        var session = _areaSession!;
        require(session.AssignHotkey(session.Version, slot, HotkeyEntry.ForItem(item)).Disposition != GameSessionDisposition.Rejected, $"{look}: the letter goes on the slot");
        try
        {
            foreach (var down in new[] { true, false }) InputWorld(new InputEventKey { Keycode = Key.Key5, PhysicalKeycode = Key.Key5, Unicode = '5', Pressed = down });
            await frames(2);
            require(ReadingOpen, $"{look}: the slot reads the letter: {StackText()} {_readingStatus}");
            await press(JoyButton.LeftStick); await frames(1);
            RequirePadSheet(look, require, drawn);
            await press(JoyButton.B);
            require(PadWorldShown(), $"{look}: after a letter of a slot comes the world: {StackText()}");
        }
        finally { session.ClearHotkey(session.Version, slot); }
    }

    // What a script opens: a newspaper with the fillers the picture has room for, and a picture without text. After it comes the world.
    private async Task PadScriptReadingAsync(string look, Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<bool> drawn)
    {
        var texts = _readingData!.Data!.Texts;
        var paper = Enumerable.Range(10, 290).Select(line => _areaSession!.QueryWrittenDocument(new((int)WrittenSubtype.Newspaper, line * 10), texts)).First(document => document is { Readable: true, Body.Count: 2 or 3 });
        OpenReading(paper, "pad", replaceWindows: true); await frames(2);
        RequirePadSheet(look, require, drawn);
        require(PadSheetShown() is { Writing.Kind: PadWritingKind.Newspaper } news && news.Open.Any(mark => mark.Letter == PadLetter.Masthead), $"{look}: the newspaper has its name");
        require(_readingPanel!.ArtView.Fillers > 0, $"{look}: the columns have room for fillers: {_readingPanel.ArtView.Fillers}");
        await press(JoyButton.A);
        require(PadWorldShown(), $"{look}: after what a script opened comes the world: {StackText()}");
        OpenReading(_areaSession!.QueryWrittenDocument(new((int)WrittenSubtype.Picture, UnsheetedPictureArt), texts), "pad", replaceWindows: true); await frames(2);
        require(ReadingOpen && drawn() && PadSheetShown()?.Writing.Picture is { } picture && _pad.Canvas!.Picture(picture) is not null && _readingPanel.StandsBack, $"{look}: a picture is shown alone, as large as it goes");
        await press(JoyButton.X); await frames(1);
        require(_pad.Layers.Top is PadReadingPage { ShowsPicture: true } && !_readingPanel.StandsBack, $"{look}: X shows the original's window of it");
        await press(JoyButton.B);
        require(PadWorldShown(), $"{look}: B closes it: {StackText()}");
    }

    // Invented words: a picture carries no text of the game.
    private async Task PadReadingCapturesAsync(Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<Task> mouse, Func<string, Task> save)
    {
        static MesFile Mes(string text) => MesFile.Parse(System.Text.Encoding.Latin1.GetBytes(text)).File!;
        const string story = "\tThe harbour of Brinmoor has two lamps. One of them is on every map; the other is lit by whoever has a boat to bring in and no wish to be asked about it.\n"
            + "\tI came there in the last week of autumn, with a crate that did not belong to me and a name that did not either. The master of the harbour looked at both and wrote down only the crate.\n";
        var texts = WrittenTexts.Create(Mes("{100}{37c THE SECOND LAMP\n}" + string.Concat(Enumerable.Range(101, 7).Select(n => $"{{{n}}}{{37 {story}}}"))), Mes("{1}{-}"), Mes("{1}{-}"),
            Mes(string.Concat(Enumerable.Range(1000, 12).Select(n => $"{{{n}}}{{{new[] { "CLASS OF", "SERVICE", "Class A", "Class B", "Class C", "Harbour Union", "Telegraph", "SYMBOLS", "ST-Stop", "ET-End", "NR-No Reply", "No office answers for the weather." }[n - 1000]}}}")) + "{1012}{ STOP }{400}{Lamp is out}{401}{Bring the ledger to the quay}{402}{Trust nobody with an umbrella}"), Mes("{1}{-}"));
        async Task Read(WrittenSubtype kind, int line, string name)
        {
            require(texts.Read((int)kind, line, false, null).Readable, "the invented text can be read: " + name);
            OpenReading(texts.Read((int)kind, line, false, null), name); await frames(3);
            require(ReadingOpen, "the reading of the picture opened: " + name);
        }
        await Read(WrittenSubtype.Book, 100, "A worn book");
        await mouse(); await frames(2);
        await save("reading-mouse");
        await press(JoyButton.LeftStick); await frames(1);
        await save("reading-book");
        await press(JoyButton.X); await frames(2);
        await save("reading-picture");
        await press(JoyButton.B); require(PadWorldShown(), $"after the picture comes the world: {StackText()}");
        await Read(WrittenSubtype.Telegram, 400, "Telegram"); await press(JoyButton.LeftStick);
        await save("reading-telegram");
        await press(JoyButton.B); require(PadWorldShown(), $"after the picture comes the world: {StackText()}");
        await press(JoyButton.LeftStick);
    }
}
