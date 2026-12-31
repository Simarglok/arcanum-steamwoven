using Arcanum.Data.Characters;
using Arcanum.Simulation.Character;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.HeroStateTests;

namespace Arcanum.Session.Tests;

/// <summary>The hero's age as the stat getter gives it (0x4B0490, stat 25): the stored age under the innate and the durable effects, then 20 to 1000.</summary>
[TestClass]
public sealed class HeroEffectiveAgeTests
{
    private static SessionEffectDefinition Years(int number, int years) => new(number, [new(EffectAttributeKind.Stat, 25, EffectChangeOperator.Add, years)]);

    // A human (64) has no change of the age.
    private static readonly SessionEffectDefinition[] Races = [new(64, []), Years(65, 80), Years(66, 180), Years(67, 15), Years(70, -5)];

    private static GameSessionOwner Hero(CharacterRace race, int? age = 20, bool rules = true)
    {
        var owner = CreateWith(HalfElf([8, 8, 8, 8, 8, 8, 8, 8, 0, 0]) with { Race = race, RaceEffect = null, Age = age });
        if (rules) owner.AttachInnateEffects(Races);
        return owner;
    }

    [TestMethod]
    [DataRow(CharacterRace.Human, 20, 20)]
    [DataRow(CharacterRace.Elf, 20, 200)]
    [DataRow(CharacterRace.HalfElf, 20, 35)]
    [DataRow(CharacterRace.HalfOrc, 20, 20, DisplayName = "a half-orc's 15 is lifted to the minimum")]
    [DataRow(CharacterRace.HalfOrc, 30, 25)]
    [DataRow(CharacterRace.Elf, 900, 1000, DisplayName = "the maximum")]
    public void The_age_counts_the_race_and_is_clamped_after_it(CharacterRace race, int stored, int shown)
    {
        using var owner = Hero(race, stored);
        Assert.AreEqual(shown, owner.QueryHeroEffectiveAge());
        Assert.AreEqual(stored, owner.QueryHeroStoredAge(), "the stored age stays");
    }

    [TestMethod]
    public void A_race_changed_in_play_changes_the_age_and_its_return_takes_the_years_back()
    {
        using var owner = Hero(CharacterRace.Human);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.WriteHeroInnate(owner.Version, false, 1).Disposition);
        Assert.AreEqual(100, owner.QueryHeroEffectiveAge(), "a dwarf");
        Assert.AreEqual(GameSessionDisposition.Changed, owner.WriteHeroInnate(owner.Version, false, 0).Disposition);
        Assert.AreEqual(20, owner.QueryHeroEffectiveAge());
    }

    [TestMethod]
    public void A_durable_effect_adds_to_the_race_until_it_leaves()
    {
        using var owner = Hero(CharacterRace.Elf);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.AddHeroEffect(owner.Version, Years(300, 7), EffectCause.Spell).Disposition);
        Assert.AreEqual(207, owner.QueryHeroEffectiveAge());
        Assert.AreEqual(GameSessionDisposition.Changed, owner.RemoveHeroEffect(owner.Version, 300).Disposition);
        Assert.AreEqual(200, owner.QueryHeroEffectiveAge());
    }

    [TestMethod]
    public void An_age_not_read_stays_unknown_and_without_the_rules_it_is_the_stored_one()
    {
        using var unread = Hero(CharacterRace.Elf, null);
        Assert.IsNull(unread.QueryHeroEffectiveAge());
        using var bare = Hero(CharacterRace.Elf, rules: false);
        Assert.AreEqual(20, bare.QueryHeroEffectiveAge());
    }
}
