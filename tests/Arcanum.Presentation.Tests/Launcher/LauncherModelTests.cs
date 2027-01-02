using Arcanum.Data.Hd;
using Arcanum.Input;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Launcher;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Session.Launcher;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Presentation.Tests.Launcher.LauncherKit;

namespace Arcanum.Presentation.Tests.Launcher;

/// <summary>The focus, the values, the prompts and the way between the pages of the launcher's model. (ARC-UI-6743)</summary>
[TestClass]
public sealed class LauncherModelTests
{
    private static string Prompts(LauncherState state, LauncherWay way, LauncherFocus focus, LauncherQuestion? question = null)
        => string.Join(" | ", LauncherPrompts.Of(LauncherModel.Page(way.Page, state), state, way, focus, question).Select(prompt => string.Join(' ', prompt.Signs) + ": " + prompt.Text));

    private static LauncherFocus On(LauncherLineId id) => new(LauncherSpot.Line, Line: new(id));
    private static LauncherFocus Choice(LauncherLineId id, int at) => new(LauncherSpot.Choice, at, new(id));

    [TestMethod]
    public void The_line_Theme_ends_the_page_Screen_and_says_what_its_values_are()
    {
        foreach (var state in new[] { State(), State(hd: false) }) Assert.AreEqual(LauncherLineId.Theme, LauncherModel.Page(LauncherPage.Screen, state).Lines[^1].Key.Id);
        var line = Line(LauncherPage.Screen, State(hd: false), LauncherLineId.Theme);
        CollectionAssert.AreEqual(new[] { "Brass and Wood", "Dark Glass", "Auto" }, line.Choices.Select(choice => choice.Name).ToArray());
        Assert.AreEqual(("Theme", "Brass and Wood", ""), (line.Name, line.Value, line.Refused), "wood is the default, and it is no matter of HD");
        const string help = "The look of this launcher and of the game's gamepad pages. Auto is dark while this device is in dark mode.";
        foreach (var at in new[] { 0, 1, 2 }) Assert.AreEqual(help, line.HelpAt(at));
        var untold = Line(LauncherPage.Screen, State() with { DeviceTells = false }, LauncherLineId.Theme);
        Assert.AreEqual((help, "This device does not tell, so it is Brass and Wood. " + help), (untold.HelpAt(1), untold.HelpAt(2)));
        Assert.AreEqual("This build has only the plain look. " + help, Line(LauncherPage.Screen, State() with { Plain = true }, LauncherLineId.Theme).HelpAt());
    }

    [TestMethod]
    public void The_line_Theme_shows_the_choice_of_the_games_options()
    {
        foreach (var theme in Enum.GetValues<PadTheme>())
        {
            var chosen = AreaOptionChange.Plan(AreaGameSettings.Defaults, AreaOption.PadTheme, (int)theme).Settings!;
            var line = Line(LauncherPage.Screen, State() with { Game = chosen }, LauncherLineId.Theme);
            Assert.AreEqual((int)theme, line.Chosen);
            Assert.AreEqual(theme, (PadTheme)line.Chosen, "the host gets the place in the line as the theme");
        }
    }

