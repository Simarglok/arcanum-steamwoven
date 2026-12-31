using Arcanum.Input;
using Arcanum.World;

namespace Arcanum.Presentation.Tests;

/// <summary>ARC-DEV-4737: the decision tables of the game bar, the interface's modes, the options window and a new game; the viewer calls
/// the same rules.</summary>
[TestClass]
public sealed class AreaViewerRulesTests
{
    private static readonly AreaBarSurfaces None = new();

    [TestMethod]
    public void The_bars_play_with_a_session_and_hide_under_their_screens()
    {
        Assert.IsTrue(AreaGameBarRules.BarsOn(true, false, false, false));
        Assert.IsTrue(AreaGameBarRules.BarsOn(true, false, true, true));
        Assert.IsFalse(AreaGameBarRules.BarsOn(false, false, false, false));
        Assert.IsFalse(AreaGameBarRules.BarsOn(true, true, false, false));
        Assert.IsFalse(AreaGameBarRules.BarsOn(true, false, true, false));
        Assert.IsFalse(AreaGameBarRules.Shown(false, None));
        Assert.IsTrue(AreaGameBarRules.Shown(true, new(Conversation: true, WorldMap: true, WorldModal: true)));
        foreach (var hidden in new AreaBarSurfaces[] { new(MainMenu: true), new(SaveList: true), new(Palette: true) })
        {
            Assert.IsFalse(AreaGameBarRules.Shown(true, hidden), hidden.ToString());
        }
        // ARC-UI-3344: the original keeps the bars under these windows in both looks.
        foreach (var window in new AreaBarSurfaces[] { new(Barter: true), new(ItemService: true), new(Reading: true) })
            Assert.IsTrue(AreaGameBarRules.Shown(true, window), window.ToString());
    }

    [TestMethod]
    public void A_window_button_closes_its_window_or_opens_it_over_the_others()
    {
        Assert.AreEqual(AreaBarWindowPress.NotAvailable, AreaGameBarRules.WindowButton(false, true, None, false));
        Assert.AreEqual(AreaBarWindowPress.Close, AreaGameBarRules.WindowButton(true, true, new(Conversation: true), true));
        foreach (var owner in new AreaBarSurfaces[] { new(Palette: true), new(Conversation: true), new(SaveList: true), new(MainMenu: true) })
            Assert.AreEqual(AreaBarWindowPress.OwnsInput, AreaGameBarRules.WindowButton(true, false, owner, true), owner.ToString());
        Assert.AreEqual(AreaBarWindowPress.RefusedForHero, AreaGameBarRules.WindowButton(true, false, None, true));
        Assert.AreEqual(AreaBarWindowPress.Open, AreaGameBarRules.WindowButton(true, false, new(WorldMap: true, Barter: true, WorldModal: true), false));
        Assert.AreEqual("logbook: not available here", AreaGameBarRules.WindowNotice("logbook", AreaBarWindowPress.NotAvailable));
        Assert.AreEqual("logbook: ignored while another window owns input", AreaGameBarRules.WindowNotice("logbook", AreaBarWindowPress.OwnsInput));
        Assert.AreEqual("logbook: not available for the hero as it is", AreaGameBarRules.WindowNotice("logbook", AreaBarWindowPress.RefusedForHero));
        Assert.IsNull(AreaGameBarRules.WindowNotice("logbook", AreaBarWindowPress.Open));
    }

