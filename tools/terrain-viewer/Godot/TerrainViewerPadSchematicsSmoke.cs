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
    private sealed class PadAllSchematics(AreaSchematicsBook book, Func<int, string> names, PadMeasure measure) : IPadSchematicsPort
    {
        public bool Open => true;
        public AreaSchematicsBook? Book => book;
        public string? NpcBuilder => null;
        public string NameOf(AreaSchematicSlot slot) => names(slot.Description);
        public string? Build(AreaSchematicsView sheet) => null;
        public double Measure(string text, double size, bool heavy) => measure(text, size, heavy);
    }

    private PadElement PadSheet(string id) => _pad.Layers.Top.Elements().Single(element => element.Id == id);
    private string[] PadSheetRows() => [.. _pad.Layers.Top.Elements().Where(element => element.List is not null && element.Picture is not null).Select(element => element.Id)];

    private async Task PadPartAsync(int part, Func<int, Task> frames)
    {
        // frames: one press for each part at most, not a wait
        for (var i = 0; i <= AreaSchematics.Disciplines && _pad.Layers.Top.Elements().Last(element => element.Marked && element.Id.StartsWith("part ", StringComparison.Ordinal)).Id != $"part {part}"; i++) await PadTriggerAsync(JoyAxis.TriggerRight, frames);
    }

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

    // What the page shows is what the window pages through; A builds as its button does, for the hero and for an NPC a talk named.
    private async Task PadSchematicsAsync(string look, Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<Task> mouse, Func<bool> drawn)
    {
        var (session, layers, data) = (_areaSession!, _pad.Layers, await TechSmokeDataAsync());
        PadLearnSchematics(data, require);
        await PadGoToAsync(PadTab.Schematics, require, press);
        async Task Lists(SessionNpcCrafter? crafter, string who)
        {
            for (var craft = 0; craft < AreaSchematics.Disciplines; craft++)
            {
                await PadPartAsync(craft + 1, frames);
                string[] expected = [.. Enum.GetValues<AreaSchematicTab>().SelectMany(tab => AreaSchematics.Records(session, data, tab, craft, crafter).Select(record => $"{tab} {record}"))];
                require(drawn() && PadSheetRows().SequenceEqual(expected), $"{look}: {who}, craft {craft} has the window's sheets {string.Join(",", expected)}: {string.Join(",", PadSheetRows())}");
            }
        }
        async Task Builds(string who, string builder, Action<int> give, Func<HashSet<string>> held, int record)
        {
            var schematic = data.Catalog.Read(record).Record!;
            var row = $"{AreaSchematicTab.Learned} {record}";
            foreach (var list in new[] { schematic.Component1, schematic.Component2 }) give(TechSmokeCheapest(data, list.Bases));
            await frames(1);
            await PadPartAsync(0, frames);
            require(PadSheetRows().Contains(row), $"{look}: {who} can build {record}: {string.Join(",", PadSheetRows())}");
            layers.SetFocus(row); await frames(1);
            require(PadSheet("part 1 needed").Detail.StartsWith("in the bag", StringComparison.Ordinal) && layers.Top.Elements().Any(element => element.Text == "Who builds it" && element.Detail == builder), $"{look}: the sheet tells the parts and who builds: {string.Join(" | ", layers.Top.Elements().Select(element => element.Text + ": " + element.Detail))}");
            require(_pad.Canvas!.Marks.Any(mark => mark.Kind == PadMarkKind.Picture && PadSchematicsPage.PrototypeOf(mark.Text) is not null && _pad.Canvas.Picture(mark.Text) is not null), $"{look}: a thing has its picture");
            await PadPicturesHdAsync(look, require, frames);
            var (before, revision, clock) = (held(), session.Version.Revision, session.QueryClockSnapshot().GameTimestampMs);
            await press(JoyButton.A);
            var said = AreaSchematics.CompletedText(data, AreaHoverIndex.TextProfile);
            require(session.Version.Revision > revision && held().Except(before).Any() && before.Except(held()).Any(), $"{look}: {who} built {record}: {_schematicMessage}");
            require(_schematicMessage!.StartsWith(said, StringComparison.Ordinal) && layers.Notice!() == _schematicMessage && session.QueryClockSnapshot().GameTimestampMs == clock, $"{look}: at once, and the game's words are told: '{layers.Notice!()}'");
            await mouse();
            require(!drawn() && SchematicsOpen && _schematicsPanel!.View!.Record == record, $"{look}: with the mouse the original's window stands there at the sheet that was built");
            await press(JoyButton.LeftStick);
        }

        await Lists(null, "the hero");
        await Builds("the hero", "You", prototype => TechSmokeGive(data, prototype), () => TechSmokeHeld(session).ToHashSet(StringComparer.Ordinal), SchematicCatalog.LearnedNumber(0, 1));
        await PadPartAsync(1, frames);
        if (layers.Top.Elements().FirstOrDefault(element => element.List is not null && element.Picture is not null && element.Grey) is { } grey)
        {
            var before = session.Version.Revision;
            layers.SetFocus(grey.Id);
            await press(JoyButton.A);
            var button = _schematicsPanel!.View!.Button;
            require(button != AssemblyButton.CanAssemble && session.Version.Revision == before && layers.Notice!() == _schematicsPanel.View.ButtonText && layers.Notice!() == PadSheet("open says").Text, $"{look}: a refusal in the game's words: '{layers.Notice!()}'");
        }
        await press(JoyButton.B);
        require(PadWorldShown(), $"{look}: B leaves the schematics: {StackText()}");

        var smith = PadSmith(require);
        await PadOpenSmithAsync(smith, look, require, frames);
        await Lists(smith, "the NPC");
        await Builds("the NPC", ParticipantName(SessionCombatant.Critter(smith.Npc)), prototype =>
        {
            var given = session.AddItemToNpc(session.Version, smith.Npc, data.Kind(prototype)!.Value, AreaInventoryHost.DiagnosticInsertCheck);
            require(given.Disposition == GameSessionDisposition.Changed, $"the NPC was given {prototype}: {given.Failure}");
        }, () => session.QueryNpcInventory(smith.Npc).Select(item => item.Entity).ToHashSet(StringComparer.Ordinal), SchematicCatalog.LearnedNumber(0, 1));
        await press(JoyButton.B);
        require(PadWorldShown(), $"{look}: B leaves the NPC's schematics: {StackText()}");
    }

    // With HD on and a pack (ARC_HD_PACK) every picture on the page that the pack holds is its HD one, with HD off none is.
    private async Task PadPicturesHdAsync(string look, Action<bool, string> require, Func<int, Task> frames)
    {
        HdInterfaceTexture[] Shown() => [.. _pad.Canvas!.Marks.Where(mark => mark.Kind == PadMarkKind.Picture).Select(mark => _pad.Canvas.Picture(mark.Text)).OfType<HdInterfaceTexture>()];
        if (!InterfaceHd.Enabled || InterfaceHd.Pack is not { } pack) { require(Shown().All(picture => !picture.IsHd), $"{look}: without HD the pictures are the original's"); return; }
        bool Held(HdInterfaceTexture picture) => picture.FrameForBoard is { Hd: { } sprite } frame && pack.ResolveSprite(sprite, frame.Rgba).Status == Arcanum.Data.Hd.HdFrameStatus.Hd;
        for (long until = 0; Shown().Any(picture => !picture.IsHd && Held(picture)) && SmokeWaiting(ref until);) await frames(1);
        require(Shown().Any(Held) && Shown().Where(Held).All(picture => picture.IsHd), $"{look}: the pictures of the page are the pack's: {Shown().Count(picture => picture.IsHd)} of {Shown().Count(Held)}");
    }

    // The window for an NPC as builder, queued as a talk queues it.
    private async Task PadOpenSmithAsync(SessionNpcCrafter smith, string look, Action<bool, string> require, Func<int, Task> frames)
    {
        _schematicScriptOpen = (ObjectMark.Of(_areaSession!), smith);
        for (long until = 0; !SchematicsOpen && SmokeWaiting(ref until);) await frames(1);
        await frames(2);
        require(SchematicsOpen && PadPageShown() == PadTab.Schematics && _schematicCrafter == smith, $"{look}: the talk's window opens as the page: {StackText()} {_schematicsStatus}");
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
            return new AreaSchematicsView(AreaSchematicTab.Learned, craft, "", 0, 1, record.Number, false, AreaSchematics.CatalogText(data, record.NameText, profile), AreaSchematics.CatalogText(data, record.DescriptionText, profile),
                Slot(record.Component1.Bases), Slot(record.Component2.Bases), Slot(record.Product.Bases), record.Quantity, AssemblyButton.ExpertiseLacking, AreaSchematics.CatalogText(data, record.Number / SchematicCatalog.RecordStride % 2, profile), "", 0, null);
        })];
        string[] crafts = [.. data.Texts.DisciplineNames.Select(name => AreaSchematics.DecodeText(name, profile))];
        sheets = [.. sheets.Select(sheet => sheet with { DisciplineName = crafts[sheet.Discipline] })];
        var measure = _pad.EnsureCanvas().Measure;
        PadStack stack = null!;
        var id = PadPageFrame.ScreenOf(PadTab.Schematics);
        var page = new PadSchematicsPage(new PadAllSchematics(new(crafts, new int[crafts.Length], sheets), description => AreaSchematics.Name(description, _hoverNames?.Catalog), (text, size, heavy) => measure(text, size, heavy)), _pad._pages.Frame, () => stack.Held(id), element => stack.SetFocus(id, element));
        stack = new(PadOriginalPage.Pages(() => { }, _pad._pages.Frame, page));
        stack.Follow(id);
        var cut = new List<string>();
        for (var craft = 0; craft < crafts.Length; craft++)
        {
            page.Do(PadPageFrame.PartAfter, null);
            foreach (var sheet in sheets.Where(sheet => sheet.Discipline == craft))
            {
                stack.SetFocus($"{sheet.Tab} {sheet.Record}");
                cut.AddRange(PadPicture.Draw(stack, Controllers.PadFamily, default, (text, size, heavy) => measure(text, size, heavy)).Where(mark => mark.Text.EndsWith('…')).Select(mark => $"{sheet.Record} '{mark.Text}'"));
            }
        }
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
        await PadGoToAsync(PadTab.Schematics, require, press);
        await PadPartAsync(1, frames);
        await PadPicturesHdAsync("capture", require, frames); await save("schematics-hero");
        await press(JoyButton.B);
        await PadOpenSmithAsync(smith, "capture", require, frames);
        await press(JoyButton.LeftStick);
        await PadPartAsync(0, frames);
        await PadPicturesHdAsync("capture", require, frames); await save("schematics-can");
        await mouse(); await save("schematics-mouse"); await press(JoyButton.LeftStick);
        await PadPartAsync(3, frames);
        for (var i = 0; i < 3; i++) await press(JoyButton.DpadDown);
        await press(JoyButton.A);
        await PadPicturesHdAsync("capture", require, frames); await save("schematics-missing");
        await press(JoyButton.B);
    }
}