    [TestMethod]
    public void The_focus_begins_on_Play_or_on_what_is_missing()
    {
        Assert.AreEqual(new LauncherFocus(LauncherSpot.Play), LauncherModel.Page(LauncherPage.Play, State()).First);
        var calm = LauncherModel.Page(LauncherPage.Play, State() with { Archive = Archive() });
        Assert.AreEqual(("Ready to play", 0), (calm.Heading, calm.Sentences.Count), "what is in order has no sentence");

        var missing = LauncherModel.Page(LauncherPage.Play, State(Screen(LauncherShowReason.FirstRun, LauncherSettings.Defaults, none: true)));
        Assert.AreEqual((false, new LauncherFocus(LauncherSpot.Sentence)), (missing.CanPlay, missing.First));
        CollectionAssert.AreEqual(new[] { LauncherAsk.ChooseFolder, LauncherAsk.UnpackInstaller, LauncherAsk.Open }, missing.Sentences.Select(sentence => sentence.Action!.Command.Ask).ToArray(), "three ways, and nothing else on a first run without the game");
        Assert.AreEqual(0, missing.Facts.Count);

        var gone = LauncherModel.Page(LauncherPage.Play, State(Screen(LauncherShowReason.FolderGone, now: Broken("Arcanum"))));
        Assert.AreEqual(("The game cannot start yet", LauncherAsk.ChooseFolder), (gone.Heading, gone.Sentences[gone.First.At].Action!.Command.Ask));

        var first = LauncherModel.Page(LauncherPage.Play, State(Screen(LauncherShowReason.FirstRun, LauncherSettings.Defaults)) with { Archive = Archive(installed: null) });
        CollectionAssert.AreEqual(new[] { LauncherAsk.Open, LauncherAsk.ToLine, LauncherAsk.InstallHd }, first.Sentences.Select(sentence => sentence.Action!.Command.Ask).ToArray(), "folder, rules and the offer of the HD");
        Assert.AreEqual(new LauncherFocus(LauncherSpot.Play), first.First);

        Assert.AreEqual(On(LauncherLineId.Window), LauncherModel.Page(LauncherPage.Screen, State()).First);
        Assert.AreEqual(new LauncherFocus(LauncherSpot.Cancel), LauncherModel.Work(State() with { Update = Update(LauncherUpdateState.Downloading) })!.First);
    }

    [TestMethod]
    public void A_refused_folder_is_named_once_and_a_failure_offers_its_way_out()
    {
        var screen = Screen(LauncherShowReason.FirstRun, LauncherSettings.Defaults, none: true);
        screen.UseFolder(Broken("Empty"));
        Assert.AreEqual(1, LauncherModel.Page(LauncherPage.Play, State(screen)).Sentences.Count(sentence => sentence.Problem));

        var ready = Screen();
        ready.BeginPrototypes();
        ready.PrototypesDone(new(PrototypeProvisionStatus.NoExecutable));
        var again = LauncherModel.Page(LauncherPage.Play, State(ready));
        Assert.AreEqual(LauncherAsk.Play, again.Sentences.Single().Action!.Command.Ask);
        Assert.AreEqual("", again.Said, "a failure is no remark");
        ready.BeginPrototypes();
        ready.PrototypesDone(new(PrototypeProvisionStatus.Cancelled));
        Assert.AreEqual(0, LauncherModel.Page(LauncherPage.Play, State(ready)).Sentences.Count, "what the player stopped is no failure");
    }

    [TestMethod]
    public void Left_and_right_stop_at_the_ends_and_pass_over_what_cannot_be_had()
    {
        var window = Line(LauncherPage.Screen, State() with { Window = 0 }, LauncherLineId.Window);
        Assert.AreEqual((null, 1), (window.Step(-1), window.Step(1)));
        Assert.IsNull(Line(LauncherPage.Screen, State() with { Window = 2 }, LauncherLineId.Window).Step(1));

        LauncherLine Zoom(int step, int cap, bool hd = true) => Line(LauncherPage.Screen, State() with { Game = AreaGameSettings.Defaults with { HdInterface = hd, WorldZoomStep = step }, WorldZoomCap = cap }, LauncherLineId.WorldZoom);
        Assert.AreEqual((2, null), (Zoom(1, 2).Step(1), Zoom(2, 2).Step(1)), "3x and 4x need a larger window");
        Assert.AreEqual(2, Zoom(4, 2).Step(-1), "from a value that can no longer be had back to the nearest that can");
        StringAssert.StartsWith(Zoom(1, 2).HelpAt(3), "Needs a larger window.");
        Assert.AreEqual((null, null), (Zoom(1, 4, hd: false).Step(1), Zoom(1, 4, hd: false).Step(-1)), "without HD the line stays and changes nothing");

        LauncherLine Source(HdPackSourceMode mode) => Line(LauncherPage.Hd, State() with { Game = AreaGameSettings.Defaults with { HdPackSource = mode } }, LauncherLineId.HdSource);
        Assert.AreEqual((0, null), (Source(HdPackSourceMode.GameFolder).Step(-1), Source(HdPackSourceMode.GameFolder).Step(1)), "Custom is passed over");
        Assert.AreEqual(1, Source(HdPackSourceMode.Custom).Step(-1), "and left again");
        Assert.IsNull(Line(LauncherPage.Game, State(), LauncherLineId.GameFolder).Step(1), "a line without values");
    }

