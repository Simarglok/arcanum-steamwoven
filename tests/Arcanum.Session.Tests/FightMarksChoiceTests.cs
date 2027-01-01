using System.Text.Json.Nodes;
using Arcanum.Session.Launcher;

namespace Arcanum.Session.Tests;

/// <summary>The look of a fight in the general settings.</summary>
[TestClass]
public sealed class FightMarksChoiceTests
{
    private static LauncherSettingsRead Read(string marks) => LauncherSettingsCodec.Deserialize($$"""{"schema":1,"fightMarks":{{marks}}}""");

    [TestMethod]
    public void Every_style_motion_and_set_comes_back_from_the_file()
    {
        Assert.AreEqual(FightMarksChoice.Workshop, LauncherSettings.Defaults.FightMarks);
        Assert.IsFalse(LauncherSettingsCodec.Serialize(LauncherSettings.Defaults).Contains("fightMarks"), "nothing is written for a player who chose nothing");
        var choices = FightMarksChoice.Sets.Concat(Enum.GetValues<FightMark>().SelectMany(mark => FightMarksChoice.StylesOf(mark).Select(style => FightMarksChoice.Workshop.With(mark, style))))
            .Concat(Enum.GetValues<FightMarksMotion>().Select(motion => FightMarksChoice.Workshop with { Motion = motion }));
        foreach (var choice in choices)
        {
            var settings = LauncherSettings.Defaults with { FightMarks = choice };
            var read = LauncherSettingsCodec.Deserialize(LauncherSettingsCodec.Serialize(settings));
            Assert.AreEqual(settings, read.Settings);
            Assert.IsEmpty(read.Defaulted);
        }
        Assert.ThrowsExactly<ArgumentException>(() => FightMarksChoice.Workshop.With(FightMark.Reach, "24"));
    }

    [TestMethod]
    public void What_is_missing_or_unknown_is_as_in_Workshop_and_the_rest_stays()
    {
        var read = Read("""{"set":"watch","motion":"calm","reach":"22","way":"99","target":7,"points":"39"}""");
        Assert.AreEqual(("watch", FightMarksMotion.Calm, "22", "6c", "25", "1a", "39"), (read.Settings.FightMarks.Set, read.Settings.FightMarks.Motion, read.Settings.FightMarks[FightMark.Reach], read.Settings.FightMarks[FightMark.Way],
            read.Settings.FightMarks[FightMark.Target], read.Settings.FightMarks[FightMark.Area], read.Settings.FightMarks[FightMark.Points]));
        CollectionAssert.AreEquivalent(new[] { "fightMarks.way", "fightMarks.target" }, read.Defaulted.ToArray());
        Assert.AreEqual(FightMarksChoice.Workshop, Read("""{"set":"of a later build","motion":"2","reach":"21a"}""").Settings.FightMarks);
        Assert.AreEqual(FightMarksChoice.Workshop, LauncherSettingsCodec.Deserialize("""{"schema":1}""").Settings.FightMarks, "an older file");
        foreach (var wrong in new[] { "null", "3", "[]", "\"workshop\"" })
            Assert.IsTrue(Read(wrong) is var whole && whole.Settings.FightMarks == FightMarksChoice.Workshop && whole.Defaulted.Contains("fightMarks"), wrong);
        Assert.AreEqual("22", (string?)JsonNode.Parse(LauncherSettingsCodec.Serialize(read.Settings))!["fightMarks"]!["reach"]);
    }
}
