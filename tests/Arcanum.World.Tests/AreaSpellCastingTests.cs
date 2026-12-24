using System.Text;
using Arcanum.Data.Magic;
using Arcanum.Data.Messages;
using Arcanum.Session;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

// ARC-MAGIC-5502: what the message window shows of the cast host's log. The texts are invented.
[TestClass]
public sealed class AreaSpellCastingTests
{
    // The spell.mes numbers the original's spell code posts, with the entry type (docs/research/ledger/spell-runs.md, SPM1): a number is added here only with its address there.
    private static readonly Dictionary<int, AreaMessageKind> Sourced = new()
    {
        [600] = AreaMessageKind.Message, [601] = AreaMessageKind.Message, [602] = AreaMessageKind.Message, [603] = AreaMessageKind.Message,
        [604] = AreaMessageKind.Hover, [605] = AreaMessageKind.Message, [606] = AreaMessageKind.Hover, [10000] = AreaMessageKind.Message,
    };

    // Every number has a text here, so a number that shows nothing is refused by the rule and not by a missing text.
    private static SpellTexts Texts(params int[] without)
    {
        var lines = Enumerable.Range(600, 100).Append(10000).Except(without).Select(n => $"{{{n}}}{{text {n}}}\n");
        return SpellTexts.Read(MesFile.Parse(Encoding.Latin1.GetBytes(string.Concat(lines))).File!, SpellRecordMode.LikeOriginal).Texts!;
    }

    [TestMethod]
    public void No_event_but_a_spell_message_tells_the_player_a_line()
    {
        var texts = Texts();
        foreach (var kind in Enum.GetValues<SpellCastEventKind>().Where(k => k != SpellCastEventKind.Message))
            foreach (var value in (int[])[0, 1, 0x40, 0x10000, 0x1000000, 0x2000000, 600, 604, 10000])
                foreach (var detail in (int[])[0, 1, 2, 3, 5, 9])
                foreach (var target in (string?[])["made:4", SessionSpellCaster.Hero, null])
                    Assert.IsNull(AreaSpellCasting.PlayerMessage(new(kind, 1, value, target, detail) { Text = "text" }, texts),
                        $"{kind} shows a line: read what the original shows for it (ledger SPM3) first");
    }

    [TestMethod]
    public void Only_the_numbers_the_original_posts_show_with_the_installed_text_alone_and_their_entry_type()
    {
        var texts = Texts();
        foreach (var number in Enumerable.Range(590, 120).Append(10000).Append(10001))
        {
            var shown = AreaSpellCasting.PlayerMessage(new(SpellCastEventKind.Message, 1, number, "made:4"), texts);
            if (Sourced.TryGetValue(number, out var kind)) Assert.AreEqual(AreaMessageEntry.Text(kind, $"text {number}"), shown);
            else Assert.IsNull(shown, $"spell.mes {number} is not posted by the original's spell code");
        }
    }

    // Every line AreaSpellCasting gives the message window has its source: the original's posts (Sourced, ledger SPM1) and this one, the owner's decision of 2026-12-24 (ARC-MAGIC-5564, SPM6), in Steamwoven only.
    [TestMethod]
    public void The_one_line_the_original_does_not_post_is_the_owners_for_a_cast_without_action_points_in_Steamwoven()
    {
        Assert.AreEqual(AreaMessageEntry.Text(AreaMessageKind.Message, "Not enough action points."), AreaSpellCasting.ActionPointRefusal(GameRules.Steamwoven.Interface));
        Assert.IsNull(AreaSpellCasting.ActionPointRefusal(GameRules.Original.Interface), "the original says nothing (SPM5, SPM6)");
        // A new giver of a line needs its reading in the ledger, or the owner's decision, and its place here first.
        string[] givers = [nameof(AreaSpellCasting.ActionPointRefusal), nameof(AreaSpellCasting.Message), nameof(AreaSpellCasting.PlayerMessage)];
        CollectionAssert.AreEquivalent(givers, typeof(AreaSpellCasting).GetMethods().Where(m => m.ReturnType == typeof(AreaMessageEntry)).Select(m => m.Name).ToArray());
    }

    [TestMethod]
    public void A_message_without_its_text_shows_nothing()
    {
        Assert.IsNull(AreaSpellCasting.Message(null, 604));
        Assert.IsNull(AreaSpellCasting.Message(Texts(without: 604), 604));
        Assert.IsNull(AreaSpellCasting.Message(Texts(without: 10000), 10000));
    }
}