    [TestMethod]
    public void A_choice_of_the_launchers_own_settings_carries_what_it_stores()
    {
        var state = State() with { Monitors = new([new(LauncherMonitors.SystemText, LauncherMonitor.System), new("DELL", new(1, "DELL"))], 0) };
        LauncherSettings After(LauncherPage page, LauncherLineId id, int at) => Line(page, state, id).Choices[at].Stores!(Stored);
        Assert.AreEqual(Stored with { Rules = RuleMode.Original }, After(LauncherPage.Game, LauncherLineId.Rules, 1));
        Assert.AreEqual(Stored with { SkipStartupMovies = true }, After(LauncherPage.Game, LauncherLineId.StartupMovies, 1));
        Assert.AreEqual(Stored with { ShowAtStart = true }, After(LauncherPage.Advanced, LauncherLineId.ShowScreen, 1));
        Assert.AreEqual(Stored with { HoldToQuit = false }, After(LauncherPage.Advanced, LauncherLineId.HoldToQuit, 0));
        Assert.AreEqual(Stored with { SeparateRenderThread = true }, After(LauncherPage.Advanced, LauncherLineId.DrawingThread, 1));
        Assert.AreEqual(Stored with { DebugMode = true }, After(LauncherPage.Advanced, LauncherLineId.DebugMode, 1));
        Assert.AreEqual(new LauncherMonitor(1, "DELL"), After(LauncherPage.Screen, LauncherLineId.Monitor, 1).Display.Monitor);

        var effects = HdEffects.Defaults with { Glow = true };
        foreach (var line in LauncherModel.Page(LauncherPage.HdEffects, State() with { Game = AreaGameSettings.Defaults with { HdInterface = true, HdEffects = effects } }).Lines.Where(line => line.Choices.Count > 0))
            for (var at = 0; at < line.Choices.Count; at++)
            {
                var changed = State() with { Game = AreaGameSettings.Defaults with { HdInterface = true, HdEffects = LauncherModel.WithEffect(effects, line.Key.Id, at) } };
                Assert.AreEqual(at, Line(LauncherPage.HdEffects, changed, line.Key.Id).Chosen, $"{line.Key.Id} {at}");
            }
        Assert.AreEqual(RelitLook.Brighter, LauncherModel.WithEffect(effects, LauncherLineId.PeopleLight, 2).PeopleLight);
    }

