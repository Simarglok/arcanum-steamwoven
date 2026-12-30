using System.Text.Json;
using Arcanum.Presentation;
using Arcanum.Simulation.Items;
using Arcanum.Presentation.Steamwoven;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-6762: what the windows of a smoke run draw from, with the HD option on. ARC_AREA_SOURCES=FILE (absolute, never in git) keeps the readings of the source overlay (ARC-UI-4215) without showing it, over whatever windows the
/// run opens and only while the kit in use is the one ARC_STEAMWOVEN_KIT names (a stage's synthetic or cut-down set is left out). The file holds, per window, how many readings it had, its background lines and each drawn element
/// by source and label, with the number of readings that had it (one that shows for a moment, before a copy is made, has few) and its first place. The walk below names the window it stands in (<see cref="Place"/>).
/// </summary>
internal sealed partial class InterfaceSourcesRecord : Node
{
    internal const string Variable = "ARC_AREA_SOURCES";

    private sealed class Element
    {
        public int Readings { get; set; }
        public float[] Place { get; set; } = [];
    }

    private sealed class Window
    {
        public int Readings { get; set; }
        public Dictionary<string, int> Backgrounds { get; } = [];
        public SortedDictionary<string, Element> Elements { get; } = new(StringComparer.Ordinal);
    }

    private readonly string _path;
    private readonly string _kit;
    private readonly AreaSourceOverlayLayer _layer;
    private readonly SortedDictionary<string, Window> _windows = new(StringComparer.Ordinal);
    private int _read;

    /// <summary>The name the readings are kept under beside the overlay's own window names; null leaves only those.</summary>
    internal string? Place { get; set; }

    /// <summary>How many readings of the run's own kit are kept so far.</summary>
    internal int Kept { get; private set; }

    // Black by the original too: the kit has no part for them (docs/ui/steamwoven-interface-trd.md, "Elements the old arts held").
    private static readonly string[] PlainFields = [": message field", ": save preview field"];

    /// <summary>What a place draws that the kit owes: a window without its kit background, a plain stand-in for a missing part. The plate of the first menus is the HD pack's 16:9 picture by the owner's choice (ARC-UI-3483).</summary>
    internal IEnumerable<string> Owed() => _windows.SelectMany(window => window.Value.Backgrounds.Keys.Where(line => line.Contains(": NO", StringComparison.Ordinal) && !line.Contains("16:9 plate", StringComparison.Ordinal))
        .Concat(window.Value.Elements.Keys.Where(key => key.StartsWith(UiSourceReport.Name(UiElementSource.StandIn), StringComparison.Ordinal) && !PlainFields.Any(field => key.EndsWith(field, StringComparison.Ordinal)))).Select(what => $"{window.Key}: {what}"));

    /// <summary>A window of the place, the bar's strips aside, had its background read: the kit's, or the 16:9 plate of the first menus (<see cref="Owed"/> judges the rest).</summary>
    internal bool StandsOnBackground(string place) => _windows.Any(window => window.Key.StartsWith(place + " / ", StringComparison.Ordinal) && !window.Key.Contains(" / HUD", StringComparison.Ordinal)
        && window.Value.Backgrounds.Keys.Any(line => line.StartsWith("kit background: yes", StringComparison.Ordinal) || line.Contains("16:9 plate", StringComparison.Ordinal)));

    private InterfaceSourcesRecord(string path, string kit, Func<AreaGameBarPanel?> bar)
    {
        (_path, _kit) = (path, kit);
        Name = "InterfaceSourcesRecord";
        ProcessMode = ProcessModeEnum.Always;
        _layer = new AreaSourceOverlayLayer(bar, () => { }) { Visible = false };
        AddChild(_layer);
    }

    internal static InterfaceSourcesRecord? FromEnvironment(Func<AreaGameBarPanel?> bar)
    {
        if (System.Environment.GetEnvironmentVariable(Variable) is not { Length: > 0 } path) return null;
        if (!System.IO.Path.IsPathRooted(path) || System.Environment.GetEnvironmentVariable(SteamwovenKitRoot.EnvName) is not { Length: > 0 } kit)
            throw new InvalidOperationException($"{Variable} needs an absolute path and {SteamwovenKitRoot.EnvName}");
        return new(path, kit, bar);
    }