    [TestMethod]
    public void The_other_buttons_refuse_by_their_own_rules()
    {
        Assert.IsNull(AreaGameBarRules.CombatRefusal(true, new(Conversation: true)));
        Assert.AreEqual("combat: not available here", AreaGameBarRules.CombatRefusal(false, None));
        Assert.AreEqual("combat: ignored while a window is open", AreaGameBarRules.CombatRefusal(true, new(WorldModal: true)));
        Assert.AreEqual("combat: not available here", AreaGameBarRules.CombatRefusal(false, new(WorldModal: true)));
        Assert.IsNull(AreaGameBarRules.SkillsRefusal(new(Barter: true, WorldModal: true)));
        Assert.AreEqual("skills: ignored while another window owns input", AreaGameBarRules.SkillsRefusal(new(Conversation: true)));
        Assert.AreEqual("skills: ignored while another window owns input", AreaGameBarRules.SkillsRefusal(new(WorldMap: true)));
        Assert.IsNull(AreaGameBarRules.SpellsRefusal(true, new(Conversation: true)));
        Assert.AreEqual("spells: needs a hero on a map", AreaGameBarRules.SpellsRefusal(false, new(WorldModal: true)));
        Assert.AreEqual("spells: ignored while a window is open", AreaGameBarRules.SpellsRefusal(true, new(WorldModal: true)));

        Assert.AreEqual("fate points: not available here", AreaGameBarRules.FateRefusal(false, true, None));
        Assert.IsNull(AreaGameBarRules.FateRefusal(true, false, new(Palette: true, SaveList: true, MainMenu: true)));
        Assert.IsNull(AreaGameBarRules.FateRefusal(true, true, new(Conversation: true, WorldModal: true)));
        foreach (var blocker in new AreaBarSurfaces[] { new(WorldModal: true), new(Conversation: true), new(Barter: true), new(ItemService: true), new(Reading: true), new(WorldMap: true) })
            Assert.AreEqual("fate points: ignored while another window owns input", AreaGameBarRules.FateRefusal(true, false, blocker), blocker.ToString());

        Assert.AreEqual("sleep: not available here", AreaGameBarRules.SleepRefusal(false, false, None));
        Assert.IsNull(AreaGameBarRules.SleepRefusal(true, false, new(Barter: true, Reading: true, WorldModal: true)));
        Assert.IsNull(AreaGameBarRules.SleepRefusal(true, true, new(MainMenu: true)));
        foreach (var blocker in new AreaBarSurfaces[] { new(Palette: true), new(Conversation: true), new(SaveList: true), new(MainMenu: true), new(WorldMap: true) })
            Assert.AreEqual("sleep: ignored while another window owns input", AreaGameBarRules.SleepRefusal(true, false, blocker), blocker.ToString());
    }

    [TestMethod]
    public void A_programmatic_open_replaces_the_open_window_unless_the_dialog_or_the_hero_refuses()
    {
        Assert.AreEqual(AreaProgrammaticOpen.Clear, AreaInterfaceRules.ProgrammaticOpen(false, false, false, InterfaceMode.Book, true));
        Assert.AreEqual(AreaProgrammaticOpen.DialogStays, AreaInterfaceRules.ProgrammaticOpen(true, false, true, InterfaceMode.Dialog, true));
        Assert.AreEqual(AreaProgrammaticOpen.Replace, AreaInterfaceRules.ProgrammaticOpen(true, false, true, InterfaceMode.Book, false));
        Assert.AreEqual(AreaProgrammaticOpen.RefusedForHero, AreaInterfaceRules.ProgrammaticOpen(false, true, false, InterfaceMode.Book, true));
        Assert.AreEqual(AreaProgrammaticOpen.Replace, AreaInterfaceRules.ProgrammaticOpen(false, true, false, InterfaceMode.Dialog, false));
    }