    [TestMethod]
    public void The_prompts_say_what_A_does_and_where_B_leads()
    {
        var (pad, way) = (State() with { Hand = LauncherHand.Pad }, new LauncherWay());
        Assert.AreEqual("A: Play | B: To Quit | RB: Pages", Prompts(pad, way, new(LauncherSpot.Play)), "no LB on the first page");
        Assert.AreEqual("A: Quit | RB: Pages", Prompts(pad, way, new(LauncherSpot.Quit)), "B does nothing on Quit");
        Assert.AreEqual("B: To Quit | RB: Pages", Prompts(pad, way, new(LauncherSpot.Tab)), "nor does A on the tab that is shown");
        way.Turn(1);
        Assert.AreEqual("A: Choices | B: To Play | LB RB: Pages", Prompts(pad, way, On(LauncherLineId.Window)));
        Assert.AreEqual("A: Choose | B: To the list | LB RB: Pages", Prompts(pad, way, Choice(LauncherLineId.Window, 1)));
        Assert.AreEqual("B: To the list | LB RB: Pages", Prompts(pad, way, Choice(LauncherLineId.Window, 0)), "no A on a choice that is taken already");
        Assert.AreEqual("B: To Play | LB RB: Pages", Prompts(State(hd: false) with { Hand = LauncherHand.Pad }, way, On(LauncherLineId.WorldZoom)), "nor on a line that cannot be changed");
        way.Turn(1);
        Assert.AreEqual("A: Open | B: To the list | LB RB: Pages", Prompts(pad, way, Choice(LauncherLineId.HdSource, 2)), "Custom asks for a folder");
        way.Open(LauncherPage.Advanced);
        Assert.AreEqual("A: Reset | B: To Play | LB: Pages", Prompts(pad, way, On(LauncherLineId.Reset)), "no RB on the last page");
        Assert.AreEqual("A: Keep them | B: Keep them", Prompts(pad, way, new(LauncherSpot.Keep), LauncherModel.ResetQuestion));
        Assert.AreEqual("A: Reset | B: Keep them", Prompts(pad, way, new(LauncherSpot.Do), LauncherModel.ResetQuestion));

        var needs = State(Screen(none: true)) with { Hand = LauncherHand.Pad };
        Assert.AreEqual("A: Choose folder | B: To Quit | RB: Pages", Prompts(needs, new(), new(LauncherSpot.Sentence)));
        var works = pad with { Update = Update(LauncherUpdateState.Downloading) };
        Assert.AreEqual("A: Cancel", Prompts(works, new(), new(LauncherSpot.Cancel)), "the other pages wait");
        Assert.AreEqual("A: Play | B: To Cancel", Prompts(works, new(), new(LauncherSpot.Play)));
        Assert.AreEqual("", Prompts(pad with { Update = Update(LauncherUpdateState.Restarting) }, new(), new(LauncherSpot.Cancel)), "a restart is not cut off");
    }

    [TestMethod]
    public void Signs_and_keys_are_named_for_the_device_in_hand_only()
    {
        LauncherState In(LauncherHand hand) => State() with { Hand = hand };
        var way = new LauncherWay();
        way.Turn(1);
        Assert.AreEqual("Enter: Choices | Esc: To Play | Q E: Pages", Prompts(In(LauncherHand.Keys), way, On(LauncherLineId.Window)));
        Assert.AreEqual("", Prompts(In(LauncherHand.Mouse), way, On(LauncherLineId.Window)) + Prompts(In(LauncherHand.Touch), way, On(LauncherLineId.Window)), "none for mouse and finger");
        StringAssert.Contains(Prompts(In(LauncherHand.Pad) with { Pad = GlyphFamily.PlayStation }, way, On(LauncherLineId.Window)), "L1 R1: Pages");

        string All(LauncherHand hand) => string.Join('\n', Enum.GetValues<LauncherPage>().SelectMany(page => LauncherModel.Page(page, In(hand)).Lines)
            .SelectMany(line => Enumerable.Range(0, Math.Max(1, line.Choices.Count)).Select(at => line.HelpAt(at))));
        foreach (var key in new[] { "F11", " H in the game", "Shift", "Alt+F4", " W travels" })
        {
            foreach (var hand in new[] { LauncherHand.Keys, LauncherHand.Mouse }) StringAssert.Contains(All(hand), key);
            foreach (var hand in new[] { LauncherHand.Pad, LauncherHand.Touch }) Assert.IsFalse(All(hand).Contains(key, StringComparison.Ordinal), $"{key} with {hand}");
        }
        // Both ways to open the screen are named where both can be used. (ARC-UI-6737)
        StringAssert.Contains(LauncherModel.HowToOpen(LauncherHand.Keys), "Shift, or View on a gamepad");
        StringAssert.StartsWith(LauncherModel.HowToOpen(LauncherHand.Pad), "View held");
        StringAssert.StartsWith(LauncherModel.HowToOpen(LauncherHand.Pad, GlyphFamily.PlayStation), "Create held");
    }