    public override void _Process(double delta)
    {
        AreaSourceProbe.On = true; // a stage that shows and hides the overlay itself turns it off
        if (_layer.ReadingsForSelfTest == _read) return;
        _read = _layer.ReadingsForSelfTest;
        if (!InterfaceHd.Enabled || SteamwovenKitStore.Root != _kit) return;
        foreach (var line in _layer.SummaryForSelfTest())
        {
            var at = line.IndexOf(": ", StringComparison.Ordinal);
            if (at < 0) continue;
            var window = Of(line[..at]);
            window.Readings++;
            var text = line[(at + 2)..].Split(" | ")[0];
            if (text.StartsWith("kit background", StringComparison.Ordinal)) window.Backgrounds[text] = window.Backgrounds.GetValueOrDefault(text) + 1;
        }
        foreach (var group in _layer.ElementsForSelfTest().GroupBy(element => (element.Window, Key: $"{UiSourceReport.Name(element.Source)}: {element.Label}")))
        {
            var elements = Of(group.Key.Window).Elements;
            if (!elements.TryGetValue(group.Key.Key, out var known))
            {
                var first = group.First();
                elements[group.Key.Key] = known = new() { Place = [first.X, first.Y, first.Width, first.Height] };
            }
            known.Readings++;
        }
        Kept++;
        System.IO.File.WriteAllText(_path, JsonSerializer.Serialize(_windows));
    }

    private Window Of(string name) => _windows.TryGetValue(Key(name), out var window) ? window : _windows[Key(name)] = new();

    private string Key(string name) => Place is null ? name : $"{Place} / {name}";
}

