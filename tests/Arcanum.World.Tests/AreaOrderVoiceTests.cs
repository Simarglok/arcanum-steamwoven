using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>The one entry of the hero's orders (0x4C2F00, 0x4C31A0): a key's preset, a portrait menu's row and a typed line pass the sleeping speech filter alike. Invented words.</summary>
[TestClass]
public sealed class AreaOrderVoiceTests
{
    private const string Module = "module";

    private static BroadcastKeywords Words() => new([("hold", CompanionOrderType.Wait), ("come", CompanionOrderType.Follow), ("join up", CompanionOrderType.Follow), ("near", CompanionOrderType.StayClose),
        ("far", CompanionOrderType.SpreadOut), ("go", CompanionOrderType.WalkHere), ("hit", CompanionOrderType.Attack), ("stop", CompanionOrderType.BackOff)])
        { Presets = ["#go", "#hit", "#near", "#far", "#stop", "Join up"] };

    private static (AreaOrderVoice Voice, SleepSpeechFilter Filter) Voice()
    {
        var filter = new SleepSpeechFilter("zq", ["mm"]);
        return (new(_ => (AreaBroadcastKeywordsStatus.Ready, Words(), ""), _ => (AreaSleepFilterStatus.Ready, filter, "")), filter);
    }

    private static CompanionOrderRequest All(CompanionOrderType type) => new(type, CompanionOrderAddressing.All, [], Tile: new(3, 4));

    private static readonly CompanionOrderRuleProfile Original = CompanionOrderRuleProfile.Original, Steamwoven = CompanionOrderRuleProfile.Steamwoven;

    [TestMethod]
    public void An_awake_heros_preset_and_row_go_on_as_they_came_and_are_said()
    {
        var voice = new AreaOrderVoice(_ => (AreaBroadcastKeywordsStatus.Ready, Words(), ""), _ => throw new AssertFailedException("filter read"));
        foreach (var (request, original, steamwoven) in new[]
        {
            (All(CompanionOrderType.WalkHere), "#go", "go"), (All(CompanionOrderType.BackOff), "#stop", "stop"), (All(CompanionOrderType.Follow), "#Join up", "Join up"),
            (new(CompanionOrderType.Wait, CompanionOrderAddressing.Portrait, [], "a", "Wait"), "Virgil Wait", "Virgil Wait"),
        })
            foreach (var (profile, said) in new[] { (Original, original), (Steamwoven, steamwoven) })
            {
                var spoken = voice.Speak(Module, request, false, false, profile, _ => "Virgil");
                Assert.AreSame(request, spoken.Request);
                Assert.AreEqual(said, spoken.Text);
            }
    }

    [TestMethod]
    public void The_key_that_names_nobody_is_said_and_goes_out_as_its_text()
    {
        var spoken = Voice().Voice.Speak(Module, All(CompanionOrderType.None), false, false, Original, _ => null);
        Assert.AreEqual("Join up", spoken.Text);
        Assert.AreEqual((CompanionOrderAddressing.Text, "Join up"), (spoken.Request!.Addressing, spoken.Request.Text));
        Assert.AreEqual(0, CompanionOrderRules.TypedReceivers([new("a", "Virgil", 1)], spoken.Request.Text!, spoken.Request.Keywords!).Count);
    }

    [TestMethod]
    public void A_typed_line_loses_only_the_sign_in_the_bubble_and_its_followers_read_all_of_it()
    {
        var typed = new CompanionOrderRequest(CompanionOrderType.None, CompanionOrderAddressing.Text, []) { Text = "# hold" };
        var spoken = Voice().Voice.Speak(Module, typed, false, false, Steamwoven, _ => null);
        Assert.AreEqual(("hold", "# hold"), (spoken.Text, spoken.Request!.Text));
        Assert.AreEqual("# hold", Voice().Voice.Speak(Module, typed, false, false, Original, _ => null).Text);
        Assert.AreEqual("", Voice().Voice.Speak(Module, typed with { Text = "#" }, false, false, Steamwoven, _ => null).Text);
    }