    [TestMethod]
    public void B_leads_to_the_line_that_opened_a_page_and_to_Play_before_Quit()
    {
        var (state, way) = (State(), new LauncherWay());
        way.Open(LauncherPage.Hd);
        way.Open(LauncherPage.HdFonts, On(LauncherLineId.HdFonts));
        Assert.AreEqual((LauncherPage.Hd, new LauncherBack(LauncherBackKind.ToOpener, "To HD")), (way.Tab, way.Back(state, On(LauncherLineId.FontsDefaults))));
        Assert.AreEqual(On(LauncherLineId.HdFonts), way.Return());
        Assert.AreEqual(new LauncherBack(LauncherBackKind.ToPlay, "To Play"), way.Back(state, On(LauncherLineId.Hd)));

        // From a sentence of the first page to the steps and on to the folders: the tab is Game's, and back goes the same way.
        way.Open(LauncherPage.Play);
        way.Open(LauncherPage.Steam, new(LauncherSpot.Sentence, 2));
        Assert.AreEqual((LauncherPage.Game, "To Play"), (way.Tab, way.Back(state, default).Text));
        way.Open(LauncherPage.Folders, On(LauncherLineId.SteamTarget));
        Assert.AreEqual(LauncherPage.Game, way.Tab);
        Assert.IsFalse(way.Turn(1), "in the list LB and RB go ten rows");
        var inside = state with { Folders = new(new("Pick"), [new("Home", At("a"))], At("a"), _ => new([], [])) };
        Assert.AreEqual(LauncherBackKind.UpOneFolder, way.Back(inside, default).Kind);
        Assert.AreEqual(LauncherBackKind.ToLine, way.Back(inside, new(LauncherSpot.Action, 0, new(LauncherLineId.FolderRow))).Kind, "from the press beside a row to the row first");
        inside.Folders!.Back();
        Assert.AreEqual("To the steps", way.Back(inside, default).Text);
        Assert.AreEqual(On(LauncherLineId.SteamTarget), way.Return());
        Assert.AreEqual(new LauncherFocus(LauncherSpot.Sentence, 2), way.Return());
        Assert.AreEqual((LauncherPage.Play, false), (way.Page, way.Turn(-1)), "nothing before the first page");
        way.Open(LauncherPage.Steam);
        Assert.IsTrue(way.Turn(1));
        Assert.AreEqual((LauncherPage.Advanced, false), (way.Page, way.Turn(1)), "the page after the marked tab, and nothing after the last");
    }

    [TestMethod]
    public void Work_names_its_step_what_becomes_of_the_game_and_what_a_stop_leaves()
    {
        var screen = Screen();
        screen.BeginInstall("setup.exe", "D:\\Games");
        screen.InstallProgress(new(GogInstallStage.Unpacking, 3120, 5034, 745L << 20, 1201L << 20, null));
        var unpack = LauncherModel.Work(State(screen))!;
        Assert.AreEqual((LauncherWorkKind.Unpack, "Unpack the files", "3120 of 5034 files, 745 of 1201 MB", false), (unpack.Kind, unpack.Steps[unpack.At], unpack.Count, unpack.PlayStays));
        Assert.AreEqual(.62, unpack.Share!.Value, .01);
        Assert.AreEqual(("Stop the unpacking?", "The files written so far stay in D:\\Games.", "Go on", "Stop"), (unpack.Question.Title, unpack.Question.Text, unpack.Question.Keep, unpack.Question.Do));

        var archive = Archive();
        archive.Begin();
        Assert.AreEqual((0, "The HD you have stays."), (LauncherModel.Work(State() with { Archive = archive })!.At, LauncherModel.Work(State() with { Archive = archive })!.Question.Text));
        archive.Report(3_200_000_000, 3_200_000_000, true, TimeSpan.FromSeconds(1));
        Assert.AreEqual((2, false), (LauncherModel.Work(State() with { Archive = archive })!.At, LauncherModel.Work(State() with { Archive = archive })!.CanStop), "the exchange is not cut off");
        Assert.IsFalse(LauncherModel.Page(LauncherPage.Play, State() with { Archive = archive }).CanPlay);

        // The screen of today lets a build download beside an unpacking: each has its own question.
        CollectionAssert.AreEqual(new[] { LauncherWorkKind.Unpack, LauncherWorkKind.Build }, LauncherWork.UnderWay(screen, null, Update(LauncherUpdateState.Downloading)).Select(work => work.Kind).ToArray());
        Assert.IsNull(LauncherModel.Work(State()));
        foreach (var stage in Enum.GetValues<PrototypeProvisionStage>())
        {
            var first = Screen();
            first.BeginPrototypes();
            first.PrototypesProgress(new(stage));
            var work = LauncherModel.Work(State(first))!;
            Assert.IsTrue(work.At < work.Steps.Count && work.Share is null, stage.ToString());
        }
    }

