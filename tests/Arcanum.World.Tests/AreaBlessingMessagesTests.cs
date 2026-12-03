using Arcanum.Data.Messages;
using Arcanum.Session;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

[TestClass]
public sealed class AreaBlessingMessagesTests
{
    private static MesFile Table(string text) => MesFile.Parse(System.Text.Encoding.ASCII.GetBytes(text), new()).File!;

    private static LogbookTexts Texts() => LogbookTexts.Create(false, blessings: Table("{521}{4}\n{522}{blessed body}\n{1000}{blessed title}\n{422}{below the range}"),
        curses: Table("{512}{cursed body}\n{1000}{cursed title}"));

    [TestMethod]
    public void The_entry_is_line_1000_and_the_numbers_line_two_of_its_table()
    {
        var blessing = AreaBlessingMessages.Entry(new(SessionBlessingKind.Blessing, 52), Texts());
        Assert.AreEqual(new AreaMessageEntry(AreaMessageKind.Blessing, "blessed title", Detail: "blessed body"), blessing);
        var curse = AreaBlessingMessages.Entry(new(SessionBlessingKind.Curse, 51), Texts());
        Assert.AreEqual(new AreaMessageEntry(AreaMessageKind.Curse, "cursed title", Detail: "cursed body"), curse);
        Assert.IsTrue(blessing.Stored && curse.Stored);
    }

    [TestMethod]
    public void A_number_below_50_or_a_missing_line_leaves_the_body_empty()
    {
        Assert.AreEqual("", AreaBlessingMessages.Entry(new(SessionBlessingKind.Blessing, 42), Texts()).Detail);
        Assert.AreEqual("", AreaBlessingMessages.Entry(new(SessionBlessingKind.Blessing, 99), Texts()).Detail);
        Assert.AreEqual("", AreaBlessingMessages.Entry(new(SessionBlessingKind.Blessing, int.MaxValue), Texts()).Detail);
        var bare = AreaBlessingMessages.Entry(new(SessionBlessingKind.Curse, 51), LogbookTexts.Create(false));
        Assert.AreEqual(("You have been cursed", ""), (bare.Title, bare.Detail));
    }
}