    [TestMethod]
    public void A_line_or_file_the_player_lacks_makes_no_bubble_and_the_order_goes_out()
    {
        foreach (var words in new[] { null, new BroadcastKeywords([]), new BroadcastKeywords([]) { Presets = ["", "", "", "", "", ""] } })
        {
            var voice = new AreaOrderVoice(_ => (words is null ? AreaBroadcastKeywordsStatus.FileMissing : AreaBroadcastKeywordsStatus.Ready, words, "gone"), _ => throw new AssertFailedException());
            foreach (var type in new[] { CompanionOrderType.StayClose, CompanionOrderType.Follow })
            {
                var request = All(type);
                var spoken = voice.Speak(Module, request, false, false, Original, _ => null);
                Assert.AreSame(request, spoken.Request);
                Assert.AreEqual("", spoken.Text);
            }
            Assert.AreEqual("Virgil Wait", voice.Speak(Module, new(CompanionOrderType.Wait, CompanionOrderAddressing.Portrait, [], "a", "Wait"), false, false, Original, _ => "Virgil").Text);
            var nobody = voice.Speak(Module, All(CompanionOrderType.None), false, false, Original, _ => null);
            Assert.AreEqual("", nobody.Text);
            Assert.AreEqual(words is null, nobody.Request is null, "never an order of no type to everybody");
        }
    }

    [TestMethod]
    public void Each_preset_and_the_steamwoven_follow_order_have_their_text()
    {
        var words = Words();
        for (var index = 0; index < CompanionOrderRules.Presets; index++)
            Assert.AreEqual(words.Presets[index], words.EverybodyText(CompanionOrderRules.Preset(index, Original).Type));
        Assert.AreEqual("#Join up", words.EverybodyText(CompanionOrderType.Follow), "F6 of Steamwoven: its own text after the sign");
        Assert.AreEqual("#come", new BroadcastKeywords(words.Entries) { Presets = ["", "", "", "", "", "other"] }.EverybodyText(CompanionOrderType.Follow), "a text of F6 that is no such word: the first keyword");
        Assert.AreEqual("", words.EverybodyText(CompanionOrderType.Curse), "a type without a word");
    }

    [TestMethod]
    [DataRow(true, false)]
    [DataRow(false, true)]
    public void The_text_of_a_hero_who_is_out_is_filtered_whatever_sent_it_with_one_counter(bool unconscious, bool sleeping)
    {
        var (voice, filter) = Voice();
        AreaSpokenOrder Say(CompanionOrderRequest request) => voice.Speak(Module, request, unconscious, sleeping, Original, entity => entity == "a" ? "Virgil" : null);
        var preset = Say(All(CompanionOrderType.StayClose));
        Assert.AreEqual("#zqzq", preset.Text);
        Assert.AreEqual((CompanionOrderType.None, CompanionOrderAddressing.Text, "#zqzq", (CellCoord?)new CellCoord(3, 4)),
            (preset.Request!.Type, preset.Request.Addressing, preset.Request.Text, preset.Request.Tile));
        Assert.AreEqual("#zqz", Say(All(CompanionOrderType.SpreadOut)).Text);
        Assert.AreEqual(1, filter.Counter);
        Assert.AreEqual("qzqzqz qzqz", Say(new(CompanionOrderType.Wait, CompanionOrderAddressing.Portrait, [], "a", "Wait")).Text, "the name and the label, from where the preset left the counter");
        Assert.AreEqual("qzq", Say(new(CompanionOrderType.None, CompanionOrderAddressing.Text, []) { Text = "abc" }).Text, "a typed line goes on with the same counter");
    }

    [TestMethod]
    public void Without_a_needed_file_nothing_goes_out()
    {
        var typed = new CompanionOrderRequest(CompanionOrderType.None, CompanionOrderAddressing.Text, []) { Text = "abc" };
        var noWords = new AreaOrderVoice(_ => (AreaBroadcastKeywordsStatus.FileMissing, null, "x"), _ => throw new AssertFailedException());
        Assert.IsNull(noWords.Speak(Module, typed, false, false, Original, _ => null).Request);
        Assert.IsNull(noWords.Speak(null, typed, false, false, Original, _ => null).Request);
        var noFilter = new AreaOrderVoice(_ => (AreaBroadcastKeywordsStatus.Ready, Words(), ""), _ => (AreaSleepFilterStatus.FileMissing, null, "gone"));
        var refused = noFilter.Speak(Module, All(CompanionOrderType.BackOff), true, false, Original, _ => null);
        Assert.IsNull(refused.Request);
        StringAssert.Contains(refused.Refusal, "FileMissing: gone");
        Assert.AreEqual("abc", noFilter.Speak(Module, typed, false, false, Original, _ => null).Text, "an awake hero needs no filter");
    }

