using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Skills;
using Arcanum.Simulation.Technology;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>What the page of the bag tells of using, reading, lockpicks and the choice of a thing.</summary>
[TestClass]
public sealed class PadUseWordsTests
{
    private static AreaMoveAnswers Answers(AreaUseEnd end, bool spent = false, string? printed = null)
    {
        var answers = new AreaMoveAnswers();
        answers.Note(new AreaUseAnswer("Bread", end) { Spent = spent });
        if (printed is not null) answers.Print([new SessionScriptMessage(1, 0, 4, printed)]);
        return answers;
    }

    [TestMethod]
    [DataRow(AreaUseEnd.NotUsed, false, "You cannot use Bread here")]
    [DataRow(AreaUseEnd.NotYourTurn, false, "It is not your turn")]
    [DataRow(AreaUseEnd.HeroDown, false, "You cannot do that now")]
    [DataRow(AreaUseEnd.NoActionPoints, false, "You have too few action points to use Bread")]
    [DataRow(AreaUseEnd.TooHard, false, "You are not intelligent enough to use Bread")]
    [DataRow(AreaUseEnd.Nothing, false, "You used Bread, but nothing happened")]
    [DataRow(AreaUseEnd.Nothing, true, "You used Bread, but nothing happened. It is used up")]
    [DataRow(AreaUseEnd.Used, false, "You used Bread")]
    [DataRow(AreaUseEnd.Scripted, false, "You used Bread")]
    [DataRow(AreaUseEnd.Used, true, "You used Bread. It is used up")]
    [DataRow(AreaUseEnd.Choosing, false, "")]
    [DataRow(AreaUseEnd.Reading, false, "You cannot read Bread")]
    [DataRow(AreaUseEnd.SchematicLearned, false, "You learned a new schematic")]
    [DataRow(AreaUseEnd.SchematicKnown, false, "You know this schematic already")]
    [DataRow(AreaUseEnd.TrapSet, true, "You set Bread")]
    [DataRow(AreaUseEnd.TrapUnfit, false, "You cannot set Bread there")]
    [DataRow(AreaUseEnd.TrapThere, false, "There is a trap already")]
    public void Each_end_of_a_use_has_its_sentence(AreaUseEnd end, bool spent, string words)
    {
        Assert.AreEqual(words, PadUseWords.Of(Answers(end, spent), "Bread"));
        Assert.AreEqual(end == AreaUseEnd.Reading ? "" : words, PadUseWords.Closed(Answers(end, spent)), "over the world; a book that opened shows itself");
    }

    [TestMethod]
    public void Every_end_is_told_or_shows_itself()
    {
        foreach (var end in Enum.GetValues<AreaUseEnd>())
            Assert.AreEqual(end is AreaUseEnd.Choosing or AreaUseEnd.Healing, PadUseWords.Of(Answers(end), "Bread").Length == 0, end.ToString());
    }

    [TestMethod]
    public void A_use_without_an_answer_names_the_thing()
    {
        Assert.AreEqual("You cannot use Lockpicks here", PadUseWords.Of(new(), "Lockpicks"));
        Assert.AreEqual("You cannot read Letter here", PadUseWords.Of(new(), "Letter", read: true));
        Assert.AreEqual("", PadUseWords.Closed(new()));
    }

    [TestMethod]
    public void What_a_script_printed_stands_behind_or_speaks_alone()
    {
        string Told(AreaMoveAnswers answers) => PadExchangeWords.WithPrinted(PadUseWords.Of(answers, "Bread"), answers);
        Assert.AreEqual("You used Bread. It is used up. You feel better.", Told(Answers(AreaUseEnd.Used, spent: true, "You feel better.")));
        Assert.AreEqual("It is locked.", Told(Answers(AreaUseEnd.Nothing, printed: "It is locked.")));
        Assert.AreEqual("The page is empty.", Told(Answers(AreaUseEnd.Reading, printed: "The page is empty.")));
    }

    [TestMethod]
    public void A_schematic_is_told_in_the_words_of_the_game()
    {
        var answers = Answers(AreaUseEnd.Reading);
        answers.NoteSchematic(SchematicReading.RefusedZero, "not read: zero");
        Assert.AreEqual("You cannot read Bread", PadUseWords.Of(answers, "Bread", read: true));
        answers.NoteSchematic(SchematicReading.Registered, "Learned: Molotov");
        Assert.AreEqual("Learned: Molotov", PadUseWords.Of(answers, "Bread", read: true));
        answers.NoteSchematic(SchematicReading.AlreadyKnown, null);
        Assert.AreEqual("You know this schematic already", PadUseWords.Of(answers, "Bread", read: true));
    }

    [TestMethod]
    public void A_choice_tells_what_became_of_it()
    {
        string Told(AreaChoiceEnd? end, AreaMoveAnswers? answers = null) { answers ??= new(); if (end is { } what) answers.Note(what); return PadUseWords.Chosen(answers, "Sword"); }
        Assert.AreEqual("You cannot choose Sword for this", Told(AreaChoiceEnd.Unfit));
        Assert.AreEqual("You cannot do that now", Told(AreaChoiceEnd.NotNow));
        Assert.AreEqual("You cast the spell on Sword", Told(AreaChoiceEnd.Cast), "a spell goes on waiting after its cast");
        Assert.AreEqual("You used Bread. It is used up", Told(null, Answers(AreaUseEnd.Used, spent: true)), "the thing that asked, not the one chosen");
    }

    [TestMethod]
    [DataRow(true, 9, 4, false, 3, false, "You healed 5 hit points. Bread can be used 3 more times")]
    [DataRow(true, 1, 0, false, 1, false, "You healed 1 hit point. Bread can be used 1 more time")]
    [DataRow(true, 9, 4, true, 0, false, "You healed 5 hit points. Bread is used up")]
    [DataRow(true, 0, 0, false, 3, false, "There was nothing to heal. Bread can be used 3 more times")]
    [DataRow(false, 9, 9, false, 3, true, "You used Bread, but it healed nothing. Bread can be used 3 more times. Your fate point is spent")]
    public void Healing_tells_what_was_healed_and_what_is_left(bool success, int before, int after, bool cure, int left, bool fate, string words)
    {
        LifeState At(int damage) => LifeState.Unharmed with { HitPointDamage = damage };
        var heal = new SessionHealResult(GameSessionDisposition.Changed, GameSessionFailure.None, null, new SkillCheckResult(new SkillCheck(50, 0, 50, success, 0, 0, false), new SkillDifficulty(0, 0, 0, 0, 0, 0, 0, 0, 0, 0), false), new(20, cure, 1, false),
            success ? new LifeOutcome(At(before), At(after), default, 0, default) : null, left, left == 0, fate, default);
        var answers = new AreaMoveAnswers();
        answers.Note(new AreaUseAnswer("Bread", AreaUseEnd.Healing) { Heal = heal, Spent = left == 0 });
        Assert.AreEqual(words, PadUseWords.Of(answers, "Bread"));
        if (heal.Life is not { } life) return;
        var scarred = new AreaMoveAnswers();
        scarred.Note(new AreaUseAnswer("Bread", AreaUseEnd.Healing) { Heal = heal with { Life = life with { Before = life.Before with { Scars = 1 } } } });
        StringAssert.Contains(PadUseWords.Of(scarred, "Bread"), "an injury", "only a cure that took something away is told");
    }
}
