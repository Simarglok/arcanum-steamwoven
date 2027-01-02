using Arcanum.Data;
using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Arcanum.Scripting.Dialog;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.World;
using Arcanum.World.Tests;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    private const int MostPadTurns = 40;
    private const string MouseTalk = "talk-mouse"; // the original's picture of the same talk

    private AreaCompanionTemplate PadTalker() => _companionTemplates.First(template => template.Home.RuntimeMap == CurrentAreaMap && !SpeakerDead(template.Speaker));

    // A talk with somebody of the map, opened by the program as a script opens one, and played to its end by the pad alone.
    private async Task PadTalkAsync(Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<Task> mouse, Func<Task> shift, Func<bool> drawn)
    {
        var (session, settings, talker) = (_areaSession!, _gameSettings, PadTalker());
        var (rules, bubbles) = (session.Rules.Mode, AreaConversationState.EntityId(talker.Speaker.Row));
        _smokeTakesScriptedConversations = true;
        AreaSmokePlace(_mapTransfers!.Map, AreaSmokeStandable(_mapTransfers.Map, talker.HomeOrigin, 2));
        await frames(2);
        var (turns, ended) = (0, 0);
        try
        {
            foreach (var (mode, hd) in new[] { (RuleMode.Steamwoven, true), (RuleMode.Steamwoven, false), (RuleMode.Original, true), (RuleMode.Original, false) })
            {
                var look = $"{mode}, {(hd ? "HD" : "Original look")}";
                require(session.SelectRules(mode) != GameSessionDisposition.Rejected, look + " chosen");
                _gameSettings = _gameSettings with { HdInterface = hd }; SyncInterfaceHd(); await frames(3);
                BeginConversation(talker.Speaker);
                AreaSmokeFramesUntilConversation();
                await press(JoyButton.LeftStick);
                var conversation = _conversationPanel!.Conversation;
                require(ConversationOpen && conversation is { Phase: DialogConversationPhase.AwaitingSelection }, $"{look}: the talk opened: {_conversationNotice}");
                RequirePadTalk(look, require);
                require(!PadPauseHeld && !WorldPause, $"{look}: the world goes on while the talk is open: {StackText()}");
                await mouse();
                require(!drawn() && _conversationPanel._band.Visible && PadBubble(bubbles), $"{look}: with the mouse the original's band and bubble stand there");
                var unanswered = conversation!.Turn;
                await press(JoyButton.A);
                require(_pad.Plays && ConversationOpen && conversation.Turn == unanswered && conversation.Phase == DialogConversationPhase.AwaitingSelection, $"{look}: the A that takes the pad in hand gives no answer");
                RequirePadTalk(look + ", taken in hand with A", require);
                await mouse(); await shift(); await press(JoyButton.LeftStick);
                RequirePadTalk(look + ", again with the pad", require);
                await RequireLineStillAsync(look, require, frames, mouse, press);
                OpenMainMenu(MainMenuTexts(_arguments ?? _launchArguments!), AreaMenuWindow.InPlayLimited); await frames(2);
                require(MainMenuOpen && _pad.Layers.Top is PadMenuPage && _conversationPanel._band.Visible && PadBubble(bubbles), $"{look}: behind the game menu the talk stands in the original's picture");
                require(PadPauseHeld && WorldPause, $"{look}: the menu over the talk stops the world");
                await press(JoyButton.B);
                require(!MainMenuOpen, $"{look}: B closed the menu: {StackText()}");
                RequirePadTalk(look + ", after the menu", require);
                var given = new HashSet<(DialogNodeId, DialogResponseId)>();
                // frames: a bound on the answers given, one press each, not a wait
                for (var turn = 0; turn < MostPadTurns && ConversationOpen && ReferenceEquals(_conversationPanel.Conversation, conversation) && conversation!.Phase == DialogConversationPhase.AwaitingSelection; turn++)
                {
                    var before = conversation.Turn;
                    var options = conversation.Options;
                    var last = options.LastOrDefault(option => option.Block is null && option.Transition is DialogOptionTransition.Exit or DialogOptionTransition.ScriptLine or DialogOptionTransition.FinalLine) ?? options.Last(option => option.Block is null);
                    await press(JoyButton.B);
                    require(conversation.Turn == before && PadFocusText() == AreaConversationText.OptionText(last, false), $"{look}: B went to the last answer and gave none: '{PadFocusText()}'");
                    // An answer that was not given yet, the last ones first, so the talk does not go in a ring.
                    var pick = options.Reverse().FirstOrDefault(option => option.Block is null && !given.Contains((conversation.CurrentNode, option.ResponseId))) ?? last;
                    given.Add((conversation.CurrentNode, pick.ResponseId));
                    // frames: one press for each answer of the list, not a wait
                    for (var step = 0; step < options.Count && PadFocusText() != AreaConversationText.OptionText(pick, false); step++) await press(JoyButton.DpadUp);
                    await press(JoyButton.A); turns++;
                    require(conversation.Turn > before || conversation.Phase != DialogConversationPhase.AwaitingSelection, $"{look}: A gave the answer {pick.Number}");
                    require(pick.Transition != DialogOptionTransition.Direct || conversation.Phase != DialogConversationPhase.AwaitingSelection || pick.Target is not { } target || conversation.CurrentNode == target, $"{look}: the talk went where the answer leads: {conversation.CurrentNode}");
                    if (ConversationOpen && conversation.Phase == DialogConversationPhase.AwaitingSelection) RequirePadTalk($"{look}, turn {conversation.Turn}", require);
                }
                if (!ConversationOpen) ended++;
                EndConversation(); await frames(2);
                require(!AnyWindowOpen && _pad.Layers.Top is PadWorldPage && _pad.Hud.Stands, $"{look}: the world is back: {StackText()}");
                _floaters?.Bubbles.Remove(bubbles);
                await PadTalkScreenAsync(look, require, frames, press, mouse, shift);
            }
            require(ended > 0, "an answer of the pad ended a talk");
            GD.Print($"ARC-GPAD-6597 pad talk turns={turns} ended={ended} of 4");
        }
        finally { EndConversation(); session.SelectRules(rules); _gameSettings = settings; SyncInterfaceHd(); }
    }

    // While the world goes up behind the talk the line keeps the place it has at the end. The view stands so that the two are low in it, or nothing would have to go up.
    private async Task RequireLineStillAsync(string look, Action<bool, string> require, Func<int, Task> frames, Func<Task> mouse, Func<JoyButton, Task> press)
    {
        await mouse();
        var feet = ((IViewerPadPort)this).TalkFeet!.Value;
        // The pan moves the view, so the picture goes the other way.
        var up = (float)((Math.Max(feet.Hero.Y, feet.Speaker.Y) - GetViewport().GetVisibleRect().Size.Y * .8) / _camera!.ZoomScale);
        _camera.Pan(new(0, up)); await frames(1);
        var (talk, lifts, places) = (_pad.Talk, new HashSet<double>(), new HashSet<double>());
        // Every frame, those of the press too: the way up has only a few.
        void Look()
        {
            if (!_pad.Plays || _pad.Layers.Top is not PadTalkPage page) return;
            lifts.Add(_camera.Lift);
            places.Add(page.Elements().Single(element => element.Id == "line ground").Box.Y);
        }
        GetTree().ProcessFrame += Look;
        try
        {
            await press(JoyButton.LeftStick);
            // frames: the clock of the stage stands between two presses, so the world goes a pixel a frame; a bound on the way, which is 260 units at most
            for (var frame = 0; frame < 600 && talk.Gliding; frame++) await frames(1);
        }
        finally { GetTree().ProcessFrame -= Look; }
        require(!talk.Gliding && lifts.Count > 2 && places.Max() - places.Min() <= 2, $"{look}: the line stands still while the world goes up: {lifts.Count} heights to {lifts.Max():0}, line {places.Min():0.#} to {places.Max():0.#}");
        _camera.Pan(new(0, -up)); await frames(2);
        GD.Print($"ARC-GPAD-7032 {look}: {lifts.Count} heights of the world to {lifts.Max():0}, line within {places.Max() - places.Min():0.#}");
    }

    private bool PadBubble(string owner) => _floaters?.LayOutBubbles().Any(bubble => bubble.Owner == owner) == true;

    private string? PadFocusText() => _pad.Layers.Top.Elements().FirstOrDefault(element => element.Id == _pad.Layers.Focus)?.Text;

    // The layer shows what the talk holds, and the original's picture of it is away.
    private void RequirePadTalk(string when, Action<bool, string> require)
    {
        var talk = _conversationPanel!.Conversation!;
        var expected = talk.Options.Select(option => AreaConversationText.OptionText(option, false)).ToList();
        if (talk.NpcLine is { Text.Length: > 0 } line) expected.Insert(0, line.Text);
        var elements = _pad.Layers.Top.Elements();
        var shown = elements.Where(element => element.Text.Length > 0 && element.Id != "speaker").Select(element => element.Text).ToArray();
        // The name over the line is the one the map shows for them.
        var row = _conversationSpeaker!.Row;
        var name = HoverIndex() is { } index && index.Contains(row.Key) ? index.Name(row.Key) : null;
        require(name is { Length: > 0 } && elements.SingleOrDefault(element => element.Id == "speaker")?.Text == name, $"{when}: the name of the speaker stands over the line: {name}");
        require(_pad.Canvas is { Visible: true } && _pad.Layers.Top is PadTalkPage && shown.SequenceEqual(expected), $"{when}: the layer shows the talk: {string.Join("|", shown)}");
        require(PromptStripForSelfTest.Length == 0 && !_pad.Canvas!.Marks.Any(mark => mark.Text.EndsWith('…') && !expected.Any(text => text.EndsWith('…'))), $"{when}: nothing is cut: '{PromptStripForSelfTest}'");
        require(!_conversationPanel._band.Visible && !_conversationPanel._panel.Visible && !PadBubble(AreaConversationState.EntityId(_conversationSpeaker!.Row)), $"{when}: the original's band and bubble are away");
    }

    // The pad gives this answer of the open talk; for a stage that moves its own frames. What follows runs with the pad still in hand.
    private async Task PadGivesAnswerAsync(DialogOption option, Action<bool, string> require, Func<Task> follows)
    {
        var (settings, clock) = (_gameSettings, 5000.0);
        ResetControllersForSelfTest();
        _controllerClockForSelfTest = () => clock;
        try
        {
            _gameSettings = settings with { Control = ControlChoice.Gamepad, PadPreferences = PadPreferences.Default }; ConfigureControllers();
            void Press(JoyButton button)
            {
                foreach (var down in new[] { true, false })
                {
                    ObserveControllerInput(new InputEventJoypadButton { ButtonIndex = button, Pressed = down, Device = SimulatedPadId });
                    clock += .3;
                    SyncControllerPrompts();
                }
            }
            Press(JoyButton.LeftStick);
            RequirePadTalk("a talk a script opened", require);
            for (var i = 1; i < option.Number; i++) Press(JoyButton.DpadDown);
            require(PadFocusText() == AreaConversationText.OptionText(option, false), $"the focus is on answer {option.Number}: '{PadFocusText()}'");
            Press(JoyButton.A);
            await follows();
        }
        finally { _gameSettings = settings; ResetControllersForSelfTest(); ConfigureControllers(); SyncControllerPrompts(); }
    }

    // A talk of our own words with five answers, two of them long, over somebody of the map: with the pad and with the mouse.
    private async Task PadTalkCaptureAsync(Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<Task> mouse, Func<string, Task> save)
    {
        const string Short = "The river is high.";
        var text = "{1}{You are standing on my rope. That is either bad manners or an opening offer, and I have no patience for the first. Say what you want, or step back and let the crew work.}{You are standing on my rope.}{}{}{}{}\n"
            + "{2}{I am looking for a passage up the river, and I can pay for it.}{}{1}{}{10}{}\n{3}{Who asked about the gentleman with the grey case, and what did you tell them?}{}{1}{}{1}{}\n{4}{What do you have to sell?}{}{1}{}{1}{}\n"
            + "{5}{My friend here says that you once gave back a coin, and I would like to hear how that came about.}{}{1}{}{1}{}\n{6}{Good evening, Captain.}{}{1}{}{0}{}\n"
            + "{10}{" + string.Join(' ', Enumerable.Repeat("The river is high this year, and the last boat that went up came back without its boiler. I do not ask what my passengers carry, and I do not ask why they look over their shoulder.", 7)) + "}{" + Short + "}{}{}{}{}\n"
            + "{11}{I have another question.}{}{1}{}{1}{}\n{12}{Another time.}{}{1}{}{0}{}\n";
        var settings = _gameSettings;
        using var session = ConversationSessionFixture.Create();
        var state = new AreaConversationState(session, new(1), ["oid:synthetic-0"], 50);
        var talk = DialogConversation.Start(DlgReader.Read(System.Text.Encoding.Latin1.GetBytes(text)),
            new DialogConversationRequest(new DialogNodeId(1), new DialogParticipants(new DialogId(5), AreaConversationState.PcParticipant, AreaConversationState.Npc(0)),
                new DialogScriptLine(4), AreaConversationProfile.Diagnostic.Pc, AreaConversationProfile.Diagnostic.Names), new DialogConversationPorts(state, state, session.Flags, state));
        require(talk.Options.Count == 5, $"the talk of the picture has five answers: {talk.Options.Count} {talk.Failure}");
        // By day, and as far from each other as people who talk are.
        AreaSmokePlace(_mapTransfers!.Map, AreaSmokeStandable(_mapTransfers.Map, PadTalker().HomeOrigin, 2));
        ((IPadWorldHost)this).CentreView(); await frames(2);
        for (var hour = 0; hour < 24 && _areaAmbient!.Clock.Hour != 13; hour++) { _areaAmbient.AdvanceHours(1, AmbientSector()); LogAreaEvents(_areaAmbient); }
        PushAreaAmbient(); await frames(4);
        _conversationSpeaker = PadTalker().Speaker;
        require(ShowConversationPanel("pad capture", talk, null), "the talk of the picture opened");
        try
        {
            await press(JoyButton.LeftStick); await press(JoyButton.DpadDown); await frames(2);
            RequirePadSpeakersFree("the talk of the picture", require);
            require(PadOriginals().Length == 0, "the talk of the picture stands alone: " + PadOriginals());
            await save("talk");
            await mouse(); await frames(2);
            await save(MouseTalk);
            await press(JoyButton.LeftStick); // the pad is in hand again
            await press(JoyButton.DpadUp); await press(JoyButton.A); await frames(20);
            require(talk.CurrentNode == new DialogNodeId(10) && PadPrompts.Contains("RS Read on"), "the long line goes on with the right stick: " + string.Join(", ", PadPrompts));
            RequirePadSpeakersFree("the long line", require);
            await save("talk-long");
            await press(JoyButton.A);
            _gameSettings = settings with { PadPreferences = settings.PadPreferences with { Answers = PadAnswers.Leads } }; ConfigureControllers();
            await press(JoyButton.DpadDown); await frames(20);
            require(_pad.Layers.Top.Elements().Count(element => element.Role == "answer.asked") == 1 && _pad.Layers.Top.Elements().Any(element => element.Detail == "ends the talk"), "what was asked is quieter, and an answer tells that it ends the talk");
            await save("talk-leads");
        }
        finally { _gameSettings = settings; ConfigureControllers(); CloseWindowMode(InterfaceMode.Dialog); _floaters?.Bubbles.Remove(AreaConversationState.EntityId(_conversationSpeaker!.Row)); _conversationSpeaker = null; await frames(2); }
    }
}