    [TestMethod]
    public void The_panels_outside_the_stack_own_the_input_and_drop_targets()
    {
        Assert.IsFalse(AreaInterfaceRules.PanelOutsideStack(false, false, false, false, false, false));
        for (var i = 0; i < 6; i++) Assert.IsTrue(AreaInterfaceRules.PanelOutsideStack(i == 0, i == 1, i == 2, i == 3, i == 4, i == 5), $"panel {i}");
        Assert.IsFalse(AreaInterfaceRules.DropsTargets(false, false, false, false, false, false));
        Assert.IsTrue(AreaInterfaceRules.DropsTargets(false, true, false, false, false, false));
        Assert.IsFalse(AreaInterfaceRules.DropsTargets(false, true, true, false, false, false));
        foreach (var other in new[] { 0, 1, 2, 3 })
            Assert.IsTrue(AreaInterfaceRules.DropsTargets(other == 0, false, true, other == 1, other == 2, other == 3), $"panel {other}");

        var windows = new AreaInterfaceWindows();
        Assert.AreEqual(AreaWindowOpen.Opened, windows.Open(InterfaceMode.Inventory, () => { }, () => { }));
        Assert.IsFalse(AreaInterfaceRules.TargetOverInventory(windows, true));
        Assert.AreEqual(AreaTargetOpen.Opened, windows.OpenTarget(InterfaceMode.ItemTarget, overInventory: true));
        Assert.IsTrue(AreaInterfaceRules.TargetOverInventory(windows, true));
        Assert.IsFalse(AreaInterfaceRules.TargetOverInventory(windows, false));
        var holding = new AreaInterfaceWindows();
        Assert.AreEqual(AreaWindowOpen.Opened, holding.Open(InterfaceMode.Inventory, () => { }, () => { }));
        Assert.AreEqual(AreaTargetOpen.Opened, holding.OpenTarget(InterfaceMode.SpellTarget, overInventory: true));
        Assert.IsTrue(AreaInterfaceRules.TargetOverInventory(holding, false));
        var casting = new AreaInterfaceWindows();
        Assert.AreEqual(AreaWindowOpen.Opened, casting.Open(InterfaceMode.Loot, () => { }, () => { }));
        Assert.AreEqual(AreaTargetOpen.Opened, casting.OpenTarget(InterfaceMode.SpellTarget, overInventory: true));
        Assert.IsTrue(AreaInterfaceRules.TargetOverInventory(casting, false));
    }

    [TestMethod]
    public void A_key_over_an_open_window_takes_the_global_route()
    {
        var open = new AreaOverKeyFacts(true, false, InterfaceMode.Inventory, false, true, false, SleepActive: true, WindowActive: true);
        AreaOverKeyStep Step(AreaOverKey key, AreaOverKeyFacts facts) => AreaInterfaceRules.OverKey(key, facts);
        Assert.AreEqual(AreaOverKeyStep.NotTaken, Step(AreaOverKey.Escape, open with { AnyWindowOpen = false }));
        Assert.AreEqual(AreaOverKeyStep.NotTaken, Step(AreaOverKey.Escape, open with { PanelOutsideStack = true }));
        // Escape goes to the menu on press, release and under a dialog.
        Assert.AreEqual(AreaOverKeyStep.Menu, Step(AreaOverKey.Escape, open with { Pressed = false, Conversation = true }));
        Assert.AreEqual(AreaOverKeyStep.Options, Step(AreaOverKey.Other, open with { OptionsKey = true, Pressed = false, Conversation = true }));
        Assert.AreEqual(AreaOverKeyStep.NotTaken, Step(AreaOverKey.Other, open with { OptionsKey = true, Asking = true }));
        Assert.AreEqual(AreaOverKeyStep.NotTaken, Step(AreaOverKey.Other, open with { OptionsKey = true, OptionsTried = true }));
        var saving = open with { QuickSaveCloses = true, Pressed = false };
        Assert.AreEqual(AreaOverKeyStep.QuickSave, Step(AreaOverKey.QuickSave, saving));
        Assert.AreEqual(AreaOverKeyStep.QuickSave, Step(AreaOverKey.QuickSave, saving with { Mode = InterfaceMode.QuantityPicker, Asking = true }));
        Assert.AreEqual(AreaOverKeyStep.NotTaken, Step(AreaOverKey.QuickSave, saving with { Conversation = true }));
        Assert.AreEqual(AreaOverKeyStep.NotTaken, Step(AreaOverKey.QuickSave, open with { Pressed = false }));
        foreach (var ignored in new[] { open with { Conversation = true }, open with { Pressed = false }, open with { Echo = true }, open with { Silenced = true } })
        {
            Assert.AreEqual(AreaOverKeyStep.NotTaken, Step(AreaOverKey.Digit, ignored), ignored.ToString());
            Assert.AreEqual(AreaOverKeyStep.NotTaken, Step(AreaOverKey.Logbook, ignored), ignored.ToString());
        }
        Assert.AreEqual(AreaOverKeyStep.Hotkey, Step(AreaOverKey.Digit, open with { Focused = false }));
        Assert.AreEqual(AreaOverKeyStep.NotTaken, Step(AreaOverKey.Digit, open with { Asking = true }));
        Assert.AreEqual(AreaOverKeyStep.Sleep, Step(AreaOverKey.Sleep, open));
        Assert.AreEqual(AreaOverKeyStep.Swallow, Step(AreaOverKey.Sleep, open with { Focused = false }));
        Assert.AreEqual(AreaOverKeyStep.NotTaken, Step(AreaOverKey.Sleep, open with { SleepActive = false }));
        Assert.AreEqual(AreaOverKeyStep.NotTaken, Step(AreaOverKey.Sleep, open with { SleepOpen = true }));
        foreach (var key in new[] { AreaOverKey.Character, AreaOverKey.Inventory, AreaOverKey.Logbook, AreaOverKey.Schematics, AreaOverKey.WorldMap })
        {
            Assert.AreEqual(AreaOverKeyStep.ReplaceWindow, Step(key, open), key.ToString());
            Assert.AreEqual(AreaOverKeyStep.NotTaken, Step(key, open with { WindowOwn = true }), key.ToString());
            Assert.AreEqual(AreaOverKeyStep.NotTaken, Step(key, open with { WindowActive = false }), key.ToString());
            Assert.AreEqual(AreaOverKeyStep.NotTaken, Step(key, open with { Asking = true }), key.ToString());
            Assert.AreEqual(AreaOverKeyStep.Swallow, Step(key, open with { Focused = false, WindowRefusedForHero = true }), key.ToString());
            Assert.AreEqual(AreaOverKeyStep.RefusedForHero, Step(key, open with { WindowRefusedForHero = true }), key.ToString());
            Assert.IsNotNull(AreaInterfaceRules.WindowOf(key));
        }
        Assert.AreEqual(AreaOverKeyStep.NotTaken, Step(AreaOverKey.Other, open));
        Assert.IsNull(AreaInterfaceRules.WindowOf(AreaOverKey.Digit));
    }