    [TestMethod]
    public void The_signs_beside_the_pages_are_those_of_the_device_and_show_where_a_page_is()
    {
        var (state, way) = (State(), new LauncherWay());
        LauncherSides? Sides(LauncherHand hand, GlyphFamily pad = GlyphFamily.Xbox) => LauncherPrompts.Sides(state with { Hand = hand, Pad = pad }, way);
        Assert.AreEqual(new LauncherSides("LB", false, "RB", true), Sides(LauncherHand.Pad), "nothing before the first page");
        way.Open(LauncherPage.HdFonts);
        Assert.AreEqual(new LauncherSides("L1", true, "R1", true), Sides(LauncherHand.Pad, GlyphFamily.PlayStation));
        way.Open(LauncherPage.Advanced);
        Assert.AreEqual(new LauncherSides("Q", true, "E", false), Sides(LauncherHand.Keys), "nothing after the last");
        Assert.IsNull(Sides(LauncherHand.Mouse) ?? Sides(LauncherHand.Touch));
        way.Open(LauncherPage.Folders);
        Assert.AreEqual(new LauncherSides("LB", false, "RB", false), Sides(LauncherHand.Pad), "in the list of folders they go ten rows");
        Assert.IsNull(LauncherPrompts.Sides(state with { Hand = LauncherHand.Pad, Update = Update(LauncherUpdateState.Downloading) }, way), "the pages wait for an installation");
    }

