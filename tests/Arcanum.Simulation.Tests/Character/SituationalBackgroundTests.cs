using Arcanum.Simulation.Character;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Simulation.Tests.Character;

/// <summary>ARC-SKILLS-4006 (ledger BG6, stat getter 0x4B0490): the backgrounds 66, 67 and 68 move the four primary stats; invented facts only.</summary>
[TestClass]
public sealed class SituationalBackgroundTests
{
    private static readonly CharacterStat[] Primary = [CharacterStat.Strength, CharacterStat.Dexterity, CharacterStat.Intelligence, CharacterStat.Willpower];

    private static int[] Read(CharacterStatContext context) => Primary.Select(stat => CharacterStatRules.Situational(stat, context)).ToArray();

    [TestMethod]
    public void Outdoors_background_raises_strength_and_lowers_the_other_three_outdoors_and_raises_intelligence_elsewhere()
    {
        CollectionAssert.AreEqual(new[] { 2, -2, -2, -2 }, Read(new(0, Background: 66, OutdoorTile: true)));
        CollectionAssert.AreEqual(new[] { 0, 0, 2, 0 }, Read(new(0, Background: 66, OutdoorTile: false)));
    }

    [TestMethod]
    public void Water_background_changes_the_four_stats_only_on_water()
    {
        CollectionAssert.AreEqual(new[] { 2, -2, -2, -2 }, Read(new(0, Background: 67, WaterTile: true)));
        CollectionAssert.AreEqual(new[] { 0, 0, 0, 0 }, Read(new(0, Background: 67, WaterTile: false, OutdoorTile: true, DarkLight: true)));
    }

    [TestMethod]
    public void Dark_background_changes_the_four_stats_only_in_the_dark()
    {
        CollectionAssert.AreEqual(new[] { 2, -2, -2, -2 }, Read(new(0, Background: 68, DarkLight: true)));
        CollectionAssert.AreEqual(new[] { 0, 0, 0, 0 }, Read(new(0, Background: 68, DarkLight: false, OutdoorTile: true, WaterTile: true)));
    }

    [TestMethod]
    public void Other_backgrounds_and_npcs_are_untouched_and_poison_adds_to_strength_and_dexterity()
    {
        CollectionAssert.AreEqual(new[] { 0, 0, 0, 0 }, Read(new(0, Background: 0, OutdoorTile: true, WaterTile: true, DarkLight: true)));
        CollectionAssert.AreEqual(new[] { 0, 0, 0, 0 }, Read(new(0, Background: 65, OutdoorTile: true, WaterTile: true, DarkLight: true)));
        CollectionAssert.AreEqual(new[] { -1, -5, -2, -2 }, Read(new(0, PoisonLevel: 300, Background: 68, DarkLight: true)));
    }
}