    [TestMethod]
    public void The_quick_save_closes_the_inventory_family_and_what_stands_over_it()
    {
        InterfaceMode[] family = [InterfaceMode.Inventory, InterfaceMode.Barter, InterfaceMode.Loot, InterfaceMode.Steal, InterfaceMode.InventoryKind5, InterfaceMode.InventoryKind6];
        foreach (var window in Enum.GetValues<InterfaceMode>().Where(InterfaceModes.IsWindow))
        {
            var windows = new AreaInterfaceWindows();
            Assert.IsFalse(windows.QuickSaveCloses);
            Assert.AreEqual(AreaWindowOpen.Opened, windows.Open(window, () => { }, () => { }), window.ToString());
            Assert.AreEqual(family.Contains(window), windows.QuickSaveCloses, window.ToString());
        }
        // A cursor or a question over the window: the stack's top is not the window, and the window's close takes both.
        foreach (var (window, over) in new[] { (InterfaceMode.Inventory, InterfaceMode.ItemTarget), (InterfaceMode.Inventory, InterfaceMode.SpellTarget),
                     (InterfaceMode.Loot, InterfaceMode.SpellTarget), (InterfaceMode.Barter, InterfaceMode.QuantityPicker) })
        {
            var (windows, hidden, left) = (new AreaInterfaceWindows(), 0, 0);
            windows.Open(window, () => { }, () => hidden++);
            Assert.AreEqual(AreaTargetOpen.Opened, over == InterfaceMode.QuantityPicker ? windows.OpenOverlay(over, _ => left++) : windows.OpenTarget(over, true, _ => left++));
            Assert.IsTrue(windows.QuickSaveCloses, $"{over} over {window}");
            Assert.IsTrue(windows.Close(window));
            Assert.AreEqual((1, 1, 1), (hidden, left, windows.Stack.Depth), $"{over} over {window}");
            Assert.IsFalse(windows.QuickSaveCloses);
        }
        var aiming = new AreaInterfaceWindows();
        aiming.OpenTarget(InterfaceMode.SpellTarget, false);
        Assert.IsFalse(aiming.QuickSaveCloses, "a cursor over the world is no window");
    }

