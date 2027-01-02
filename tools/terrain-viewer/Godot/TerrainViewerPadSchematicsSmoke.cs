using Arcanum.Data.Technology;
using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Technology;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // Every record of the player's data as a sheet, for what has to fit on the page.
    private sealed class PadAllSchematics(AreaSchematicsBook book, Func<int, string> names) : IPadSchematicsPort
    {
        public AreaSchematicsBook? Book => book;
        public bool Builds => true;
        public string NameOf(AreaSchematicSlot slot) => names(slot.Description);
        public string? Build(AreaSchematicsView sheet) => null;
    }

    private PadElement PadSheet(string id) => _pad.Layers.Top.Elements().Single(element => element.Id == id);
    private string[] PadSheetRows() => [.. _pad.Layers.Top.Elements().Where(element => element.List == "schematics" && element.Picture is not null).Select(element => element.Id)];

    private async Task PadRowAsync(string row, Func<int, Task> frames) { _pad.Layers.SetFocus(row); await frames(2); }

    // Degrees in every craft, the one fact made up for the NPC who builds.
    private SessionNpcCrafter PadSmith(Action<bool, string> require)
    {
        var npc = AreaConversationState.EntityId(PadTalker().Speaker.Row);
        require(AreaNpcCrafter(npc) is not null, "the talker's data as a builder");
        var facts = AreaNpcCrafter(npc)!;
        var stats = facts.Loaded.Sheet.Stats.ToArray(); stats[(int)CharacterStat.Intelligence] = 20;
        return new(facts.Loaded with { Sheet = facts.Loaded.Sheet with { TechDegrees = [.. Enumerable.Repeat(7, AreaSchematics.Disciplines)], Stats = [.. stats] } }, facts.Modifiers);
    }

    // The hero gets a degree and a found schematic once; what is there already stays.
    private void PadLearnSchematics(AreaSchematicData data, Action<bool, string> require)
    {
        var session = _areaSession!;
        if (TechSmokeDegree(session, 0) == 0)
        {
            TechSmokeEnsurePoints(session, 1);
            OpenSheet();
            require(SheetOpen && TechSmokeBuyDegree(0) == 1, "the sheet buys a degree: " + _sheetStatus);
            EndSheet();
        }
        if (session.QueryHeroFoundSchematics()!.Value.Length > 0) return;
        var document = _readingData!.Data!.Prototypes.Where(p => p.Value.Subtype == (int)Arcanum.Data.Written.WrittenSubtype.Schematic && p.Value.TextStartLine >= SchematicCatalog.FirstFound && data.Catalog.Discipline(p.Value.TextStartLine, data.Discipline) is >= 0)
            .OrderBy(p => p.Value.TextStartLine).First();
        var paper = TechSmokeGive(data, document.Key, new SessionItemKind(SessionItemType.Written, document.Key, 0, 0));
        var read = session.ReadWrittenItem(session.Version, paper, new(document.Value.Subtype, document.Value.TextStartLine));
        require(read.Disposition == GameSessionDisposition.Changed && session.QueryHeroFoundSchematics()!.Value.Length == 1, "the hero found a schematic: " + read.Failure);
    }

    // What the tab shows is what the window pages through, with what a degree would teach; A builds as the window's button does, for the hero and for an NPC a talk named.
    private async Task PadSchematicsAsync(string look, Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<Task> mouse, Func<bool> drawn)
    {
        var (session, layers, data) = (_areaSession!, _pad.Layers, await TechSmokeDataAsync());
        PadLearnSchematics(data, require);
        // The key opens the original's window, and the pad has the tab for it.
        OpenSchematics();
        for (long until = 0; (SchematicsOpen || !SheetOpen) && SmokeWaiting(ref until);) await frames(1);
        await frames(2);
        require(!SchematicsOpen && SheetOpen && drawn() && layers.Top is PadCharacterPage && layers.Top.Elements().Any(element => element.Id == PadSchematicsTab.Ready), $"{look}: the window of the schematics is the tab of the hero's page: {StackText()} '{layers.Focus}' '{layers.Notice?.Invoke()}'");
        async Task Lists(SessionNpcCrafter? crafter, string who)
        {
            for (var craft = 0; craft < AreaSchematics.Disciplines; craft++)
            {
                await PadRowAsync($"craft {craft}", frames);
                var learned = AreaSchematics.Records(session, data, AreaSchematicTab.Learned, craft, crafter).Count;
                var rows = layers.Top.Elements().Where(element => element.List == "schematics").ToArray();
                require(drawn() && rows.Length == TechDegreeRules.MaxDegree && rows.Count(row => !row.Grey) == learned && PadSheet($"craft {craft}").Detail == $"{learned} of {TechDegreeRules.MaxDegree}", $"{look}: {who}, craft {craft} has all degrees and {learned} are learned: {string.Join(",", rows.Select(row => row.Id + row.Grey))}");
            }
            await PadRowAsync(PadSchematicsTab.Found, frames);
            string[] found = [.. Enumerable.Range(0, AreaSchematics.Disciplines).SelectMany(craft => AreaSchematics.Records(session, data, AreaSchematicTab.Found, craft, crafter)).Select(record => $"found {record}")];
            require(PadSheetRows().SequenceEqual(found), $"{look}: {who} found {string.Join(",", found)}: {string.Join(",", PadSheetRows())}");
        }
        async Task Builds(string who, Action<int> give, Func<HashSet<string>> held, int record, bool npc)
        {
            const string row = "sheet 0";
            var schematic = data.Catalog.Read(record).Record!;
            foreach (var list in new[] { schematic.Component1, schematic.Component2 }) give(TechSmokeCheapest(data, list.Bases));
            await PadRowAsync(PadSchematicsTab.Ready, frames);
            require(PadSheetRows().Contains(row), $"{look}: {who} can build {record}: {string.Join(",", PadSheetRows())}");
            await PadRowAsync(row, frames);
            require(PadSheet("piece 1 says").Text.StartsWith("in the bag", StringComparison.Ordinal), $"{look}: the sheet tells the parts: {string.Join(" | ", layers.Top.Elements().Select(element => element.Text))}");
            bool Has(Func<string, bool> name) => _pad.Canvas!.Marks.Any(mark => mark.Kind == PadMarkKind.Picture && name(mark.Text) && _pad.Canvas.Picture(mark.Text) is not null);
            require(Has(name => PadArt.ReadPrototype(name) is not null), $"{look}: a thing has its picture");
            for (long until = 0; !Has(name => PadArt.ReadDrawing(name) is not null) && SmokeWaiting(ref until);) await frames(1);
            require(Has(name => PadArt.ReadDrawing(name) is not null), $"{look}: the sheet has the game's drawing");
            await PadPicturesHdAsync(look, require, frames);
            var (before, revision, clock) = (held(), session.Version.Revision, session.QueryClockSnapshot().GameTimestampMs);
            await press(JoyButton.A);
            var said = AreaSchematics.CompletedText(data, AreaHoverIndex.TextProfile);
            require(session.Version.Revision > revision && held().Except(before).Any() && before.Except(held()).Any(), $"{look}: {who} built {record}: {_schematicMessage}");
            require(_schematicMessage!.StartsWith(said, StringComparison.Ordinal) && layers.Notice!() == _schematicMessage && session.QueryClockSnapshot().GameTimestampMs == clock, $"{look}: at once, and the game's words are told: '{layers.Notice!()}'");
            await mouse();
            require(!drawn() && (npc ? SchematicsOpen && _schematicsPanel!.View!.Record == record : SheetOpen && !SchematicsOpen), $"{look}: with the mouse the original's window stands there");
            await press(JoyButton.LeftStick);
        }

        await Lists(null, "the hero");
        await Builds("the hero", prototype => TechSmokeGive(data, prototype), () => TechSmokeHeld(session).ToHashSet(StringComparer.Ordinal), SchematicCatalog.LearnedNumber(0, 1), npc: false);
        await PadRowAsync("craft 0", frames);
        if (layers.Top.Elements().FirstOrDefault(element => element.List == "schematics" && !element.Grey && element.Detail is "part missing" or "parts missing" or "skill too low") is { } missing)
        {
            var before = session.Version.Revision;
            await PadRowAsync(missing.Id, frames);
            await press(JoyButton.A);
            require(session.Version.Revision == before && layers.Notice!() is { Length: > 0 } why && layers.Top.Elements().Any(element => element.Id.StartsWith("fact ", StringComparison.Ordinal) && element.Text == why), $"{look}: a refusal in the game's words: '{layers.Notice!()}'");
        }
        await press(JoyButton.B);
        require(PadWorldShown(), $"{look}: B leaves the schematics: {StackText()}");

        var smith = PadSmith(require);
        await PadOpenSmithAsync(smith, look, require, frames);
        require(PadSheet("head").Text.StartsWith(ParticipantName(SessionCombatant.Critter(smith.Npc)), StringComparison.Ordinal), $"{look}: the page names who builds: {PadSheet("head").Text}");
        await Lists(smith, "the NPC");
        await Builds("the NPC", prototype =>
        {
            var given = session.AddItemToNpc(session.Version, smith.Npc, data.Kind(prototype)!.Value, AreaInventoryHost.DiagnosticInsertCheck);
            require(given.Disposition == GameSessionDisposition.Changed, $"the NPC was given {prototype}: {given.Failure}");
        }, () => session.QueryNpcInventory(smith.Npc).Select(item => item.Entity).ToHashSet(StringComparer.Ordinal), SchematicCatalog.LearnedNumber(0, 1), npc: true);
        await press(JoyButton.B);
        require(PadWorldShown(), $"{look}: B leaves the NPC's schematics: {StackText()}");
    }

    // The window for an NPC as builder, queued as a talk queues it.
    private async Task PadOpenSmithAsync(SessionNpcCrafter smith, string look, Action<bool, string> require, Func<int, Task> frames)
    {
        _schematicScriptOpen = (ObjectMark.Of(_areaSession!), smith);
        for (long until = 0; !SchematicsOpen && SmokeWaiting(ref until);) await frames(1);
        await frames(2);
        require(SchematicsOpen && _pad.Layers.Top is PadSchematicsPage && _schematicCrafter == smith, $"{look}: the talk's window opens as a page: {StackText()} {_schematicsStatus}");
    }

    // No name, description, thing or refusal of the player's data is cut on the page.
    private async Task PadSchematicTextsAsync(Action<bool, string> require)
    {
        var data = await TechSmokeDataAsync();
        var profile = AreaHoverIndex.TextProfile;
        AreaSchematicSlot Slot(IReadOnlyList<int> bases)
        {
            var prototype = bases.Count > 0 ? bases[0] + SchematicAlternatives.PrototypeOffset : 0;
            return new(prototype, data.Kind(prototype)?.Description ?? 0, false, false, data.Facts(prototype)?.Complexity ?? 0, data.Facts(prototype)?.Discipline ?? -1);
        }
        AreaSchematicsView[] sheets = [.. data.Catalog.Records.Where(record => record.Number < SchematicCatalog.FirstPlaceholder && data.Catalog.Discipline(record.Number, data.Discipline) is >= 0).Select(record =>
        {
            var craft = data.Catalog.Discipline(record.Number, data.Discipline)!.Value;
            return new AreaSchematicsView(AreaSchematicTab.Found, craft, "", 0, 1, record.Number, false, AreaSchematics.CatalogText(data, record.NameText, profile), AreaSchematics.CatalogText(data, record.DescriptionText, profile),
                Slot(record.Component1.Bases), Slot(record.Component2.Bases), Slot(record.Product.Bases), record.Quantity, AssemblyButton.ExpertiseLacking, AreaSchematics.CatalogText(data, record.Number / SchematicCatalog.RecordStride % 2, profile), "", 0, null, RecordArt: record.Art);
        })];
        string[] crafts = [.. data.Texts.DisciplineNames.Select(name => AreaSchematics.DecodeText(name, profile))];
        sheets = [.. sheets.Select(sheet => sheet with { DisciplineName = crafts[sheet.Discipline] })];
        var measure = _pad.EnsureCanvas().Measure;
        double Measure(string text, double size, bool heavy) => measure(text, size, heavy);
        PadStack stack = null!;
        var page = new PadSchematicsPage(new PadAllSchematics(new(crafts, new int[crafts.Length], sheets, new int[crafts.Length], []), description => AreaSchematics.Name(description, _hoverNames?.Catalog)), Measure, () => stack, () => PadLook.Usual, _pad._pages.Frame, () => "NPC", () => { }, () => { });
        stack = new(PadOriginalPage.Pages(() => { }, _pad._pages.Frame, page));
        stack.Follow(PadSchematicsPage.Id);
        var (cut, over) = (new List<string>(), new List<string>());
        stack.SetFocus(PadSchematicsTab.Found); PadPicture.Draw(stack, Controllers.PadFamily, default, Measure);
        foreach (var sheet in sheets)
        {
            stack.SetFocus($"found {sheet.Record}");
            cut.AddRange(PadPicture.Draw(stack, Controllers.PadFamily, default, Measure).Where(mark => mark.Text.EndsWith('…')).Select(mark => $"{sheet.Record} '{mark.Text}'"));
            if (stack.Elements(page).Where(element => element.Id.StartsWith("fact ", StringComparison.Ordinal)).Max(element => element.Box.Bottom) is > PadPageFrame.Bottom - 6 and var end) over.Add($"{sheet.Record} ends at {end:0}");
        }
        require(over.Count == 0, $"no sheet is longer than its panel: {string.Join(", ", over.Take(12))} ({over.Count})");
        require(sheets.Length > 0 && cut.Count == 0, $"{sheets.Length} sheets stand whole on the page: {string.Join(", ", cut.Distinct().Take(12))} ({cut.Distinct().Count()})");
        GD.Print($"ARC-GPAD-6619 pad schematics sheets={sheets.Length}");
    }

    private async Task PadSchematicCapturesAsync(Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<Task> mouse, Func<string, Task> save)
    {
        var (session, data) = (_areaSession!, await TechSmokeDataAsync());
        PadLearnSchematics(data, require);
        var smith = PadSmith(require);
        foreach (var craft in new[] { 0, 2, 5 })
        {
            var schematic = data.Catalog.Read(SchematicCatalog.LearnedNumber(craft, 1)).Record!;
            foreach (var list in new[] { schematic.Component1, schematic.Component2 }) session.AddItemToNpc(session.Version, smith.Npc, data.Kind(TechSmokeCheapest(data, list.Bases))!.Value, AreaInventoryHost.DiagnosticInsertCheck);
        }
        async Task Drawn() { for (long until = 0; !_pad.Canvas!.Marks.Any(mark => PadArt.ReadDrawing(mark.Text) is not null && _pad.Canvas.Picture(mark.Text) is not null) && SmokeWaiting(ref until);) await frames(1); await frames(2); }
        await PadGoToPartAsync(PadSchematicsPart, require, frames, press);
        await PadRowAsync("craft 0", frames); await save("schematics-craft");
        await PadRowAsync("sheet 0", frames); await Drawn(); await PadPicturesHdAsync("capture", require, frames); await save("schematics-hero");
        await PadRowAsync("craft 2", frames); await PadRowAsync("sheet 14", frames); await Drawn(); await save("schematics-learn");
        await PadRowAsync(PadSchematicsTab.Found, frames); await save("schematics-found");
        await press(JoyButton.B);
        await PadOpenSmithAsync(smith, "capture", require, frames);
        await press(JoyButton.LeftStick);
        await PadRowAsync(PadSchematicsTab.Ready, frames); await PadRowAsync("sheet 0", frames); await Drawn();
        await PadPicturesHdAsync("capture", require, frames); await save("schematics-can");
        await mouse(); await save("schematics-mouse"); await press(JoyButton.LeftStick);
        await press(JoyButton.B);
    }
}