    [TestMethod]
    public void A_long_path_is_cut_between_two_folders_and_stands_whole_beside_the_list()
    {
        foreach (var (path, wanted) in new[]
                 {
                     (@"D:\GOG Games\Arcanum", @"D:\GOG Games\Arcanum"), (@"C:\Program Files (x86)\Steam\steamapps\common\Arcanum", @"C:\…\steamapps\common\Arcanum"),
                     ("/Users/player/Library/Application Support/Steam/depot_500811", "/…/Steam/depot_500811"), (@"\\server\share\old games\from the attic\Arcanum", @"\\server\…\Arcanum"),
                     (@"C:\Games\A folder with a name that nobody can read at once\", @"C:\…\A folder with…ead at once\"), ("a name of more than thirty-two letters", "a name of more t…rty-two letters"),
                 })
        {
            Assert.AreEqual(wanted, LauncherModel.Short(path));
            Assert.IsTrue(wanted.Length <= LauncherModel.ShortPath, wanted);
        }
        // Whatever the path, the line stays short and nothing is thrown.
        for (var length = 0; length < 80; length++)
            foreach (var path in new[] { new string('x', length), "/" + new string('x', length), "/a/" + new string('x', length) + "/", new string('/', length), @"\\" + new string('s', length) + @"\share\game" })
                Assert.IsTrue(LauncherModel.Short(path).Length <= LauncherModel.ShortPath && LauncherModel.Short(path).Length <= path.Length, path);
        var found = Line(LauncherPage.Game, State(Screen(now: Ready("a folder/with many/others in it/Arcanum"))), LauncherLineId.GameFolder);
        Assert.IsTrue(found.Value.Contains('…') && found.Whole.EndsWith("Arcanum", StringComparison.Ordinal) && !found.Whole.Contains('…'));
    }

    [TestMethod]
    public void A_font_that_stands_in_for_a_missing_one_says_so_and_can_be_taken()
    {
        var state = State() with { Hand = LauncherHand.Pad, Fonts = [new("General text", ["A (default)", "B"], 1, "C"), new("Numbers", ["A", "B"], 1)] };
        var (page, way) = (LauncherModel.Page(LauncherPage.HdFonts, state), new LauncherWay());
        way.Open(LauncherPage.HdFonts);
        StringAssert.StartsWith(page.Lines[0].HelpAt(), "C belongs here");
        StringAssert.StartsWith(page.Lines[1].HelpAt(), "The font of this place");
        LauncherFocus On(int line) => new(LauncherSpot.Choice, 1, new(LauncherLineId.Font, line));
        Assert.AreEqual(("Choose", ""), (LauncherPrompts.Does(page, state, On(0)), LauncherPrompts.Does(page, state, On(1))));
    }

    [TestMethod]
    public void The_steps_of_the_game_data_never_go_back()
    {
        // The order of a first start with neither prototypes nor map files: it saves before the maps and after them.
        PrototypeProvisionStage[] order = [PrototypeProvisionStage.Checking, PrototypeProvisionStage.Building, PrototypeProvisionStage.Storing, PrototypeProvisionStage.BuildingMaps, PrototypeProvisionStage.Storing];
        var screen = Screen();
        for (var time = 0; time < 2; time++)
        {
            screen.BeginPrototypes();
            var steps = order.Select(stage => { screen.PrototypesProgress(new(stage)); return LauncherModel.Work(State(screen))!.At; }).ToArray();
            CollectionAssert.AreEqual(new[] { 0, 1, 1, 2, 2 }, steps, $"start {time}");
            screen.PrototypesDone(new(PrototypeProvisionStatus.Cancelled));
        }
    }

    [TestMethod]
    public void The_question_before_a_reset_promises_nothing_of_a_file_that_cannot_be_read()
    {
        Assert.AreEqual(LauncherModel.ResetQuestion, LauncherModel.ResetQuestionOf(Screen()));
        foreach (var file in new[] { LauncherSettingsReadStatus.OtherSchema, LauncherSettingsReadStatus.Unreadable })
            StringAssert.Contains(LauncherModel.ResetQuestionOf(Screen(file: file)).Text, "the game folder too", file.ToString());
    }

    [TestMethod]
    public void An_HD_choice_that_was_not_saved_is_named_on_the_page_where_it_was_made()
    {
        var state = State() with { HdProblem = "the HD settings could not be saved" };
        foreach (var page in new[] { LauncherPage.Screen, LauncherPage.Hd, LauncherPage.HdEffects, LauncherPage.HdFonts })
            StringAssert.StartsWith(LauncherModel.Page(page, state).Said, "The HD settings could not be saved", page.ToString());
        foreach (var page in new[] { LauncherPage.Game, LauncherPage.Advanced }) Assert.AreEqual("", LauncherModel.Page(page, state).Said, page.ToString());
        // The monitor is on the page Screen too, and goes into another part of the file.
        state.Screen.Kept(LauncherSettingsSaveStatus.Failed);
        var said = LauncherModel.Page(LauncherPage.Screen, state).Said;
        StringAssert.StartsWith(said, "The HD settings could not be saved. ");
        StringAssert.EndsWith(said, state.Screen.Notice);
    }

    [TestMethod]
    public void The_details_are_named_after_what_has_the_focus()
    {
        var state = State(Screen(none: true, reason: LauncherShowReason.FirstRun));
        var first = LauncherModel.Page(LauncherPage.Play, state);
        Assert.AreEqual("Choose folder", LauncherModel.TitleOf(first, first.First));
        Assert.AreEqual("Quit", LauncherModel.TitleOf(first, new(LauncherSpot.Quit)));
        var game = LauncherModel.Page(LauncherPage.Game, State());
        Assert.AreEqual("Rules", LauncherModel.TitleOf(game, new(LauncherSpot.Choice, 1, new(LauncherLineId.Rules))));
        Assert.AreEqual("HD", LauncherModel.TitleOf(game, new(LauncherSpot.Tab, (int)LauncherPage.Hd)));
    }
}
