using Arcanum.Simulation.Settings;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

/// <summary>The player's balance options in a running session: when they act, and that no save knows them. The price a merchant asks is in <c>AreaBarterTests</c>.</summary>
[TestClass]
public sealed class RuleOptionStateTests
{
    private const string Npc = "npc-1";

    private static GameSessionOwner Owner()
    {
        var result = GameSessionOwner.Create(Descriptor() with { Hero = HeroStateTests.HalfElf(), Experience = ExperienceStateTests.Rules() });
        Assert.AreEqual(GameSessionFailure.None, result.Failure);
        return result.Owner!;
    }

    // What the hero gets: for a hit of a third of the NPC, for its death, for the dialog's and for the completed quest's experience.
    private static (int? Hit, int? Kill, int? Dialog, int? Quest) Awards(GameRules rules)
    {
        using var owner = Owner();
        owner.SelectRules(rules);
        var hit = owner.RecordNpcDamage(owner.Version, new(Npc, 1000, 1000), 10, 30, true);
        var kill = owner.RecordNpcKill(owner.Version, new(Npc, 1000, 1000), true);
        Assert.AreEqual(new SessionNpcExperience(Npc, 0, 670), owner.QueryNpcExperience(Npc), "the NPC pays once under every option");
        var dialog = owner.AwardQuestExperience(owner.Version, 1);
        owner.SetQuestState(owner.Version, 1003, SessionQuestState.Accepted);
        owner.SetQuestState(owner.Version, 1003, SessionQuestState.Completed, out var quest);
        return (hit.Award?.Award, kill.Award?.Award, dialog.Award?.Award, quest?.Award);
    }

    private static GameRules With(GameRules rules, RuleOption option, int value) => rules.With(RuleOptions.Standard.With(option, value));

    [TestMethod]
    public void TheOptionsScaleWhatTheHeroGets()
    {
        Assert.AreEqual((330, 200, 700, 1300), Awards(GameRules.Steamwoven));
        Assert.AreEqual((3300, 2000, 700, 1300), Awards(With(GameRules.Steamwoven, RuleOptions.KillExperience, 1000)));
        Assert.AreEqual((null, null, 700, 1300), Awards(With(GameRules.Steamwoven, RuleOptions.KillExperience, 0)));
        Assert.AreEqual((330, 200, 7000, 13000), Awards(With(GameRules.Steamwoven, RuleOptions.QuestExperience, 1000)));
        Assert.AreEqual((330, 200, null, null), Awards(With(GameRules.Steamwoven, RuleOptions.QuestExperience, 0)));
    }

    [TestMethod]
    public void TheOriginalRulesPassEveryOptionByAtBothEnds()
    {
        foreach (var option in RuleOptions.All)
            foreach (var end in new[] { option.Least, option.Greatest })
            {
                var rules = With(GameRules.Original, option, end);
                Assert.AreEqual(RuleOptions.Standard, rules.Options, $"{option.Name} {end}");
                Assert.AreEqual("Original", rules.Description);
                Assert.AreEqual(Awards(GameRules.Original), Awards(rules), $"{option.Name} {end}");
                Assert.AreEqual(end, rules.With(RuleMode.Steamwoven).Options[option], "the choice waits for the Steamwoven rules");
            }
    }

    [TestMethod]
    public void AChangeActsFromTheNextAwardOnAndTouchesNothingElse()
    {
        using var owner = Owner();
        owner.AwardQuestExperience(owner.Version, 1);
        var (version, before) = (owner.Version, GameSessionSnapshotCodec.Encode(owner.Capture()));
        Assert.AreEqual(GameSessionDisposition.Changed, owner.SelectRules(With(owner.Rules, RuleOptions.QuestExperience, 200)));
        Assert.AreEqual(GameSessionDisposition.NoChange, owner.SelectRules(With(GameRules.Steamwoven, RuleOptions.QuestExperience, 200)), "the same choice again");
        Assert.AreEqual("Steamwoven (quest-experience 200)", owner.Rules.Description);
        Assert.AreEqual((version, before), (owner.Version, GameSessionSnapshotCodec.Encode(owner.Capture())), "what was given stays");
        Assert.AreEqual(1400, owner.AwardQuestExperience(owner.Version, 1).Award!.Award);

        // The mode goes to and fro and the choice is kept.
        owner.SelectRules(RuleMode.Original);
        Assert.AreEqual(700, owner.AwardQuestExperience(owner.Version, 1).Award!.Award);
        owner.SelectRules(RuleMode.Steamwoven);
        Assert.AreEqual(1400, owner.AwardQuestExperience(owner.Version, 1).Award!.Award);
    }

    [TestMethod]
    public void ASaveDoesNotKnowTheOptions()
    {
        using var plain = Owner();
        var expected = GameSessionSnapshotCodec.Encode(plain.Capture());
        foreach (var option in RuleOptions.All)
            foreach (var end in new[] { option.Least, option.Greatest })
            {
                using var owner = Owner();
                owner.SelectRules(With(owner.Rules, option, end));
                var text = GameSessionSnapshotCodec.Encode(owner.Capture());
                Assert.AreEqual(expected, text, $"{option.Name} {end}");
                using var restored = Restore(owner.Capture(), RestoreOptions() with { Experience = ExperienceStateTests.Rules() });
                Assert.AreEqual(RuleOptions.Standard, restored.Rules.Options, "the save brings none");
                foreach (var other in new[] { option.Greatest, option.Least })
                {
                    restored.SelectRules(With(restored.Rules, option, other));
                    Assert.AreEqual(other, restored.Rules.Options[option]);
                    Assert.AreEqual(text, GameSessionSnapshotCodec.Encode(restored.Capture()));
                }
            }

    }

    [TestMethod]
    public void AQuestAwardStaysWithinTheAwardLimit()
    {
        var rules = SessionExperienceRules.Create(ExperienceStateTests.Rules().Levels, new Dictionary<int, int> { [1] = SessionExperienceLimits.MaxAward }, new Dictionary<int, int>())!;
        Assert.AreEqual(SessionExperienceLimits.MaxAward, rules.TunedQuestExperience(1, RuleOptions.Standard.With(RuleOptions.QuestExperience, 1000)));
    }
}