    [TestMethod]
    public void A_right_press_on_a_bar_strip_pops_a_full_window()
    {
        Assert.IsTrue(AreaInterfaceRules.RightPressPops(InterfaceMode.Logbook, false, false, false, false, true, false, true));
        Assert.IsFalse(AreaInterfaceRules.RightPressPops(InterfaceMode.Inventory, false, false, false, false, true, false, true));
        foreach (var blocker in Enumerable.Range(0, 7))
            Assert.IsFalse(AreaInterfaceRules.RightPressPops(InterfaceMode.Logbook, blocker == 0, blocker == 1, blocker == 2, blocker == 3,
                blocker != 4, blocker == 5, blocker != 6), $"blocker {blocker}");
        // A 800 × 600 screen at factor 2 in a 1700 wide view: the strips are above 82 and from 882 down, between 50 and 1650.
        bool Outside(float x, float y) => AreaInterfaceRules.OutsideGameView(x, y, 1200, 2, 50);
        Assert.IsTrue(Outside(50, 81));
        Assert.IsFalse(Outside(50, 82));
        Assert.IsFalse(Outside(800, 881));
        Assert.IsTrue(Outside(800, 882));
        Assert.IsFalse(Outside(49, 0));
        Assert.IsFalse(Outside(1650, 0));
        // The black above and below the screen in a window narrower than 4:3 is no strip. (ARC-UI-6566)
        Assert.IsTrue(Outside(800, 0));
        Assert.IsFalse(Outside(800, -1));
        Assert.IsTrue(Outside(800, 1199));
        Assert.IsFalse(Outside(800, 1200));
    }

    [TestMethod]
    public void An_option_change_is_checked_and_sent_to_its_setter()
    {
        var current = AreaGameSettings.Defaults;
        AreaOptionPlan Plan(AreaOption option, int value) => AreaOptionChange.Plan(current, option, value);
        Assert.AreEqual(new AreaOptionPlan(AreaOptionRoute.Difficulty, Settings: current with { Difficulty = 2 }), Plan(AreaOption.Difficulty, 2));
        foreach (var mode in new[] { 0, 1, 2 }) Assert.AreEqual(AreaOptionRoute.CombatMode, Plan(AreaOption.DefaultCombatMode, mode).Route);
        Assert.AreEqual(AreaOptionRoute.Refused, Plan(AreaOption.DefaultCombatMode, 3).Route);
        Assert.AreEqual(AreaOptionRoute.AlwaysRun, Plan(AreaOption.AlwaysRun, 1).Route);
        foreach (var volume in new[] { AreaOption.Effects, AreaOption.Voice, AreaOption.Music })
            Assert.AreEqual(AreaOptionRoute.Volume, Plan(volume, 7).Route);
        Assert.AreEqual(current with { AutoAttack = false }, Plan(AreaOption.AutoAttack, 0).Settings);
        foreach (var (option, value, expected) in new (AreaOption, int, AreaGameSettings)[]
        {
            (AreaOption.Floats, 2, current with { Floats = 2 }), (AreaOption.FloatSpeed, 10, current with { FloatSpeed = 10 }),
            (AreaOption.CombatTaunts, 0, current with { CombatTaunts = false }), (AreaOption.ViolenceFilter, 1, current with { ViolenceFilter = true }),
            (AreaOption.AutoSwitchWeapons, 1, current with { AutoSwitchWeapons = true }), (AreaOption.FollowerSkills, 0, current with { FollowerSkills = false }),
            (AreaOption.Brightness, 9, current with { Brightness = 9 }), (AreaOption.TextDuration, 10, current with { TextDuration = 10 }),
            (AreaOption.PromptStyle, (int)PromptStyle.PlayStation, current with { Prompts = PromptStyle.PlayStation }),
        })
            Assert.AreEqual(new AreaOptionPlan(AreaOptionRoute.Settings, Settings: expected), Plan(option, value), option.ToString());
        var scheme = Plan(AreaOption.ControlScheme, (int)ControlChoice.Original);
        Assert.AreEqual(AreaOptionRoute.Settings, scheme.Route);
        Assert.AreEqual(ControlChoice.Original, scheme.Settings!.Controls.Choice);
        foreach (var (option, value) in new[]
        {
            (AreaOption.Floats, 3), (AreaOption.FloatSpeed, -1), (AreaOption.CombatTaunts, 2), (AreaOption.ViolenceFilter, -1),
            (AreaOption.AutoSwitchWeapons, 2), (AreaOption.FollowerSkills, 2), (AreaOption.Brightness, 10), (AreaOption.TextDuration, 11),
            (AreaOption.EvidenceLog, 2 + AreaOptionTable.TestTaskCount),
        })
            Assert.AreEqual(new AreaOptionPlan(AreaOptionRoute.Refused, "out of range"), Plan(option, value), $"{option} {value}");
        Assert.AreEqual(AreaOptionRoute.EvidenceLog, Plan(AreaOption.EvidenceLog, 0).Route);
        Assert.AreEqual(AreaOptionRoute.EvidenceLog, Plan(AreaOption.EvidenceLog, 1 + AreaOptionTable.TestTaskCount).Route);
        Assert.AreEqual("out of range", Plan(AreaOption.EvidenceLog, -1).Refusal);
        Assert.AreEqual(AreaOptionRoute.Rules, Plan(AreaOption.Rules, 0).Route);
        Assert.AreEqual("no such rule mode", Plan(AreaOption.Rules, 9).Refusal);
        Assert.AreEqual("no such choice of the controls", Plan(AreaOption.ControlScheme, 9).Refusal);
        Assert.AreEqual("no such prompt style", Plan(AreaOption.PromptStyle, 9).Refusal);
        Assert.AreEqual("Module is not offered", Plan(AreaOption.Module, 0).Refusal);
    }