public partial class ViewerToolsApp
{
    /// <summary>
    /// The variant "sources" of the Steamwoven bar smoke (ARC_STEAMWOVEN_VARIANTS=sources), with ARC_HD_PACK, ARC_STEAMWOVEN_KIT and ARC_AREA_SOURCES: every window, page and pop-up of the game that opens without a fight or a death stands
    /// open over the kit the run was given, for a few readings, at the first size of ARC_STEAMWOVEN_SIZES; each is saved with ARC_AREA_BAR_CAPTURE. The names begin with the window's row of docs/ui/steamwoven-interface-census.md. It
    /// fails when a window of the walk does not open, has no kit background where the kit has one, or draws a stand-in. (ARC-UI-6762)
    /// </summary>
    private async Task CaptureInterfaceSourcesAsync(AreaGameBarPanel panel, Window window, Func<int, Task> frames, Action<bool, string> require)
    {
        var record = GetChildren().OfType<InterfaceSourcesRecord>().FirstOrDefault();
        require(SteamwovenVariants().Count == 1, "the variant sources goes alone (the walk leaves the menus and the party as they are)");
        require(record is not null, $"the variant sources needs {InterfaceSourcesRecord.Variable}");
        SteamwovenKitStore.ClearOverride();
        await EnterSteamwovenSizeAsync(panel, window, SteamwovenSizes()[0], frames, require);
        for (long until = 0; (_barterData is null || _readingData is null || !FateArtReadyForSelfTest || !SleepArtReadyForSelfTest) && SmokeWaiting(ref until);) { AdoptBarterData(); AdoptReadingData(); await frames(1); }
        var absent = new List<string>();
        async Task Stand(string name)
        {
            if (_hud is not null) _hud.Visible = false; // the diagnostic text would lie over the pictures
            await frames(4);
            await WaitFramesResampledAsync(frames);
            await frames(12); // a reading that was on its way
            record!.Place = name;
            var from = record.Kept;
            for (long until = 0; record.Kept < from + 3 && SmokeWaiting(ref until);) await frames(1);
            require(record.Kept >= from + 3, $"[sources] {name} was read");
            // A play window or a menu screen stands on a background of its own, beside the two strips (the pop-ups of the H rows and the quit question do not).
            require(name[0] == 'H' || name.StartsWith("M11", StringComparison.Ordinal) || record.StandsOnBackground(name), $"[sources] {name} says what background it stands on");
            record.Place = null;
            await CaptureHudAsync("sources-" + name.Replace(' ', '-'), frames);
        }
        async Task At(string name, Action open, Func<bool> isOpen, Action close, params (string Name, Action Turn)[] pages)
        {
            if (AnyWindowOpen) { CloseOtherInterfaceWindows(); await frames(2); }
            open(); await frames(4);
            if (!isOpen()) { absent.Add(name); close(); return; }
            await Stand(name);
            foreach (var page in pages) { page.Turn(); await Stand(page.Name); }
            if (isOpen()) close();
            await frames(3);
        }
        void Menu(string letters) { if (MainMenuOpen) EndMainMenu("sources"); OpenMainMenu(MainMenuTexts(_arguments ?? _launchArguments!)); MenuLetters(letters); }

        await Stand("H01 H02 play screen");
        ToggleCombatMode(); await Stand("H06 combat mode"); ToggleCombatMode(); await frames(2);
        foreach (var (name, _, view, bind, _) in StripPanes().ToArray())
        {
            panel.AddPart(AreaBarStrip.Bottom, view);
            try { bind(); view.Visible = true; await Stand("H09 pane " + name); }
            finally { view.GetParent()?.RemoveChild(view); view.QueueFree(); }
        }
        await At("H15 fate", () => ToggleFate("sources"), () => FateOpen, () => ToggleFate("sources"));
        await At("H16 sleep", () => OpenSleep(), () => SleepOpen, CloseOtherInterfaceWindows);
        await At("G01 inventory", () => OpenInventory(), () => InventoryOpen, EndInventory,
            ("G01 inventory other view", () => _inventoryPanel!._area.SetHeroDoll(!_inventoryPanel._area.HeroDoll)), ("H05 quantity", () => _inventoryPanel!.AskQuantity("Arrows", 120)));
        await At("G02 loot", () => { if (SteamwovenLootTarget() is { } target) OpenContainerContents(target); }, () => ContainerLootOpen, EndInventory,
            ("G02 loot dolls", () => { _inventoryPanel!._area.SetHeroDoll(true); _inventoryPanel._area.SetBodyDoll(true); }));
        // The same pile read as a pocket being picked, as the kit smoke opens it (ARC-UI-3147).
        await At("G04 steal", () => { if (SteamwovenLootTarget() is { } target) { _pickPocketVictim = target.Entity; OpenInventory(target.Entity); } }, () => InventoryOpen, () => { EndInventory(); _pickPocketVictim = null; });
        await At("G03 barter", () => { if (SteamwovenBarter() is { } barter) OpenBarterWindow(barter); }, () => BarterOpen, CloseBarterByPlayer,
            ("G03 barter dolls", () => { _barterPanel!._area.SetHeroDoll(true); _barterPanel._area.SetBodyDoll(true); }));
        await At("G17 identify", () => SteamwovenOpenService(ItemServiceKind.Identify), () => ItemServiceOpen, EndItemService);
        await At("G17 repair", () => SteamwovenOpenService(ItemServiceKind.Repair), () => ItemServiceOpen, EndItemService);
        await At("G05 sheet", OpenSheet, () => SheetOpen, EndSheet,
            [.. new[] { ("G06 skills", AreaSheetTab.Skills), ("G07 tech", AreaSheetTab.Tech), ("G08 spells", AreaSheetTab.Spells), ("G09 schemes", AreaSheetTab.Schemes) }
                .Select(page => (page.Item1, (Action)(() => _sheetPanel!.SelectTabForSelfTest(page.Item2))))]);
        await At("G11 logbook", OpenLogbook, () => LogbookOpen, CloseLogbookByPlayer,
            [.. Enum.GetValues<AreaLogbookTab>().Skip(1).Select(tab => ("G11 logbook " + tab, (Action)(() => SelectLogbookTab(tab))))]);
        await At("G12 world map", OpenWorldMap, () => WorldMapOpen, CloseWorldMapByPlayer,
            ("G13 continent", () => _worldMapPanel!._artView!.SetKind(AreaWorldMapKind.Continent)),
            ("G14 town map", () => { if (_worldMapPanel!._artView!.HasTown) _worldMapPanel._artView.SetKind(AreaWorldMapKind.Town); else absent.Add("G14 town map"); }));
        await At("G15 schematics", () => OpenSchematics(), () => SchematicsOpen, CloseSchematicsByPlayer);
        // The six papers and the pictures the game opens, from the installed module's texts: this map's own objects need not have them.
        foreach (var (kind, document) in ReadingLookDocuments(SheetedPictures))
            await At("G16 reading " + kind, () => OpenReading(document, "sources", replaceWindows: true), () => ReadingOpen, CloseReadingByPlayer);
        if (_conversationHost is { } host && host.Speakers.Count > 0)
        {
            var speaker = host.Speakers[0];
            var entity = AreaConversationState.EntityId(speaker.Row);
            await At("G10 npc sheet", () => OpenNpcSheet(() => BuildNpcSheet(speaker.Row, entity), entity), () => SheetOpen, EndSheet);
        }
        else absent.Add("G10 npc sheet");
        if (JoinSheetCycleParty(_areaSession!, 1, require) is [var follower, ..])
        {
            BindAreaCompanions();
            for (long until = 0; _followerPortraits?.EntitiesForSelfTest.Contains(follower) != true && SmokeWaiting(ref until);) { AreaSmokeFrame(); await frames(1); }
            await Stand("H07 followers");
            await At("G10 follower sheet", () => OpenFollowerSheet(follower), () => SheetOpen, EndSheet);
        }
        else absent.Add("H07 followers");
        await At("M01 main menu", () => Menu(""), () => MainMenuOpen, () => EndMainMenu("sources"));
        await At("M02 single player", () => Menu("s"), () => _mainMenu?.Window == AreaMenuWindow.SinglePlayer, () => EndMainMenu("sources"));
        await At("M03 new game", () => Menu("sn"), () => _mainMenu?.Window == AreaMenuWindow.NewGame, () => EndMainMenu("sources"));
        await At("M04 options", () => Menu("o"), () => _mainMenu?.Window == AreaMenuWindow.Options, () => EndMainMenu("sources"),
            [.. Enum.GetValues<AreaOptionsPage>().Where(page => page != AreaOptionsPage.Game).Select(page => ("M04 options " + page, (Action)(() => ShowOptionsPageForSmoke(page, require))))]);
        await At("M05 save", () => OpenSaveList(AreaSaveListMode.Save), () => SaveListOpen, () => EndSaveList());
        await At("M06 load", () => OpenSaveList(AreaSaveListMode.Load), () => SaveListOpen, () => EndSaveList());
        await At("M07 premade", () => SteamwovenOpenMenuWindow(420, require), () => _mainMenu?.Window == AreaMenuWindow.PickCharacter, () => EndMainMenu("sources"));
        await At("M08 new character", () => SteamwovenOpenMenuWindow(421, require), () => _mainMenu?.Window == AreaMenuWindow.NewCharacter, () => EndMainMenu("sources"));
        await At("M09 editor", () =>
        {
            Menu("snn"); _mainMenuPanel!.NameClickForSelfTest(); MenuLetters("dain");
            foreach (var down in new[] { true, false }) InputWorld(new InputEventKey { Keycode = Key.Enter, PhysicalKeycode = Key.Enter, Pressed = down });
            _mainMenuPanel.AcceptForSelfTest();
        }, () => _mainMenu?.Window == AreaMenuWindow.CharacterEditor && CharacterEditorShown, () => EndMainMenu("sources"));
        // The same steps, then Return in the editor, which leads to the shop; its merchant is loaded behind the menu.
        Menu("snn"); _mainMenuPanel!.NameClickForSelfTest(); MenuLetters("dain");
        foreach (var down in new[] { true, false }) InputWorld(new InputEventKey { Keycode = Key.Enter, PhysicalKeycode = Key.Enter, Pressed = down });
        _mainMenuPanel.AcceptForSelfTest(); await frames(4);
        await At("M10 opening shop", () => { foreach (var down in new[] { true, false }) InputWorld(new InputEventKey { Keycode = Key.Enter, PhysicalKeycode = Key.Enter, Pressed = down }); },
            () => _mainMenu?.Window == AreaMenuWindow.Shop, () => EndMainMenu("sources"));
        if (MainMenuOpen) EndMainMenu("sources");
        HandleCloseRequest(); await frames(2);
        if (QuitAsking) { await Stand("M11 quit question"); QuickKey(Key.Escape); await frames(3); }
        else absent.Add("M11 quit question");

        require(absent.Count == 0, "[sources] every window of the walk opened; not: " + string.Join(", ", absent));
        var owed = record!.Owed().ToArray();
        require(owed.Length == 0, "[sources] the kit owes nothing: " + string.Join("; ", owed.Take(20)));
        GD.Print("ARC-UI-6762 interface sources PASS");
    }
}
