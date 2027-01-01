using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

// ARC-SCRIPT-4327: the start refusals of a dialog action (0x567460) are the shared flow's, in the order the original asks them: the hero down, can-speak, a second dialog, the combat-mode leave.
[TestClass]
public sealed class AreaDialogFlowTests
{
    private static readonly AreaSpeaker Speaker = new(0, null!, 7, 0, 0);

    [TestMethod]
    public void A_free_start_is_not_refused() => Assert.IsFalse(Flow(new Live(), out _).StartRefused(Speaker));

    [TestMethod]
    public void A_hero_that_is_down_refuses_first_with_its_notice()
    {
        var live = new Live { HeroDown = true, Open = true, StaysInCombat = true };
        Assert.IsTrue(Flow(live, out _).StartRefused(Speaker));
        StringAssert.Contains(live.LastNotice, "dead or unconscious");
    }

    [TestMethod]
    public void A_second_dialog_is_refused_silently_before_the_combat_leave()
    {
        var live = new Live { Open = true, StaysInCombat = true };
        Assert.IsTrue(Flow(live, out _).StartRefused(Speaker));
        Assert.IsFalse(live.LeaveAsked, "the combat-mode leave is the last test");
        Assert.IsNull(live.LastNotice);
    }

    [TestMethod]
    public void A_hero_held_in_combat_mode_refuses_last()
    {
        var live = new Live { StaysInCombat = true };
        Assert.IsTrue(Flow(live, out _).StartRefused(Speaker));
        Assert.IsTrue(live.LeaveAsked);
    }

    [TestMethod]
    public void A_heartbeat_talk_asked_while_a_conversation_is_open_is_dropped_and_one_for_another_map_too()
    {
        var talk = new ScrDialogStart(new ScrObjectRef(1, AreaScriptHost.PcCode), new ScrObjectRef(5, "npc:a"), 7, 0, 0);
        var live = new Live { Open = true, Map = 5 };
        var flow = Flow(live, out _);
        flow.AskTalk(talk);
        Assert.IsNotNull(flow.HeartbeatDialog);
        flow.OpenHeartbeatConversation();
        Assert.IsNull(flow.HeartbeatDialog);
        flow.AskTalk(talk);
        live.Map = 6; live.Open = false;
        flow.OpenHeartbeatConversation();
        Assert.IsNull(flow.HeartbeatDialog);
    }

    private static AreaDialogFlow Flow(Live live, out Live same) { same = live; return new AreaDialogFlow(live); }

    internal sealed class Live : IDialogFlowLive
    {
        public bool HeroDown, Open, StaysInCombat, LeaveAsked, Held, Blocked;
        public List<string> Reports { get; } = [];
        public int Map = 1;
        public string? LastNotice;
        public AreaConversationHost? Host { get; init; }
        public AreaConversationStart? Opened;
        public AreaSpeaker? OpenedFor;
        public AreaConversationHost? HostOf(AreaSpeaker speaker) => Host;
        public AreaCanSpeak CanSpeak { get; init; } = new(() => null, () => null, () => null, _ => false);
        public int ShownMap => Map;
        public bool ConversationOpen => Open;
        public bool HeroDownForDialog => HeroDown;
        public bool ProgrammaticOpenBlocked => Blocked;
        /// <summary>The session whose own exit gate answers for combat mode, with its facts; without it the fields do.</summary>
        public (GameSessionOwner Session, SessionCombatModeContext Mode, Func<SessionCombatExit> Exit)? Gate;
        public bool HeroHeldInCombatMode => Gate is { } gate ? gate.Session.QueryCombatMode(SessionCombatant.Hero) && !gate.Session.QueryCanExitCombatMode(gate.Exit()) : Held;
        public bool SpeakerSilentDead(AreaSpeaker speaker) => false;
        public bool CanStart(bool replaceWindows) => true;
        public bool CanOpenWindow() => true;
        public bool LeaveCombatModeForDialog() { LeaveAsked = true; return Gate is { } gate ? AreaDialogCombatLeave.Apply(gate.Session, gate.Mode, gate.Exit()).Proceeds : !StaysInCombat; }
        public bool ScriptedStartHeld(ScrDialogStart dialog, AreaSpeaker speaker) => false;
        public void StartRan() { }
        public void ScriptedStarting() { }
        /// <summary>What the player is shown, in order: the pair, the window, a last line, a greeting.</summary>
        public List<string> Shown { get; } = [];
        public void ShowPair(AreaSpeaker speaker) => Shown.Add("pair");
        public void OpenWindow(AreaSpeaker speaker, AreaConversationStart start)
        {
            Shown.Add("window");
            (OpenedFor, Opened) = (speaker, start);
        }
        public void CloseWindow(AreaSpeaker? speaker) => Open = false;
        public bool ClearWindowsForOpen(string who) => true;
        public void AdmitCompanionSpeakers() { }
        public void Quarantine() { }
        public void SpeakFinalLine(DialogConversation conversation, bool bubble) => Shown.Add("last line");
        public void ShowGreeting(AreaSpeaker speaker, AreaConversationStart start) => Shown.Add("greeting");
        public void DeadTalkEnded(AreaSpeaker speaker, AreaConversationStart start) { }
        public void ReleaseVoice() { }
        public void CompanionsChanged() { }
        public void ExpireBubble(AreaSpeaker? speaker) { }
        public void WindowEnd(DialogConversation conversation, AreaConversationHost host) { }
        public void Log(string line) { }
        public void Notice(string? notice) => LastNotice = notice;
        public void Refresh() { }
        public void Report(string kind, AreaSpeaker speaker, string? detail = null) => Reports.Add(kind);
    }
}