    [TestMethod]
    public void A_new_game_starts_on_the_start_scene_only()
    {
        var start = new AreaShownScene(true, false, "start", 1, true, false);
        Assert.IsNull(AreaNewGameRules.StartSceneRefusal(start));
        Assert.IsNull(AreaNewGameRules.StartSceneRefusal(start with { ShownMapName = null, CurrentMap = 7 }));
        Assert.AreEqual("no scene", AreaNewGameRules.StartSceneRefusal(start with { Loaded = false, InCave = true }));
        Assert.AreEqual("the shown map is the Crash Site cave", AreaNewGameRules.StartSceneRefusal(start with { InCave = true }));
        Assert.AreEqual("the shown map is town", AreaNewGameRules.StartSceneRefusal(start with { ShownMapName = "town", CurrentMap = 2 }));
        Assert.AreEqual("this scene's session came from a transfer or a load, not from its start", AreaNewGameRules.StartSceneRefusal(start with { FromStart = false }));
        Assert.AreEqual("--sector moved the scene's start away from the map list's start", AreaNewGameRules.StartSceneRefusal(start with { SectorMoved = true }));

        Assert.AreEqual((null, null), AreaNewGameRules.StartMap(null, 2, "town", "start"));
        Assert.AreEqual(("shown", null), AreaNewGameRules.StartMap("launched", 1, "shown", "listed"));
        Assert.AreEqual(("listed", null), AreaNewGameRules.StartMap("launched", 2, "town", "listed"));
        Assert.AreEqual((null, "the map list's start map (runtime map 1) is not known on the shown map"), AreaNewGameRules.StartMap("launched", 2, "town", null));

        Assert.IsNull(AreaNewGameRules.SceneFlowRefusal(false, false, false));
        Assert.AreEqual("a reset or reload is in progress", AreaNewGameRules.SceneFlowRefusal(true, true, true));
        Assert.AreEqual("another map is loading", AreaNewGameRules.SceneFlowRefusal(false, true, true));
        Assert.AreEqual("the start scene is loading", AreaNewGameRules.SceneFlowRefusal(false, false, true));
    }
}
