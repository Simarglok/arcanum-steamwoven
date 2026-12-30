using Arcanum.Session;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>What is told of an act belongs to the window it was made in: a window that opens begins with nothing of the one before.</summary>
[TestClass]
public sealed class AreaMoveAnswersTests
{
    private static SessionScriptMessage Line(string text) => new(1, 1, 0, text);

    [TestMethod]
    public void AnUnansweredQuestionIsForgottenWhenAWindowOpens()
    {
        var answers = new AreaMoveAnswers();
        answers.Begin();
        answers.Acted(asks: true, () => "You put 10 gold in", awaitedUntil: 5);
        Assert.IsTrue(answers.Asked);
        answers.Begin();
        Assert.IsFalse(answers.Asked);
        Assert.AreEqual(0, answers.AwaitedUntil);
        Assert.IsNull(answers.Settle(6), "the words, which hold the closed window's game, are gone");
    }

    [TestMethod]
    public void AnAnsweredQuestionTellsItsActOnce()
    {
        var answers = new AreaMoveAnswers();
        answers.Acted(asks: true, () => "You put 10 gold in", awaitedUntil: 5);
        Assert.AreEqual("You put 10 gold in", answers.Settle(7)?.Invoke());
        Assert.IsFalse(answers.Asked);
        Assert.AreEqual(7, answers.AwaitedUntil);
        Assert.IsNull(answers.Settle(8));
        answers.AwaitNothing();
        Assert.AreEqual(0, answers.AwaitedUntil);
    }

    [TestMethod]
    public void WordsOfAnActThatAsksNothingAreNotKept()
    {
        var answers = new AreaMoveAnswers();
        answers.Acted(asks: false, () => "You took the ring", awaitedUntil: 5);
        Assert.IsFalse(answers.Asked);
        Assert.IsNull(answers.Settle(6));
    }

    [TestMethod]
    public void ThePrintedLinesAreGoneWhenAWindowOpens()
    {
        var answers = new AreaMoveAnswers();
        // With the mouse alone nothing but the opening of a window begins anew.
        answers.Print([Line("one"), Line(" two "), Line(" ")]);
        CollectionAssert.AreEqual(new[] { "one", "two" }, answers.Printed.ToArray());
        answers.Begin();
        Assert.AreEqual(0, answers.Printed.Count);
    }
}