    [TestMethod]
    [DataRow(true, false)]
    [DataRow(false, true)]
    public void The_followers_in_reach_get_no_order_from_a_preset_and_nobody_hears_a_portrait_order(bool unconscious, bool sleeping)
    {
        var (steps, template) = AreaCompanionOrderTests.Load();
        using var session = ConversationSessionFixture.Create();
        var group = AreaCompanionGroup.Create([template], steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0));
        var companion = group.Companions.Single();
        var state = new AreaConversationState(session, new(1), [companion.Entity], 50);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, companion.Entity).Disposition);
        var (voice, _) = Voice();
        SessionCompanionOrderResult Issue(CompanionOrderRequest request, bool down)
        {
            var spoken = voice.Speak(Module, request, down && unconscious, down && sleeping, Original, _ => "Virgil").Request!;
            return AreaCompanionOrders.Issue(session, group, spoken with { Followers = AreaCompanionOrders.Facts(session, group, new(6, 1), state, _ => "Virgil") }, new(6, 1), SimulationTime.At(1)).Result;
        }
        CompanionOrderRequest Row(CompanionOrderType type, string label) => new(type, CompanionOrderAddressing.Portrait, [], companion.Entity, label, new(12, 1));

        foreach (var type in new[] { CompanionOrderType.WalkHere, CompanionOrderType.Attack, CompanionOrderType.StayClose, CompanionOrderType.SpreadOut, CompanionOrderType.BackOff, CompanionOrderType.Follow })
        {
            var outcome = Issue(All(type), down: true).Outcomes.Single();
            Assert.AreEqual((CompanionOrderType.None, CompanionOrderEffect.NoOrder), (outcome.Type, outcome.Effect), type.ToString());
        }
        foreach (var (type, label) in new[] { (CompanionOrderType.StayClose, "Stay Close"), (CompanionOrderType.SpreadOut, "Spread Out"), (CompanionOrderType.BackOff, "Back Off"),
            (CompanionOrderType.Wait, "Wait"), (CompanionOrderType.WalkHere, "Walk"), (CompanionOrderType.Attack, "Attack") })
            Assert.AreEqual(0, Issue(Row(type, label), down: true).Outcomes.Count, label);
        Assert.IsFalse(session.QueryCompanion(companion.Entity).SpreadOut);
        Assert.AreEqual(CompanionStanding.Following, companion.Standing);
        Assert.IsFalse(companion.Follow.Ordered);

        Assert.AreEqual(CompanionOrderEffect.SpreadSet, Issue(All(CompanionOrderType.SpreadOut), down: false).Outcomes.Single().Effect, "awake he is obeyed");
        Assert.AreEqual(CompanionOrderEffect.Waited, Issue(Row(CompanionOrderType.Wait, "Wait"), down: false).Outcomes.Single().Effect);
    }

    /// <summary>Opt-in: the installed preset texts mean what <see cref="CompanionOrderRules.Preset"/> says, F6 names nobody, and the installed filter leaves no word and no menu label.</summary>
    [TestMethod]
    [TestCategory("RealData")]
    public void The_installed_presets_have_their_meaning_and_none_survives_the_installed_filter()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        var module = Path.Combine(root!, "modules", "Arcanum.dat");
        var (status, keywords, detail) = AreaBroadcastKeywords.Load(module);
        Assert.AreEqual(AreaBroadcastKeywordsStatus.Ready, status, detail);
        Assert.AreEqual(CompanionOrderRules.Presets, keywords!.Presets.Count);
        Assert.IsFalse(keywords.Presets[5].StartsWith('#'), "F6 names nobody (OL14)");
        var voice = new AreaOrderVoice();
        for (var index = 0; index < CompanionOrderRules.Presets; index++)
        {
            var type = CompanionOrderRules.Preset(index, CompanionOrderRuleProfile.Steamwoven).Type;
            if (index < 5) Assert.AreEqual(type, keywords.Lookup(keywords.Presets[index][1..]), $"preset {index}");
            var said = voice.Speak(module, All(type), true, false, Original, _ => null);
            Assert.AreEqual('#', said.Text![0], said.Refusal);
            Assert.AreEqual(CompanionOrderType.None, keywords.Lookup(said.Text[1..]), $"preset {index}");
        }
        foreach (var label in new[] { "Walk", "Attack", "Stay Close", "Spread Out", "Back Off", "Wait" })
        {
            var said = voice.Speak(module, new(CompanionOrderType.Wait, CompanionOrderAddressing.Portrait, [], "a", label), false, true, Original, _ => "Virgil").Text!;
            Assert.IsFalse(said.StartsWith("Virgil", StringComparison.OrdinalIgnoreCase), label);
        }
    }
}
