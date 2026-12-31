using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>On whom a starting talk centres the view, and which starts move it at all (0x412FD0, ledger CF5).</summary>
[TestClass]
public sealed class AreaTalkViewTests
{
    private const string Talk = "{1}{Well?}{}{}{}{}{}" + "{2}{Go on.}{}{1}{}{3}{}" + "{3}{Argh.}{}{}{}{}{}", LastLine = "{1}{Well?}{}{}{}{}{}{2}{Go on.}{}{1}{}{3}{fl 3}{3}{Not now.}{}{}{}{}{}";
    private static readonly AreaChart Chart = new(1000, 2000, new(0, 0), "talk view");

    [TestMethod]
    [DataRow(13, 20, true, "lower on the screen, to the left")]
    [DataRow(10, 23, true, "lower on the screen, to the right")]
    [DataRow(8, 23, true, "one row lower, far to the right")]
    [DataRow(7, 20, false, "higher")]
    [DataRow(12, 17, false, "one row higher, to the left")]
    [DataRow(13, 17, false, "on the hero's line: the hero")]
    [DataRow(10, 20, false, "on the hero's tile")]
    public void The_view_goes_to_the_one_who_stands_lower_and_on_one_line_to_the_hero(int x, int y, bool onSpeaker, string where)
    {
        var (hero, npc) = (new CellCoord(10, 20), new CellCoord(x, y));
        Assert.AreEqual(onSpeaker, AreaTalkView.OnSpeaker((hero.X, hero.Y), (npc.X, npc.Y)), where);
        Assert.AreEqual(onSpeaker, AreaCellPicking.Center(npc).Y > AreaCellPicking.Center(hero).Y, where + ": as the tiles are drawn");
        Assert.AreEqual(AreaCellPicking.Center(onSpeaker ? npc : hero), AreaTalkView.Centre(Chart, hero, (1000 + x, 2000 + y)), where);
    }

    [TestMethod]
    public void A_speaker_that_is_not_on_the_map_leaves_the_view_to_the_hero() =>
        Assert.AreEqual(AreaCellPicking.Center(new(10, 20)), AreaTalkView.Centre(Chart, new(10, 20), null));

    [TestMethod]
    public void A_started_talk_shows_the_pair_once_before_its_window()
    {
        using var f = AreaReactionConversationTests.Fixture.Create(Talk);
        CollectionAssert.AreEqual(new[] { "pair", "window" }, Shown(f));
    }

    [TestMethod]
    public void A_talk_that_ends_on_its_first_line_has_shown_the_pair()
    {
        using var f = AreaReactionConversationTests.Fixture.Create(LastLine);
        var start = f.Host.Begin(f.Speaker);
        // A greeting of the original's texts ends a talk this way; here a reply brought it to its last line before it is shown.
        start.Conversation!.Select(start.Conversation.Options[0].Token);
        Assert.AreEqual(Arcanum.Scripting.Dialog.DialogEndKind.NpcFinalLine, start.Conversation.End?.Kind);
        CollectionAssert.AreEqual(new[] { "pair", "last line" }, Shown(f, start));
    }

    [TestMethod]
    public void A_hostile_answer_leaves_the_view()
    {
        using var f = AreaReactionConversationTests.Fixture.Create(Talk);
        f.Host.NpcHostile = _ => true;
        CollectionAssert.AreEqual(new[] { "last line" }, Shown(f));
    }

    [TestMethod]
    public void A_refused_start_and_a_greeting_leave_the_view()
    {
        using var f = AreaReactionConversationTests.Fixture.Create(Talk);
        CollectionAssert.AreEqual(Array.Empty<string>(), Shown(f, new(AreaConversationStartStatus.DialogStartRefused, null, f.Speaker, "refused")));
        CollectionAssert.AreEqual(new[] { "greeting" }, Shown(f, new(AreaConversationStartStatus.GenericGreeting, null, f.Speaker, "greeting")));
        CollectionAssert.AreEqual(new[] { "window" }, Shown(f, new(AreaConversationStartStatus.EntryError, null, f.Speaker, "no talk")), "the window that tells a start that failed");
    }

    private static List<string> Shown(AreaReactionConversationTests.Fixture f, AreaConversationStart? start = null)
    {
        var live = new AreaDialogFlowTests.Live { Host = f.Host };
        new AreaDialogFlow(live).PresentTalkStart(f.Host, f.Speaker, start ?? f.Host.Begin(f.Speaker), replaceWindows: false);
        return live.Shown;
    }
}
